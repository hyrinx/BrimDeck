using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using BrimDeck.Core;
using BrimDeck.Native;

internal static class CloudyConnectionTests
{
    // A playlist can contain several actionable hearts. The request must go to the current
    // song in the transport, including when Cloudy or its server reverses a previous decision.
    public static async Task RunAsync(Action<string, bool> check)
    {
        var at = DateTimeOffset.UtcNow;
        var poll = new MediaTrack { SongId = "cloudy:42", State = MediaState.Playing, End = TimeSpan.FromMinutes(3),
            ReportedPosition = TimeSpan.FromSeconds(15), PositionAt = at, CanLike = true, Liked = true, Repeat = MediaRepeat.Track };
        var session = new MediaTrack { State = MediaState.Paused, End = poll.End, ReportedPosition = TimeSpan.FromSeconds(15.4),
            PositionAt = at.AddMilliseconds(400), CanToggle = true, CanSeek = true };
        var paused = CloudyMediaConnection.WithSystemPlayback(poll, session, out bool pausedChanged);
        check("A Cloudy pause event freezes the panel immediately alongside the polled heart and mode",
            !pausedChanged && paused is { State: MediaState.Paused, SongId: "cloudy:42", Liked: true, Repeat: MediaRepeat.Track } &&
            paused.Position(at.AddSeconds(1)) == session.ReportedPosition);
        var resumed = CloudyMediaConnection.WithSystemPlayback(poll with { State = MediaState.Paused }, session with { State = MediaState.Playing }, out _);
        check("A Cloudy play event advances the panel from the session timestamp before the next poll",
            resumed.State == MediaState.Playing && resumed.Position(session.PositionAt.AddSeconds(1)) == session.ReportedPosition.Add(TimeSpan.FromSeconds(1)));
        check("An incomplete Cloudy session keeps the player's known state and timeline",
            CloudyMediaConnection.WithSystemPlayback(poll, new MediaTrack { State = MediaState.Unknown, PositionKnown = false }, out _) == poll);
        var shown = poll with { Title = "Song A", Artist = "Singer" };
        var skipped = CloudyMediaConnection.WithSystemPlayback(shown, session with { Title = "Song B", Artist = "Singer", State = MediaState.Playing }, out bool skippedChanged);
        check("A session already on the next song keeps the shown song, its timeline and heart until Cloudy is read again",
            skippedChanged && skipped is { Title: "Song A", SongId: "cloudy:42", Liked: true, CanToggle: true, CanSeek: false } &&
            skipped.ReportedPosition == shown.ReportedPosition && skipped.End == shown.End);
        check("Artists joined by another separator are the same song",
            CloudyMediaConnection.WithSystemPlayback(shown with { Artist = "A / B" }, session with { Title = "Song A", Artist = "A, B" }, out bool joinedChanged) is not null && !joinedChanged);

        var song = poll with { Title = "Song A" };
        var first = session with { Id = "system:1", Title = song.Title };
        var second = session with { Id = "system:2", Title = "Song B" };
        var consumed = new HashSet<MediaTrack>();
        check("Only the matched Cloudy session is claimed; the other retains its SMTC route",
            CloudyMediaConnection.ClaimSystemSession(song, new[] { second, first }, s => s, consumed) == first && consumed.SetEquals([first]));
        consumed.Clear();
        check("Ambiguous Cloudy sessions both retain their own SMTC routes",
            CloudyMediaConnection.ClaimSystemSession(song, new[] { first, second with { Title = song.Title } }, s => s, consumed) == null && consumed.Count == 0);
        check("Several unmatched Cloudy sessions keep their own SMTC routes",
            CloudyMediaConnection.ClaimSystemSession(song, new[] { second, second with { Id = "system:3" } }, s => s, consumed) == null && consumed.Count == 0);
        check("The only Cloudy session stays with Cloudy while its song changes ahead of the socket, so the source does not split",
            CloudyMediaConnection.ClaimSystemSession(song, new[] { second }, s => s, consumed) == second && consumed.SetEquals([second]));
        consumed.Clear();
        check("The only Cloudy session stays with Cloudy before its metadata is read",
            CloudyMediaConnection.ClaimSystemSession(song, new[] { first }, _ => null, consumed) == first && consumed.SetEquals([first]));

        // This suite runs sequentially. Use a relative AF_UNIX address inside a private temp
        // directory so even a long checkout or temp path fits in Windows' sockaddr_un.
        var directory = Directory.CreateTempSubdirectory();
        var deep = directory.CreateSubdirectory(new string('曲', 36));
        string previous = Environment.CurrentDirectory;
        const string socketName = "s";
        try
        {
            Environment.CurrentDirectory = deep.FullName;
            check("Cloudy's socket fixture exercises a path longer than Windows AF_UNIX accepts",
                Encoding.UTF8.GetByteCount(Path.Combine(deep.FullName, socketName)) >= 108);
            await CheckControlsAsync(socketName, check);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            File.Delete(Path.Combine(deep.FullName, socketName));
            deep.Delete();
            directory.Delete();
        }
        check("Cloudy socket checks restore the working directory and remove the private fixture", Environment.CurrentDirectory == previous && !directory.Exists);
    }

