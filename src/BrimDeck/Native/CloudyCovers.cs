using BrimDeck.Core;

namespace BrimDeck.Native;

internal sealed partial class CloudyMediaConnection
{
    // Queue artwork comes from Cloudy's own cache. A short-lived connection keeps a cache miss (which may wait
    // for Cloudy to download the picture) from blocking state polls, playback commands or lyrics on the main wire.
    public async Task<byte[]?> GetQueueCoverAsync(MediaQueueItem item, int size)
    {
        if (string.IsNullOrEmpty(item.Source) || string.IsNullOrEmpty(item.Id)) return null;
        CancellationToken lifetime;
        lock (_lifetime)
        {
            if (_enabled == null) return null;
            lifetime = _enabled.Token;
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        var token = timeout.Token;
        await _coverSlots.WaitAsync(token).ConfigureAwait(false);
        using var wire = new Wire();
        try
        {
            await wire.ConnectAsync(_path, token).ConfigureAwait(false);
            if (!wire.CanGetCover) return null;
            object args = string.IsNullOrEmpty(item.EpisodeId) ? new { size } : new { size, episode_id = item.EpisodeId };
            var reply = await wire.RequestAsync(new { action = "get_cover", source = item.Source, id = item.Id, args }, token).ConfigureAwait(false);
            return string.IsNullOrEmpty(reply.Error) && reply.Cover is { Length: > 0 } cover ? cover : null;
        }
        catch (Exception ex) when (TransportFailure(ex) || ex is UnsupportedException) { return null; }
        finally { _coverSlots.Release(); }
    }
}