    private static async Task CheckControlsAsync(string path, Action<string, bool> check)
    {
        using var stop = new CancellationTokenSource();
        using var server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        server.Bind(new UnixDomainSocketEndPoint(path));
        server.Listen();
        bool liked = false, signedIn = true, dropReply = false, nullReply = false, skipDuringRead = false;
        int song = 42, heartPresses = 0, mode = 0, modePresses = 0, stateReads = 0, hellos = 0, connections = 0, controlReads = 0, protocol = 4;
        string[] modes = ["顺序播放", "列表循环", "单曲循环", "随机播放"];
        SocketPlayer? socketPlayer = null;
        var task = Serve();
        using var connection = new CloudyMediaConnection(path, ReadControls);
        bool sawNoSong = false;
        connection.Changed += () => { if (connection.Enabled && connection.Snapshot is null && Volatile.Read(ref song) >= 44) sawNoSong = true; };
        try
        {
            connection.Enabled = true;
            await Until(() => connection.Snapshot is { CanLike: true, Liked: false });
            Volatile.Write(ref nullReply, true);
            await Until(() => connection.Snapshot is null);
            check("A JSON null reply clears stale Cloudy state while full control remains enabled", connection.Enabled && connection.ProcessId is null);
            Volatile.Write(ref nullReply, false);
            await Until(() => connection.Snapshot?.SongId == "cloudy:42");
            check("Cloudy reconnects after a valid reply without toggling full control", connection.ProcessId == 101);

            int initialReads = Volatile.Read(ref stateReads), initialControls = Volatile.Read(ref controlReads), initialConnections = Volatile.Read(ref connections);
            await Until(() => Volatile.Read(ref stateReads) >= initialReads + 3);
            check("Cloudy keeps polling a tray-hidden window using only passive socket requests",
                connection.Snapshot is { CanLike: true, CanToggle: false, CanPrevious: false, CanNext: false, CanSeek: false });
            check("Polling keeps one connection open and says hello only when it connects",
                Volatile.Read(ref connections) == initialConnections && Volatile.Read(ref hellos) == Volatile.Read(ref connections));
            check("Without the music page, an unchanged song does not read Cloudy's window again", Volatile.Read(ref controlReads) == initialControls);
            check("Cloudy's local adapter leaves transport and seeking to SMTC",
                await connection.CommandAsync(MediaCommand.PlayPause, MediaState.Playing) == DesktopCommandResult.Unavailable &&
                await connection.CommandAsync(MediaCommand.PlayPause, MediaState.Paused) == DesktopCommandResult.Unavailable &&
                await connection.CommandAsync(MediaCommand.Previous, MediaState.Playing) == DesktopCommandResult.Unavailable &&
                await connection.CommandAsync(MediaCommand.Next, MediaState.Playing) == DesktopCommandResult.Unavailable &&
                await connection.SeekAsync(TimeSpan.FromSeconds(5)) == DesktopCommandResult.Unavailable);
            check("Cloudy cycles three confirmed modes while hidden",
                await connection.SetPlaybackModeAsync(MusicPlaybackMode.Shuffle) == DesktopCommandResult.Sent &&
                connection.Snapshot?.Shuffle == true && modePresses == 3);
            Volatile.Write(ref mode, 2);
            await Task.Delay(2500);
            check("Without the music page, a mode changed in Cloudy waits for the page", connection.Snapshot?.Shuffle == true);
            connection.ControlsWanted = true;
            await Until(() => connection.Snapshot?.Repeat == MediaRepeat.Track, 1500);
            check("Opening the music page reads the mode changed in Cloudy at once", modePresses == 3 && connection.Snapshot?.Repeat == MediaRepeat.Track);
            check("Cloudy adds the displayed song using its transport heart",
                await connection.SetLikedAsync("cloudy:42", true) == DesktopCommandResult.Sent &&
                connection.Snapshot?.Liked == true && heartPresses == 1);
            check("A repeated Cloudy like request leaves the heart on",
                await connection.SetLikedAsync("cloudy:42", true) == DesktopCommandResult.Sent && heartPresses == 1);
            check("Cloudy removes a like and reports the empty heart",
                await connection.SetLikedAsync("cloudy:42", false) == DesktopCommandResult.Sent && connection.Snapshot?.Liked == false);
            Volatile.Write(ref liked, true);
            await Until(() => connection.Snapshot?.Liked == true);
            check("While the music page shows, a heart changed in Cloudy reaches the panel without another press", heartPresses == 2);
            Volatile.Write(ref song, 43);
            check("A panel click for a skipped song leaves the new song alone",
                await connection.SetLikedAsync("cloudy:42", false) == DesktopCommandResult.Unavailable && heartPresses == 2);
            await Until(() => connection.Snapshot?.SongId == "cloudy:43");
            Volatile.Write(ref dropReply, true);
            check("A lost acknowledgement never retries a Cloudy toggle",
                await connection.SetLikedAsync("cloudy:43", false) == DesktopCommandResult.Uncertain && heartPresses == 3);
            await Until(() => connection.Snapshot?.Liked == false);
            check("The refreshed heart can like the new recording with identical metadata",
                await connection.SetLikedAsync(connection.Snapshot!.SongId!, true) == DesktopCommandResult.Sent &&
                connection.Snapshot?.Liked == true && heartPresses == 4);

            // The song changes while the window is read, three times running: the last song stays until a read settles.
            connection.ControlsWanted = false;
            Volatile.Write(ref skipDuringRead, true);
            Volatile.Write(ref song, 44);
            connection.Wake("Song 44");
            await Until(() => connection.Snapshot?.SongId == "cloudy:47" || Volatile.Read(ref song) >= 47 && !Volatile.Read(ref skipDuringRead));
            Volatile.Write(ref skipDuringRead, false);
            await Until(() => connection.Snapshot?.SongId == $"cloudy:{Volatile.Read(ref song)}");
            check("A song change during a read never clears the Cloudy source", !sawNoSong && connection.Snapshot is not null);
            int beforeWake = Volatile.Read(ref stateReads);
            connection.Wake("Song 99");
            await Until(() => Volatile.Read(ref stateReads) > beforeWake, 500);
            check("A system session on another song has Cloudy read at once", Volatile.Read(ref stateReads) > beforeWake);

            Volatile.Write(ref signedIn, false);
            await Until(() => connection.Snapshot is { CanLike: false });
            check("Signing out prevents a heart press from opening Cloudy's login window",
                await connection.SetLikedAsync(connection.Snapshot!.SongId!, true) == DesktopCommandResult.Unavailable && heartPresses == 4);

            // Reconnect to the same protocol with the new commands. The lyrics page has hidden both controls.
            Volatile.Write(ref nullReply, true);
            await Until(() => connection.Snapshot is null);
            int legacyReads = Volatile.Read(ref controlReads);
            var player = new SocketPlayer(4);
            Volatile.Write(ref socketPlayer, player);
            Volatile.Write(ref nullReply, false);
            connection.ControlsWanted = true;
            await player.CheckAsync(connection, check);
            check("Cloudy's socket controls never inspect the window, even after a refusal", Volatile.Read(ref controlReads) == legacyReads);

            Volatile.Write(ref protocol, 6);
            Volatile.Write(ref nullReply, true);
            await Until(() => connection.Snapshot is null);
            Volatile.Write(ref socketPlayer, null);
            Volatile.Write(ref nullReply, false);
            await Until(() => connection.Error?.Contains("BrimDeck") == true);
            check("A newer Cloudy protocol is reported instead of failing silently", connection.Error?.Contains("BrimDeck") == true && connection.Snapshot is null);
            Volatile.Write(ref protocol, 3);
            connection.Wake("Cloudy protocol 3");
            await Until(() => connection.Error is { } error && !error.Contains("BrimDeck"));
            check("An old Cloudy protocol asks for a player update", connection.Error is { } old && old.Contains("Cloudy") && !old.Contains("BrimDeck"));

            // A compatible player replacing an unsupported one clears the warning on the next handshake.
            var preview = new SocketPlayer(5);
            Volatile.Write(ref socketPlayer, preview);
            connection.Wake("Cloudy protocol 5");
            await preview.CheckQueueAsync(connection, (name, ok) => check("Queue: " + name, ok));
            await preview.CheckAsync(connection, (name, ok) => check("Protocol 5: " + name, ok));
            await preview.CheckSourcesAsync(connection, check);
            await preview.CheckLyricsAsync(connection, check);
            check("Protocol 5 never falls back to window buttons, even without a like action", Volatile.Read(ref controlReads) == legacyReads);

            connection.Enabled = false;
            check("Disabling Cloudy releases its route", connection.Snapshot == null && connection.ProcessId == null && connection.Error == null);
        }
        finally
        {
            connection.Enabled = false;
            stop.Cancel();
            try { await task; }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }

        object State() => new { track = new { id = Volatile.Read(ref song).ToString(), name = "Fixture", duration_ms = 12000 },
            signed_in = Volatile.Read(ref signedIn), user_id = 7, ready = true, duration_ms = 12000,
            windows = new[] { new { name = "main", title = "Fixture - Cloudy", visible = false } } };
        CloudyControls ReadControls(int pid, CloudyWindowControls.Window window, bool nowPlaying)
        {
            if (pid != 101 || window.Title != "Fixture - Cloudy" || window.Visible) throw new InvalidOperationException();
            Interlocked.Increment(ref controlReads);
            // Each inspection meets the next song: three in a row, then the fixture lets a read settle.
            if (Volatile.Read(ref skipDuringRead) && Interlocked.Increment(ref song) >= 47) Volatile.Write(ref skipDuringRead, false);
            Action unrelated = () => throw new InvalidOperationException("An unrelated button was pressed.");
            return CloudyControls.Read([
                new("喜欢", "playlist", new(10, 20, 32, 32), unrelated),
                new("打开正在播放", "bar", new(10, 300, 32, 32), unrelated),
                new(Volatile.Read(ref liked) ? "取消喜欢" : "喜欢", "bar", new(46, 300, 32, 32), () =>
                {
                    Interlocked.Increment(ref heartPresses);
                    Volatile.Write(ref liked, !Volatile.Read(ref liked));
                    if (Volatile.Read(ref dropReply)) { Volatile.Write(ref dropReply, false); throw new IOException(); }
                }),
                new(modes[Volatile.Read(ref mode)], "bar", new(100, 300, 32, 32), () =>
                {
                    Interlocked.Increment(ref modePresses);
                    Volatile.Write(ref mode, (mode + 1) % modes.Length);
                }),
                new("上一首", "bar", new(140, 300, 32, 32), unrelated),
            ], nowPlaying);
        }
        async Task Serve()
        {
            while (!stop.IsCancellationRequested)
            {
                var peer = await server.AcceptAsync(stop.Token);
                _ = Handle(peer);
            }
        }
        async Task Handle(Socket peer)
        {
            using (peer)
            {
                Interlocked.Increment(ref connections);
                using var stream = new NetworkStream(peer);
                using var reader = new StreamReader(stream);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
                try
                {
                    while (await reader.ReadLineAsync(stop.Token) is { } line)
                    {
                        using var json = JsonDocument.Parse(line);
                        var request = json.RootElement;
                        object? reply;
                        switch (request.GetProperty("action").GetString())
                        {
                            case var _ when Volatile.Read(ref socketPlayer) is { } active:
                                reply = Volatile.Read(ref nullReply) ? null : active.Respond(request);
                                if (active.StallLyrics && request.GetProperty("action").GetString() == "get_lyrics") continue;
                                break;
                            case "hello":
                                Interlocked.Increment(ref hellos);
                                reply = Volatile.Read(ref nullReply) ? null : new { protocol = Volatile.Read(ref protocol), app = new { pid = 101, actions = new[] { "resume", "pause", "previous", "next", "seek" }.Select(name => new { name }) }, state = State() };
                                break;
                            case "state":
                                Interlocked.Increment(ref stateReads);
                                reply = Volatile.Read(ref nullReply) ? null : new { state = State() };
                                break;
                            default:
                                throw new InvalidOperationException("Unexpected Cloudy request.");
                        }
                        await writer.WriteLineAsync(JsonSerializer.Serialize(reply));
                    }
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }
            }
        }
    }

    // Protocol 4 takes an int64 in set_liked. Protocol 5 requires the exact strings from state.
    private sealed class SocketPlayer(int protocol)
    {
        private const long Song = 9_007_199_254_740_993;
        private sealed record QueueItem(string Source, string Id, string? EpisodeId, string Name, string Artist, long DurationMs, bool Local);
        private volatile string _id = Song.ToString(), _source = "netease", _accountSource = "netease", _user = "001";
        private volatile string _name = "Fixture";
        private volatile string? _episode;
        private volatile bool _switchAccount, _staleAccountOnce, _omitLikeOnReconnect;
        private volatile bool _liked, _skipOnLike, _dropReply;
        private volatile bool _canLike = true;
        private volatile string _mode = "order";
        private int _likes, _modes, _hellos;
        private volatile QueueItem[] _queue = InitialQueue();
        private int _queueRequests, _covers;
        private volatile bool _dropQueueReply;
        private static readonly byte[] CoverBytes = [0xFF, 0xD8, 0x10, 0x20, 0xFF, 0xD9];
        private sealed record Info(string Status, ulong Revision, long Offset = 0);
        private volatile bool _advertiseLyrics, _rejectOnce;
        public volatile bool StallLyrics;
        private volatile Info? _info;
        private volatile object? _payload;
        private Action? _onRead;
        private int _reads;

        private static QueueItem[] InitialQueue() =>
        [
            new("netease", Song.ToString(), null, "Fixture", "Artist A", 12_000, true),
            new("netease", "001:a/b%", "ep:01/2", "Episode one", "Host B", 61_000, false),
            new("local", "track-3", null, "Local recording", "", 0, true)
        ];
        private void ResetQueueFixture()
        {
            _queue = InitialQueue(); _id = Song.ToString(); _source = _accountSource = "netease";
            _episode = null; _name = "Fixture";
        }

        private object State(bool includeLyrics = false) => new
        {
            track = new { id = _id, source = protocol == 5 ? _source : null, episode_id = _episode, name = _name, local = true, duration_ms = 12000 },
            signed_in = true, user_id = protocol == 4 ? 7 : 0, user_ref = protocol == 5 ? new { source = _accountSource, id = _user } : null,
            now_playing = true, now_playing_calm = true,
            windows = new[] { new { name = "main", title = "Fixture - Cloudy", visible = false } },
            can_like = _canLike, liked = _liked, play_mode = _mode,
            lyrics_info = _info is { } info ? new { status = info.Status, revision = info.Revision, offset_ms = info.Offset } : null,
            lyrics = includeLyrics ? _payload : null,
            queue = protocol == 5 ? _queue.Select(entry => new { source = entry.Source, id = entry.Id, episode_id = entry.EpisodeId,
                name = entry.Name, artist = entry.Artist, duration_ms = entry.DurationMs, local = entry.Local }).ToArray() : null,
            queue_count = protocol == 5 ? _queue.Length : 0
        };

        public object Respond(JsonElement request)
        {
            switch (request.GetProperty("action").GetString())
            {
                case "hello":
                    if (protocol == 5 && (!request.TryGetProperty("protocol", out var version) || version.GetInt32() != 5))
                        return new { protocol, error = "Cloudy automation 5 requires cloudy-dev-mcp 5" };
                    Interlocked.Increment(ref _hellos);
                    var actions = new List<object> { new { name = "set_play_mode" } };
                    if (protocol == 5) { actions.Add(new { name = "play_queue_item" }); actions.Add(new { name = "get_cover" }); }
                    if (_advertiseLyrics) actions.Add(new { name = "get_lyrics" });
                    if (!_omitLikeOnReconnect) actions.Add(protocol == 5
                        ? new { name = "set_liked", sources = new[] { _accountSource } }
                        : new { name = "set_liked" });
                    return new { protocol, app = new { pid = 101, actions }, state = State() };
                case "state":
                    break;
                case "get_lyrics":
                    Interlocked.Increment(ref _reads);
                    var onRead = Interlocked.Exchange(ref _onRead, null);
                    bool wasReady = _info?.Status == "ready";
                    onRead?.Invoke();
                    if (_rejectOnce) { _rejectOnce = false; return new { error = "stale_target: skipped back" }; }
                    if (!_advertiseLyrics || !wasReady || request.GetProperty("source").GetString() != _source ||
                        request.GetProperty("id").GetString() != _id ||
                        (request.TryGetProperty("args", out var target) ? target.GetProperty("episode_id").GetString() : null) != _episode)
                        return new { error = "stale_target: another track" };
                    return new { state = State(includeLyrics: true) };
                case "set_liked":
                    if (protocol == 5)
                    {
                        bool expected = request.TryGetProperty("user_ref", out var userRef) && userRef.ValueKind == JsonValueKind.Object &&
                            userRef.GetProperty("source").GetString() == _accountSource && userRef.GetProperty("id").GetString() == _user;
                        if (_staleAccountOnce) { _staleAccountOnce = false; return new { error = "stale_account: signed-in account changed" }; }
                        if (!expected) return new { error = "set_liked was not prepared for the signed-in account" };
                    }
                    Interlocked.Increment(ref _likes);
                    if (_skipOnLike) { _skipOnLike = false; _id = (Song + 1).ToString(); }
                    var id = request.GetProperty("id");
                    bool matches = protocol == 4 ? id.GetInt64().ToString() == _id :
                        id.GetString() == _id && request.GetProperty("source").GetString() == _source &&
                        (request.TryGetProperty("args", out var args) ? args.GetProperty("episode_id").GetString() : null) == _episode;
                    if (!_canLike || !matches)
                        return new { error = "set_liked id does not match the current track" };
                    _liked = request.GetProperty("enabled").GetBoolean();
                    if (_switchAccount) { _switchAccount = false; _user = "002"; }
                    if (_dropReply) { _dropReply = false; throw new IOException(); }
                    break;
                case "set_play_mode":
                    Interlocked.Increment(ref _modes);
                    _mode = request.GetProperty("args").GetProperty("mode").GetString()!;
                    break;
                case "play_queue_item":
                    Interlocked.Increment(ref _queueRequests);
                    int index = request.GetProperty("index").GetInt32();
                    var queue = _queue;
                    if (index < 0 || index >= queue.Length) return new { error = "queue index is outside the current queue" };
                    var chosen = queue[index];
                    _id = chosen.Id; _source = chosen.Source; _episode = chosen.EpisodeId; _name = chosen.Name;
                    if (_dropQueueReply) { _dropQueueReply = false; throw new IOException(); }
                    break;
                case "get_cover":
                    Interlocked.Increment(ref _covers);
                    var source = request.GetProperty("source").GetString();
                    var trackId = request.GetProperty("id").GetString();
                    var coverArgs = request.GetProperty("args");
                    string? coverEpisode = coverArgs.TryGetProperty("episode_id", out var episodeValue) ? episodeValue.GetString() : null;
                    bool currentCover = _queue.Any(entry => entry.Source == source && entry.Id == trackId && entry.EpisodeId == coverEpisode);
                    if (protocol != 5 || !currentCover || coverArgs.GetProperty("size").GetInt32() != 96)
                        return new { error = "get_cover: stale target or unsupported size" };
                    return new { cover = CoverBytes };
                default:
                    throw new InvalidOperationException("Unexpected Cloudy request.");
            }
            return new { state = State() };
        }

        public async Task CheckQueueAsync(CloudyMediaConnection connection, Action<string, bool> check)
        {
            ResetQueueFixture();
            connection.Wake("queue fixture");
            await Until(() => connection.Snapshot?.Queue is { Count: 3, Items.Count: 3 } q && q.Items[0].Current);
            var listed = connection.Snapshot?.Queue;
            check("Cloudy lists every queue entry with its position, labels, duration and current marker",
                listed is { Count: 3, Items: [var first, var second, var third] } && first is
                    { Index: 0, Source: "netease", Id: "9007199254740993", EpisodeId: "", Title: "Fixture", Artist: "Artist A", Current: true, Local: true, Duration.TotalSeconds: 12 } &&
                second is { Index: 1, Source: "netease", Id: "001:a/b%", EpisodeId: "ep:01/2", Title: "Episode one", Artist: "Host B", Current: false, Local: false, Duration.TotalSeconds: 61 } &&
                third is { Index: 2, Source: "local", Id: "track-3", Title: "Local recording", Artist: "", Current: false, Local: true } && third.Duration == TimeSpan.Zero);
            if (listed is null) return;

            int covers = Volatile.Read(ref _covers), hellosBeforeCover = Volatile.Read(ref _hellos);
            var artwork = await connection.GetQueueCoverAsync(listed.Items[1], 96);
            check("get_cover returns Cloudy's image bytes by the exact source, opaque ID, episode and size without changing playback",
                artwork is not null && artwork.SequenceEqual(CoverBytes) && Volatile.Read(ref _covers) == covers + 1 &&
                Volatile.Read(ref _hellos) > hellosBeforeCover && _id == listed.Items[0].Id);

            var original = _queue;
            int requests = Volatile.Read(ref _queueRequests);
            _queue = [original[0], new("netease", "replacement", null, "A different song", "Other", 1_000, false), original[2]];
            check("A moved queue refuses the stale row without issuing its index",
                await connection.PlayQueueItemAsync(listed.Items[1]) == DesktopCommandResult.Unavailable &&
                Volatile.Read(ref _queueRequests) == requests && _id == original[0].Id);
            _queue = original;

            check("Selecting a row jumps Cloudy to that exact queue entry and publishes it as current",
                await connection.PlayQueueItemAsync(listed.Items[1]) == DesktopCommandResult.Sent &&
                Volatile.Read(ref _queueRequests) == requests + 1 && _id == "001:a/b%" && _source == "netease" && _episode == "ep:01/2" &&
                connection.Snapshot is { SongId: "cloudy:netease:001%3Aa%2Fb%25/ep%3A01%2F2", Queue: { } moved } &&
                moved.Items[1] is { Current: true, Title: "Episode one" } && moved.Items[0].Current == false);

            ResetQueueFixture();
            connection.Wake("queue restored");
            await Until(() => connection.Snapshot is { } restored && restored.SongId == $"cloudy:{Song}" &&
                restored.Queue is { Count: 3, Items.Count: 3 } q && q.Items[0].Current);
            requests = Volatile.Read(ref _queueRequests);
            _dropQueueReply = true;
            check("A lost queue reply is uncertain and is never replayed",
                await connection.PlayQueueItemAsync(listed.Items[1]) == DesktopCommandResult.Uncertain &&
                Volatile.Read(ref _queueRequests) == requests + 1 && _id == "001:a/b%");

            var many = Enumerable.Range(0, 120).Select(i => new QueueItem("netease", $"queue-{i}", null, $"Song {i}", "Artist", 1_000 + i, false)).ToArray();
            _queue = many; _id = many[0].Id; _source = "netease"; _episode = null; _name = many[0].Name;
            connection.Wake("queue of 120");
            await Until(() => connection.Snapshot?.Queue is { Count: 120, Items.Count: 100 });
            check("The list keeps the first 100 entries while retaining the full queue length",
                connection.Snapshot?.Queue is { Count: 120, Items.Count: 100 } page && page.Count == 120 &&
                page.Items[0] is { Index: 0, Current: true, Title: "Song 0" } && page.Items[99] is { Index: 99, Title: "Song 99" });

            ResetQueueFixture();
            connection.Wake("queue fixture restored");
            await Until(() => connection.Snapshot is { } restored && restored.SongId == $"cloudy:{Song}" &&
                restored.Queue is { Count: 3, Items.Count: 3 } q && q.Items[0].Current);
        }

        public async Task CheckAsync(CloudyMediaConnection connection, Action<string, bool> check)
        {
            string song = $"cloudy:{Song}";
            await Until(() => connection.Snapshot?.SongId == song && connection.Error is null);
            if (protocol == 4)
                check("A player that does not advertise the queue command exposes no queue", connection.Snapshot?.Queue is null);
            check("Cloudy accepts the handshake and clears any previous protocol warning", connection.Error is null && connection.Snapshot?.SongId == song);
            check("A matched download on Cloudy's quiet lyrics page has a heart and mode without buttons",
                connection.Snapshot is { CanLike: true, Liked: false, CanRepeat: true, CanShuffle: true, Shuffle: false, Repeat: MediaRepeat.None });
            bool lostHeart = false;
            void Observe() { if (connection.Snapshot is not { CanLike: true }) lostHeart = true; }
            connection.Changed += Observe;
            check("Cloudy's like reply updates the heart before the command completes",
                await connection.SetLikedAsync(song, true) == DesktopCommandResult.Sent && connection.Snapshot?.Liked == true && _liked);
            check("Repeating the same desired heart state never toggles it off",
                await connection.SetLikedAsync(song, true) == DesktopCommandResult.Sent && _liked && _likes == 1);
            check("Cloudy receives an explicit false to unlike without losing the heart",
                await connection.SetLikedAsync(song, false) == DesktopCommandResult.Sent && connection.Snapshot?.Liked == false && !_liked && !lostHeart);
            connection.Changed -= Observe;
            _liked = true;
            _mode = "one";
            await Until(() => connection.Snapshot is { Liked: true, Repeat: MediaRepeat.Track });
            check("Polling picks up a refused unlike and a player-side mode change",
                connection.Snapshot is { Liked: true, Repeat: MediaRepeat.Track });

            foreach (var (mode, name, repeat) in new[]
            {
                (MusicPlaybackMode.Shuffle, "shuffle", MediaRepeat.None), (MusicPlaybackMode.Order, "order", MediaRepeat.None),
                (MusicPlaybackMode.List, "loop", MediaRepeat.List), (MusicPlaybackMode.Track, "one", MediaRepeat.Track)
            })
            {
                int before = _modes;
                var result = await connection.SetPlaybackModeAsync(mode);
                check($"Cloudy sets {name} in one request and returns the selected mode",
                    result == DesktopCommandResult.Sent && _mode == name && _modes == before + 1 &&
                    connection.Snapshot?.Shuffle == (mode == MusicPlaybackMode.Shuffle) && connection.Snapshot?.Repeat == repeat);
            }

            _canLike = false;
            check("An explicit can_like=false prevents a write even for a signed-in account and positive ID",
                await connection.SetLikedAsync(song, false) == DesktopCommandResult.Unavailable && _likes == 2 &&
                connection.Snapshot is { CanLike: false, Liked: false });
            _canLike = true;
            _skipOnLike = true;
            check("Cloudy can reject a skip between validation and dispatch without a second click",
                await connection.SetLikedAsync(song, false) == DesktopCommandResult.Unavailable && _liked && _likes == 3);
            await Until(() => connection.Snapshot?.SongId == $"cloudy:{Song + 1}");
            check("The refused command refreshes the new song and rejects further stale clicks",
                await connection.SetLikedAsync(song, false) == DesktopCommandResult.Unavailable && _likes == 3);
            _dropReply = true;
            check("A dropped Cloudy socket reply leaves an uncertain write",
                await connection.SetLikedAsync($"cloudy:{Song + 1}", false) == DesktopCommandResult.Uncertain);
            await Until(() => connection.Snapshot is { CanLike: true, Liked: false });
            check("Reconnecting recovers the actual heart without replay", _likes == 4 && connection.Snapshot is { CanLike: true, Liked: false });
        }

        public async Task CheckLyricsAsync(CloudyMediaConnection connection, Action<string, bool> check)
        {
            // Changing the main source refreshes app.actions. First advertise only the summary.
            _id = "0007:曲"; _episode = null; _source = "demo";
            _info = new("ready", 1, 300);
            connection.Wake("summary only");
            await Until(() => connection.Snapshot?.SongId?.StartsWith("cloudy:demo:") == true);
            check("Even a Cloudy state with a summary needs the get_lyrics capability",
                connection.Snapshot is { PlayerLyrics: null, PlayerLyricsOffset: 0 } && _reads == 0);
            _advertiseLyrics = true;
            _info = new("loading", 0);
            _accountSource = "demo";
            connection.Wake("lyrics capability");
            await Until(() => connection.Snapshot?.PlayerLyrics != null);
            var loading = connection.Snapshot!.PlayerLyrics!;
            using var stop = new CancellationTokenSource();
            var waiting = loading.ReadAsync(stop.Token);
            check("While Cloudy loads, the lookup waits without asking for lyrics", !waiting.IsCompleted && _reads == 0);

            async Task<PlayerLyrics> Change(Info info)
            {
                var old = connection.Snapshot!.PlayerLyrics;
                _info = info;
                connection.Wake($"lyrics {info.Revision} {info.Status}");
                await Until(() => connection.Snapshot?.PlayerLyrics is { } next && next != old);
                return connection.Snapshot?.PlayerLyrics is { } next && next != old ? next
                    : throw new TimeoutException($"Cloudy did not publish {info.Status} revision {info.Revision}.");
            }

            _payload = new { lines = new[] { new { start_ms = 1200, text = "Line", timed = false } } };
            var first = await Change(new("ready", 1));
            stop.Cancel();
            try { await waiting; } catch (OperationCanceledException) { }
            check("No Cloudy lyric body is read by a state poll, including the first ready one", waiting.IsCanceled && _reads == 0);
            var lines = await Task.WhenAll(first.ReadAsync(default), first.ReadAsync(default));
            check("Two consumers share one passive Cloudy read with the original opaque ID and no episode args",
                _reads == 1 && lines[0] is { Synced: true, Lines: [{ Seconds: 1.2, Text: "Line", Words: null }] } &&
                ReferenceEquals(lines[0], lines[1]) && connection.Snapshot?.PlayerLyrics == first);

            _info = new("ready", 1, -210);
            connection.Wake("offset");
            await Until(() => connection.Snapshot?.PlayerLyricsOffset == -.21);
            check("A paused Cloudy offset change updates the clock without reading the song again",
                connection.Snapshot is { State: MediaState.Paused, PlayerLyricsOffset: -.21 } current && current.PlayerLyrics == first &&
                ReferenceEquals(await current.PlayerLyrics.ReadAsync(default), lines[0]) && _reads == 1);

            _payload = new
            {
                lines = new object[]
                {
                    new { start_ms = 1200, text = "🌧️ 好！", translation = "Test", roman = "hao", timed = true,
                        words = new[] { new { text = " 🌧️ ", start_ms = 1200, end_ms = 1600 }, new { text = "好！ ", start_ms = 1750, end_ms = 2500 } } },
                    new { start_ms = 2600, text = "Mismatch", translation = "Keep", timed = true,
                        words = new[] { new { text = "Other", start_ms = 2600, end_ms = 2800 } } },
                    new { start_ms = 3100, text = "Line", timed = false, words = new[] { new { text = "Line", start_ms = 3100, end_ms = 3300 } } },
                    new { start_ms = 4000, text = "Invalid", timed = true, words = new[] { new { text = "Invalid", start_ms = 4000, end_ms = 3500 } } },
                    new { start_ms = 5100, text = "Broken", timed = true, words = "bad" }
                }
            };
            _onRead = () => _info = new("ready", 3, 150);
            var newer = await Change(new("ready", 2));
            var supplied = await newer.ReadAsync(default);
            check("Late Cloudy word timing retains UTF-16 text, punctuation, gaps, translation and romanization",
                supplied is { Source: "Cloudy", HasTranslations: true, Lines.Count: 5 } &&
                supplied.Lines[0] is { Text: "🌧️ 好！", Translation: "Test", Roman: "hao",
                    Words: [{ Time: 1.2, Duration: .4, Count: 4 }, { Time: 1.75, Duration: .75, Count: 2 }] } &&
                supplied.Karaoke(1.7).Sweep is { Sung: 4, Rate: 0 });
            check("Invalid, mismatching or invented words leave each line and its translation intact",
                supplied?.Lines[1].Translation == "Keep" && supplied.Lines.Skip(1).All(line => line.Words == null));
            check("The get_lyrics response owns its newer revision and offset across later control replies",
                await connection.SetPlaybackModeAsync(MusicPlaybackMode.Order) == DesktopCommandResult.Sent &&
                connection.Snapshot is { PlayerLyricsOffset: .15 } updated && updated.PlayerLyrics == newer &&
                ReferenceEquals(await updated.PlayerLyrics.ReadAsync(default), supplied) && _reads == 2);

            var instrumental = await Change(new("instrumental", 4));
            check("Instrumental needs neither a lyrics nor a fallback request",
                await instrumental.ReadAsync(default) is { Instrumental: true, Lines.Count: 0 } && _reads == 2);
            foreach (var status in new[] { "none", "failed" })
            {
                _info = new(status, 5);
                connection.Wake(status);
                await Until(() => connection.Snapshot?.PlayerLyrics == null);
                check($"Cloudy {status} leaves the usual lookup available without a lyric read",
                    connection.Snapshot is { PlayerLyrics: null, CanRepeat: true } && _reads == 2);
                await Change(new("instrumental", 6));
            }

            _episode = "ep:1/2";
            _payload = new { plain = true, lines = new[] { new { start_ms = 0, text = "B" }, new { start_ms = 0, text = "A" } } };
            var episode = await Change(new("ready", ulong.MaxValue));
            check("An episode uses its original ID and plain lyrics retain order and have no timeline",
                await episode.ReadAsync(default) is { Synced: false, Lines: [{ Text: "B" }, { Text: "A" }] } && _reads == 3);
            _episode = "ep:2/2";
            connection.Wake("episode changed");
            await Until(() => connection.Snapshot?.PlayerLyrics != episode);
            var nextEpisode = connection.Snapshot!.PlayerLyrics!;
            _onRead = () => _episode = "ep:3/3";
            var stale = nextEpisode.ReadAsync(default);
            try { await stale; } catch (OperationCanceledException) { }
            await Until(() => connection.Snapshot?.PlayerLyrics != nextEpisode);
            check("A stale target cancels the lookup and refreshes a different episode with the same revision",
                stale.IsCanceled && connection.Snapshot?.PlayerLyrics is { } fresh && fresh != nextEpisode && _reads == 4);
            _payload = new { lines = new[] { new { start_ms = "bad", text = "Broken" } } };
            var malformed = connection.Snapshot!.PlayerLyrics!;
            check("Malformed optional lyrics allow fallback and leave Cloudy's control connection intact",
                await malformed.ReadAsync(default) == null && await connection.SetPlaybackModeAsync(MusicPlaybackMode.List) == DesktopCommandResult.Sent &&
                connection.Snapshot?.PlayerLyrics == malformed && connection.Error == null && _reads == 5);

            _payload = new { lines = new[] { new { start_ms = 900, text = "Reconnected" } } };
            var dropped = await Change(new("ready", 10));
            _onRead = () => throw new IOException();
            await dropped.ReadAsync(default);
            await Until(() => connection.Snapshot?.PlayerLyrics is { } next && next != dropped);
            check("A reconnect invalidates the old Cloudy lyrics even for the same track, PID and revision",
                connection.Snapshot?.PlayerLyrics is { } currentReader && currentReader != dropped &&
                await currentReader.ReadAsync(default) is { Lines: [{ Text: "Reconnected" }] } && _reads == 7 && connection.Error == null);

            _rejectOnce = true;
            var returned = await Change(new("ready", 11));
            check("A skip away and back before the refresh does not leave Cloudy stuck on a cancelled read",
                await returned.ReadAsync(default) is { Lines: [{ Text: "Reconnected" }] } && connection.Snapshot?.PlayerLyrics == returned && _reads == 9);
            _onRead = () => _info = new("instrumental", 13);
            var retired = await Change(new("ready", 12));
            var replaced = retired.ReadAsync(default);
            try { await replaced; } catch (OperationCanceledException) { }
            check("An instrumental reported during the read replaces stale lines without a second request",
                replaced.IsCanceled && connection.Snapshot?.PlayerLyrics is { } silent &&
                await silent.ReadAsync(default) is { Instrumental: true } && _reads == 10);

            _payload = new { lines = Array.Empty<object>() };
            var empty = await Change(new("ready", 14));
            check("An empty Cloudy body allows the normal fallback without repeated reads",
                await empty.ReadAsync(default) == null && await empty.ReadAsync(default) == null && _reads == 11);
            var stuck = await Change(new("loading", 0));
            check("A Cloudy song stuck loading yields to fallback without a get_lyrics request",
                await stuck.ReadAsync(default).WaitAsync(TimeSpan.FromSeconds(6)) == null && _reads == 11 && connection.Snapshot?.PlayerLyrics == stuck);

            // The player answers state and control requests, but never answers get_lyrics. A new
            // lookup key on every reconnect would cancel the panel and preview's online fallback.
            _payload = new { lines = new[] { new { start_ms = 1000, text = "AB", timed = true,
                words = new[] { new { text = "A", start_ms = 1000, end_ms = 1000 }, new { text = "B", start_ms = 3000, end_ms = 4000 } } } } };
            StallLyrics = true;
            var stalled = await Change(new("ready", 15));
            int beforeReconnect = Volatile.Read(ref _hellos);
            var fallback = await stalled.ReadAsync(default).WaitAsync(TimeSpan.FromSeconds(8));
            await Until(() => Volatile.Read(ref _hellos) >= beforeReconnect + 2 || connection.Snapshot?.PlayerLyrics != stalled);
            check("Repeated Cloudy lyric timeouts preserve the online lookup across reconnects and leave controls usable",
                fallback == null && await connection.SetPlaybackModeAsync(MusicPlaybackMode.Order) == DesktopCommandResult.Sent &&
                connection.Snapshot?.PlayerLyrics == stalled && await stalled.ReadAsync(default) == null && _reads == 13 && connection.Error == null);
            StallLyrics = false;
            var restored = await Change(new("ready", 16));
            var recovered = await restored.ReadAsync(default);
            check("A new Cloudy revision replaces the fallback and keeps zero-duration words instantaneous across a gap",
                recovered?.Karaoke(2).Sweep is { Sung: 1, Rate: 0 } && recovered.Karaoke(3.5).Sweep.Sung == 1.5 && _reads == 14);
        }

        public async Task CheckSourcesAsync(CloudyMediaConnection connection, Action<string, bool> check)
        {
            string netease = connection.Snapshot!.SongId!;
            int writes = _likes;
            _source = "local";
            connection.Wake("unsupported source");
            await Until(() => connection.Snapshot is { CanLike: false });
            check("A source outside set_liked.sources cannot receive a like even if the state says can_like",
                connection.Snapshot is { CanLike: false, CanRepeat: true } &&
                await connection.SetLikedAsync(connection.Snapshot!.SongId!, true) == DesktopCommandResult.Unavailable && _likes == writes);

            int hellos = _hellos;
            _source = _accountSource = "other";
            connection.Wake("other source");
            await Until(() => connection.Snapshot is { CanLike: true });
            check("Switching Cloudy's main source refreshes the advertised actions on the open connection",
                connection.Snapshot is { CanLike: true } && _hellos == hellos + 1);
            string other = connection.Snapshot!.SongId!;
            check("A numeric ID on another source cannot reuse the NetEase lyrics or a stale heart click",
                other == $"cloudy:other:{Song + 1}" && await connection.SetLikedAsync(netease, true) == DesktopCommandResult.Unavailable && _likes == writes);

            _id = "001:a/b%";
            _episode = "ep:01/2";
            connection.Wake("first episode");
            await Until(() => connection.Snapshot?.SongId != other);
            string first = connection.Snapshot!.SongId!;
            check("Cloudy receives the exact source, opaque ID and episode ID",
                await connection.SetLikedAsync(first, true) == DesktopCommandResult.Sent && _liked && _likes == writes + 1);
            _episode = "ep:02/2";
            connection.Wake("next episode");
            await Until(() => connection.Snapshot?.SongId != first);
            string second = connection.Snapshot!.SongId!;
            check("Episodes sharing the same audio reject each other's clicks",
                first != second && await connection.SetLikedAsync(first, false) == DesktopCommandResult.Unavailable && _likes == writes + 1);
            _staleAccountOnce = true;
            check("Cloudy's stale_account refusal leaves the heart unchanged when the account switched before execution",
                await connection.SetLikedAsync(second, false) == DesktopCommandResult.Unavailable && _likes == writes + 1 && _liked);
            _switchAccount = true;
            check("A like reply from another user_ref cannot confirm the original account's change",
                await connection.SetLikedAsync(second, false) == DesktopCommandResult.Uncertain && _likes == writes + 2);
            check("Cloudy keeps its handshake for other songs and users of the same source", _hellos == hellos + 1);

            _omitLikeOnReconnect = true;
            _dropReply = true;
            check("A lost response reconnects without replaying the episode like",
                await connection.SetLikedAsync(second, true) == DesktopCommandResult.Uncertain && _likes == writes + 3);
            await Until(() => connection.Snapshot is { CanLike: false, CanRepeat: true });
            check("Cloudy without set_liked still reports the mode and leaves the heart unavailable",
                connection.Snapshot is { CanLike: false, CanRepeat: true } &&
                await connection.SetLikedAsync(second, false) == DesktopCommandResult.Unavailable && _likes == writes + 3);
        }
    }

    private static async Task Until(Func<bool> condition, int milliseconds = 10_000)
    {
        using var timeout = new CancellationTokenSource(milliseconds);
        try { while (!condition()) await Task.Delay(15, timeout.Token); }
        catch (OperationCanceledException) { }
    }
}
