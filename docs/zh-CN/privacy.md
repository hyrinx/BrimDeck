# 数据与隐私

BrimDeck 仅读取应用已有的登录状态与用量记录，不会修改、续期或注销它们的登录，也不会上传会话内容或收集使用数据。剪贴板记录、文件中转、系统监控和设备电量的数据都只在本机使用。

## 读取的数据

下表列出默认位置。同步 TRAE、Grok Build、千问办公、QwenWork 或 Grok Bot 时，BrimDeck 会在当前 Windows 会话中检查对应应用的启动参数，识别 `--user-data-dir` 指定的本地绝对路径。BrimDeck 只在内存中缓存识别出的目录和进程编号，不保存完整命令行。应用退出或同时使用多个无法区分的目录时，BrimDeck 按环境变量或默认目录查找。

TRAE 和 Grok Build 支持 `VSCODE_APPDATA`，Grok Bot 支持 `SAND_USER_DATA_DIR`。BrimDeck 只能读取自己启动时继承的环境变量。ZCode 的会话数据库也可由 `ZCODE_SESSION_DB_PATH`、`ZCODE_SESSION_DB` 或 `cli\config.json` 中的 `storage.sessionDbPath` 指定。

在 BrimDeck 设置中登录的配额来源，可以逐行登录不同的账号。升级后，原有各行继续使用原来的登录。重新登录或退出只影响当前行。各行仍共用同一统计应用的本机用量记录。

| 工具 | 配额 | Token 用量与费用 |
| --- | --- | --- |
| Claude | 读取 Claude Code 的登录（`%USERPROFILE%\.claude\.credentials.json`），不可用时改用 Claude 桌面版的登录，向 Anthropic 查询账户用量。账户同时属于多个组织（例如个人 Pro 与 Team）时，用桌面版为各组织保存的登录分别查询。每一行可以单独关闭"联网获取额度"：关闭的行不读取登录、不联网，只显示 Claude 桌面版在本机记录的额度（`plan-usage-history.json`） | 读取 Claude Code 的本地会话记录（`projects\**\*.jsonl`），不含 Claude 桌面版的普通聊天 |
| Codex | 读取 `%USERPROFILE%\.codex\auth.json` 中的登录，向 OpenAI 查询账户用量；查询失败时显示会话记录中的配额，并标明可能已过时 | 读取本地会话记录（`sessions` 与 `archived_sessions`） |
| Antigravity | 从正在运行的 Antigravity 桌面版或 Antigravity IDE 的本机服务（仅限 127.0.0.1）读取；读数超过 24 小时或额度窗口已重置时停止显示，过期数据在下次保存时从缓存文件移除。未发现可访问的本地服务端点且已开启“通过 CLI 读取”（默认关闭）时，在后台运行 `agy -p /usage` 读取，每次同步读取一次，运行时不允许它打开浏览器 | 读取 `%USERPROFILE%\.gemini` 下桌面版与 CLI 的本地会话数据库 |
| Grok Build | 以只读方式从 `%APPDATA%\Cursor\User\globalStorage\state.vscdb` 读取登录，向 Grok Build 查询账户用量 | 向 Grok Build 查询账户用量明细，包含该账户在其他设备上的用量 |
| Grok Bot | 读取 Grok Bot 桌面版自己的登录（`%APPDATA%\Grok Bot\sand-secrets.json`），向 Grok Build 查询该账户的每周额度。每一行可以单独关闭"联网获取额度"：关闭的行不读取登录、不联网，只显示 Grok Bot 桌面版在本机缓存的每周额度（`%APPDATA%\Grok Bot\sand-client-persistence`） | 不提供 |
| ZCode | 读取 ZCode 的登录，查询 Coding Plan、Start Plan 与 MCP 每日额度 | 读取本地请求记录（`%USERPROFILE%\.zcode\cli\db\db.sqlite`） |
| DeepSeek Harness | 读取 DeepSeek Harness 的登录（`%USERPROFILE%\.dsh\.credentials.yaml`），向 DeepSeek 开放平台查询账户余额与累计消费金额；未登录账户时，使用其中保存的 API 密钥查询余额 | 读取本地会话记录（`%USERPROFILE%\.dsh\sessions`） |
| GitHub Copilot | 自动读取时，先按 `~/.copilot/data.db` 中的默认账户从 Windows 凭据管理器读取桌面版登录，仅向 `api.github.com/copilot_internal/user` 查询配额。其次通过 Copilot SDK 查询 Copilot CLI 账户。最后按 VS Code 当前账户标识匹配 `%LOCALAPPDATA%\copilot\copilot-user-cache.json` 中的快照，显示快照时间。选择“登录 Copilot”后，登录由 Copilot 保存，BrimDeck 仅保存账户标识，只查询这个账户。选择“退出登录”后，BrimDeck 清除所选账户标识，恢复自动读取，不会退出其他客户端的账户 | 读取 `~/.copilot/session-state/*/events.jsonl`（支持 `COPILOT_HOME`），按模型请求去重。统计本机全部账户和自定义模型的用量，不包含未记录用量的请求 |
| Kimi Code | 读取 Kimi Code 的登录（`%USERPROFILE%\.kimi-code\credentials\` 下的 `kimi-code.json`，海外版为 `kimi-code-env-…json`）、服务地址与站点设置（`config.toml`，以及可选的 `region` 文件），向所选站点（api.kimi.com 或 api.kimi.ai）查询套餐额度与会员等级；不续期登录，不修改 Kimi Code 的任何文件 | 读取本地会话记录（`%USERPROFILE%\.kimi-code\sessions`） |
| OpenCode | 以只读方式读取 OpenCode 数据库（`%USERPROFILE%\.local\share\opencode\opencode.db`）中的 OpenCode Console 登录，没有时读取同一目录下 `auth.json` 中的 API 密钥，向 opencode.ai 查询 OpenCode Go 额度；不续期登录，不修改 OpenCode 的任何文件 | 以只读方式读取同一数据库中的模型请求记录 |
| Hermes | 不读取登录，不查询额度 | 以只读方式读取每个 profile 的 `state.db`（`%LOCALAPPDATA%\hermes` 及其下的 `profiles`）中的用量合计，不读取会话内容 |
| Command Code | 读取 Command Code 的登录密钥（`%USERPROFILE%\.commandcode\auth.json`），向 api.commandcode.ai 查询套餐额度、账期与本账期用量；不修改 Command Code 的任何文件 | 读取本地会话记录（`%USERPROFILE%\.commandcode\projects`）与模型目录中的单价（`%USERPROFILE%\.commandcode\cache\model-catalog`） |
| WorkBuddy | 使用在设置中通过 WorkBuddy 官网登录获得的凭据（加密保存在 BrimDeck 设置目录的 `secrets.dat`），向 www.workbuddy.cn 查询关联账号、个人积分余额、套餐名称与周期以及企业成员用量和限额。账号标识与企业名称随凭据加密保存，企业配额仅在内存中缓存。登录凭据过期时向同一地址续期。BrimDeck 不读取 WorkBuddy 桌面版的登录，不修改 WorkBuddy 的任何文件 | 读取本地会话记录（`%USERPROFILE%\.workbuddy\projects`）中的 Token 数 |
| WorkBuddy AI | 与 WorkBuddy 相同，凭据单独保存，只发往 www.workbuddy.ai；不读取 WorkBuddy AI 桌面版的登录 | 读取本地会话记录（`%USERPROFILE%\.workbuddy-ai\projects`）中的 Token 数 |
| CodeBuddy | 通过浏览器独立登录，凭据在本机加密保存，仅向 www.codebuddy.ai 请求账号、积分和企业额度及续期 | 读取 `%USERPROFILE%\.codebuddy\projects` 下的 JSONL，以及 `%LOCALAPPDATA%\CodeBuddyExtension\Data` 下 CodeBuddyIDE 历史索引中的用量和消息元数据中的模型名 |
| CodeBuddy CN | 独立保存登录凭据，仅发往 www.codebuddy.cn | 合并在 CodeBuddy 中 |
| Xiaomi MiMo 桌面订阅 | 使用在设置中通过浏览器登录小米账号获得的登录信息（加密保存在 BrimDeck 设置目录的 `mimo-session*.dat`），向 mimo-server-cn.xiaomimimo.com 查询桌面版会员额度，过期时经 account.xiaomi.com 续期；登录时打开的浏览器窗口使用独立的临时目录，登录后删除 | 读取本地数据库（`%USERPROFILE%\.local\share\mimocode\mimocode.db`） |
| Xiaomi MiMo | 读取 Xiaomi MiMo 桌面版与 MiMo Code CLI 保存的开放平台密钥（`%USERPROFILE%\.local\share\mimocode\auth.json`），向 api.xiaomimimo.com 查询余额与本月扣费，向对应集群的 token-plan 地址查询 Token Plan 额度；不修改这个文件 | 使用 Xiaomi MiMo 的本机记录 |
| Qoder、Qoder CN | 读取 Qoder 桌面版的登录（`%APPDATA%\com.qoder.app.stable\auth.v1.dat`，按 Windows 当前用户解密），用其中的令牌向 Qoder 的服务器（`openapi.qoder.sh`）查询积分与套餐；令牌只发往这个服务器。没有可用的桌面版登录时，在后台启动本机的 Qoder CLI，使用 CLI 的登录（`%USERPROFILE%\.qoder\.auth\user`，由 CLI 自己读取）查询；都不可用时，向正在运行的 Qoder IDE 的本机端口查询（端口记录在 `%APPDATA%\Qoder\SharedClientCache\.info.json`）。不续期登录，不修改这些文件。Qoder CN 对应 `.qoder-cn`、`com.qodercn.app.stable`、`QoderCN` 与 `openapi.qoder.com.cn` | 以只读方式读取 Qoder IDE 的本地数据库（`%APPDATA%\Qoder\SharedClientCache\cache\db\local.db`）与模型列表（`User\globalStorage\state.vscdb`），以及 CLI 与桌面版的会话记录（`%USERPROFILE%\.qoder\projects`）；在设置中开启“CLI 与桌面版 Token”时，为当前用户设置环境变量 `QODER_EXPOSE_TOKEN_USAGE`（Qoder CN 为 `QODERCN_EXPOSE_TOKEN_USAGE`）；设置中显示这一行时，每隔几秒读取正在运行的 Qoder CLI 与桌面版进程是否带有这个变量 |
| 千问办公、QwenWork | 读取桌面版保存的登录（千问办公为 `%APPDATA%\QwenWorkCN\auth-v2.dat`，QwenWork 为 `%APPDATA%\QwenWork\auth-v2.dat`，按 Windows 当前用户解密），只向登录中记录的服务地址查询剩余积分与套餐：千问办公只发往 qwenwork.cn 下的地址（gateway.qwenwork.cn），QwenWork 只发往 qwenwork.ai 下的地址（gateway.qwenwork.ai）；不续期登录，不修改这个文件 | 以只读方式读取对话引擎的数据库（千问办公为 `%USERPROFILE%\.qwenworkcn\.harness\` 下各引擎目录中的 `qwenwork\qwenwork.db`，QwenWork 为 `%USERPROFILE%\.qwenwork\.harness\` 下的同名文件）与档位名称（`%APPDATA%\QwenWorkCN\data\dynamic-text\qwenwork.json`，QwenWork 为 `%APPDATA%\QwenWork` 下的同名文件） |
| TRAE、TRAE CN | 读取客户端保存的登录（TRAE 为 `%APPDATA%\Trae` 或 `TRAE SOLO` 下 `User\globalStorage\storage.json` 中的 `iCubeAuthInfo://icube.cloudide` 或其他以 `iCubeAuthInfo://` 开头的登录键，TRAE CN 为 `Trae CN` 或 `TRAE SOLO CN` 下的同名键），只向登录中记录的服务地址查询套餐与用量：TRAE 只发往 trae.ai 下的地址，TRAE CN 只发往 trae.cn 下的地址；不续期登录，不修改客户端文件 | 以只读方式在内存中解密读取本机对话数据库（`ModularData\ai-agent\database.db` 及同目录 `-wal`）中的模型与 Token 记录，不向磁盘写入解密后的文件 |
| 千问、QwenCloud | 使用在设置中通过浏览器登录获得的凭据（加密保存在 BrimDeck 设置目录的 `secrets.dat`）查询 Token Plan、账户余额与本月扣费。千问的凭据只发往 t.qianwenai.com、cli.qianwenai.com 与 cs-data.qianwenai.com；QwenCloud 的凭据只发往 t.qwencloud.com 与 cli.qwencloud.com。凭据不续期 | 不提供 |
| 豆包、Dola | 使用在设置中通过独立浏览器窗口登录获得的会话（分别加密保存在 BrimDeck 设置目录的 `doubao-quota-session*.dat` 与 `dola-quota-session*.dat`），向 www.doubao.com 或 www.dola.com 查询个人、团队与企业订阅额度及额度包；登录窗口使用独立临时目录，登录后删除 | 不提供 |
| Muse | 使用在设置中通过独立浏览器窗口登录获得的会话（加密保存在 BrimDeck 设置目录的 `muse-session*.dat`），向 muse.ai 查询每周额度与额外购买的 Token；登录窗口使用独立临时目录，登录后删除；不读取 Muse 桌面版的登录 | 不提供 |
| 火山方舟、BytePlus ModelArk | 使用在设置中填写的 AK/SK，或通过浏览器登录获得的临时凭据（均加密保存在 BrimDeck 设置目录的 `secrets.dat`；登录经 signin.volcengine.com / signin.byteplus.com 授权与自动续期），向 ark.cn-beijing.volcengineapi.com 与 open.volcengineapi.com（火山方舟）或 ark.ap-southeast-1.byteplusapi.com 与 billing.byteplusapi.com（BytePlus ModelArk）查询个人与团队/企业的 Coding Plan、Agent Plan 额度与账户余额。AK/SK 只用于对请求签名，Secret Access Key 不以明文传输 | 不提供 |
| 智谱 GLM、Z.ai GLM、Xiaomi MiMo API、Xiaomi MiMo Token Plan、DeepSeek、Kimi Code API、Kimi 开放平台、OpenCode Go、Command Code API、OpenRouter、New API、Sub2API、自定义 | 使用在设置中填写的密钥与站点地址；Kimi Code API 的密钥只发往 api.kimi.com 与 api.kimi.ai，读取的额度不写入 `kimi-quota.json`；Kimi 开放平台的密钥只发往 api.moonshot.cn 与 api.moonshot.ai；OpenCode Go 的密钥只发往 opencode.ai；Command Code API 的密钥只发往 api.commandcode.ai；Xiaomi MiMo API 的密钥只发往 api.xiaomimimo.com；Xiaomi MiMo Token Plan 的密钥只发往 token-plan-cn、token-plan-sgp 与 token-plan-ams.xiaomimimo.com；OpenRouter 的密钥只发往 openrouter.ai。密钥只通过 HTTPS 或发往本机地址；New API、Sub2API、自定义来源打开“允许 HTTP”后，也会通过 HTTP 以明文发送 | 不提供 |

- 设置了 `CLAUDE_CONFIG_DIR`、`CODEX_HOME`、`ZCODE_HOME`、`DSH_HOME` 或 `KIMI_CODE_HOME`（须为绝对路径）时，从该目录读取。OpenCode 按 `XDG_DATA_HOME` 与 `OPENCODE_DB` 确定数据库位置。
- 这些账户接口与本地数据格式并非公开的稳定接口。无法读取时，面板显示实际状态，不会显示虚构的数值。
- QueMusic 播放本地歌曲时，BrimDeck 从 QueMusic 的设置文件（`%LOCALAPPDATA%\BroNekoX\QueMusic.ini`）的播放记录中找到正在播放的文件，读取该文件的标签，以及同一目录下同名的 `.lrc`、`.txt` 文件，用来显示歌词。这些文件只在本机读取，不修改，也不上传。QueMusic 在线播放网易云音乐、酷狗音乐或 QQ 音乐的歌曲时，BrimDeck 从同一播放记录中读取歌曲编号，发送给对应平台的歌词服务以查询这首歌的歌词。
- 汽水音乐播放时，BrimDeck 读取汽水音乐的播放队列文件（`%APPDATA%\SodaMusic\LunaStorage\QueueCache`），按歌名、歌手和时长找到正在播放的歌曲编号，再把编号发送给汽水音乐（api.qishui.com）查询这首歌的歌词。该文件只在本机读取，不修改，也不上传。
- 波点音乐运行时，BrimDeck 读取波点音乐的日志文件（`%LOCALAPPDATA%\cn.wenyu.bodian\bodian_pc\bdlog` 中的 `log_<编号>.log`），只取其中的歌曲编号、歌名、歌手、专辑、封面地址、时长和播放状态，再把歌曲编号发送给酷我的歌词服务（mlyric.kuwo.cn）查询这首歌的歌词。这些文件只在本机读取，不修改，也不上传。开启波点音乐完整控制后，BrimDeck 还通过 Windows 的辅助功能接口读取波点音乐窗口中进度条的百分比，不读取窗口中的其他内容，也不上传。
- 同时开启 Cloudy 完整控制和歌词时，BrimDeck 可通过本机接口按需读取 Cloudy 已加载的歌词、逐字时间、翻译和罗马音。这些内容仅在本机使用。需要在线查找歌词时，如果 Cloudy 提供了网易云歌曲 ID，BrimDeck 会将该 ID 发送给网易云音乐（music.163.com），查询这一版本的歌词。
- 同时开启 Cloudy 完整控制并连接同时支持播放队列和 `get_cover` 的协议 5 Cloudy 时，打开或滚动播放队列会让 BrimDeck 通过本机接口为视口附近的歌曲请求小尺寸封面，发送来源、曲目编号、可选的播客单集编号和图片尺寸。Cloudy 从自己的封面缓存返回图片，未命中时由 Cloudy 向对应音乐源或图片服务下载；BrimDeck 不直接为队列封面访问这些服务，也不发送歌名、歌手、歌词正文或账户标识。不打开播放队列时不会发起这类请求，关闭完整控制后也不再发起。

## 本机保存的文件

文件默认保存在 `%LOCALAPPDATA%\BrimDeck`。在“设置 › 关于 › 数据存储”中可以把数据位置改到其他文件夹，也可以把日程、剪贴板记录、通知历史、更新下载、自定义主题和配置备份分别放到单独的文件夹；数据直接存放在所选或输入的文件夹中，文件夹不存在时自动新建。数据位置必须是空文件夹、新文件夹或已有的 BrimDeck 数据文件夹，因为其中的所有文件都会随数据迁移，卸载时也会一并删除；可以使用 BrimDeck 安装目录中的文件夹，但不能使用安装目录本身。迁移时 BrimDeck 先关闭，复制并逐个核对文件后切换到新位置，再删除原位置的文件（可以选择保留）；迁移失败时数据保持在原位置。无论数据放在哪里，以下两个文件始终留在 `%LOCALAPPDATA%\BrimDeck`：`data-location.json`（数据位置与各项单独设置的位置，以及迁移后未能删除的原位置文件，只含路径）和下表中的 `notice-banners.json`。卸载时选择删除用户数据，会同时删除迁移到其他位置的数据。

| 文件 | 内容 |
| --- | --- |
| `data-location.json` | 数据位置与各项单独设置的位置；迁移后原位置有文件未能删除时，记录这些文件的路径与原因。数据都在默认位置时不存在 |
| `data-move.json`、`data-move-result.json` | 迁移进行时的请求与结果，只含新旧位置与出错的文件名；BrimDeck 重新打开并读取结果后删除 |

除上面两行外，下表中的文件都保存在数据位置（单独设置了位置的项目保存在所选的文件夹中）：

| 文件 | 内容 |
| --- | --- |
| `settings.json` | 设置，不含任何登录令牌或 API 密钥 |
| `secrets.dat` | 手动填写的 API 密钥、AK/SK 与 CodeBuddy、WorkBuddy、千问、QwenCloud、火山方舟、BytePlus ModelArk 的登录凭据，使用 Windows 的加密功能按当前用户加密。文件损坏无法读取时，下次保存或删除密钥会先将其原样复制为 `secrets.broken-<时间>.dat` 保留（仍为加密内容），再从空白开始，其中的密钥需要重新填写 |
| `mimo-session*.dat` | Xiaomi MiMo 的小米账号登录信息，使用 Windows 的加密功能按当前用户加密 |
| `doubao-quota-session*.dat`、`dola-quota-session*.dat` | 豆包与 Dola 的浏览器登录会话，使用 Windows 的加密功能按当前用户加密 |
| `muse-session*.dat` | Muse 的浏览器登录会话，使用 Windows 的加密功能按当前用户加密 |
| `model-prices.json`、`manual-model-prices.json` | 同步的模型单价、手动添加的单价 |
| `official-prices.json` | 从 OpenRouter 同步的模型厂商官方渠道单价，只包含记录中用到的模型，以及 Kimi Code 计费所需的 Kimi K3、K3.1 Pro 与 K3.1 Pro Highspeed。没有这个文件时，读取旧版本保存的 `moonshot-prices.json` |
| `claude-quota.json` | 最近一次联网读取的 Claude 额度（各项百分比、重置时间与订阅名称），重启后接口被限流时用来继续显示 Fable 等额度；不含登录令牌；账户与组织仅以其 ID 的单向哈希记录（不保存 ID 本身），每个组织一条，只在同一账户登录时使用；超过 7 天不再使用，登录失效或退出登录时删除 |
| `kimi-quota.json` | 最近一次联网读取的 Kimi Code 额度（各项百分比、重置时间、加油包与会员等级），登录过期或接口暂时不可用时继续显示，重启后同样适用；不含登录令牌与其他账户资料；账户仅以其 ID 连同服务地址的单向哈希记录（不保存 ID 本身），只在同一站点的同一账户登录时使用；超过 7 天不再使用，退出登录或账户未订阅 Kimi Code 套餐时删除 |
| `usage-last-seen.json` | 各内置来源与用量统计来源最近一次读到的用量，用于启动后在新数据到达前先显示（标注“上次读取”）：各项额度的百分比、金额、重置时间与订阅名称，以及按日期和模型汇总的 Token 数与费用。不含登录令牌、API 密钥、账户信息、文件路径或会话内容；自定义来源不保存。超过 24 小时的读数不再显示；AI 用量页和收起时的用量显示都关闭后，最迟在下次启动时删除；删除这个文件没有影响 |
| `update-prompt.txt`、`updates\` | 已提示过的版本号、下载的安装包或免安装压缩包（免安装版更新时还有解压出的新版本文件） |
| `cursor-prices.json` | Grok Build 合并套餐每周已含用量的读数（金额与各类 Token 数），用于估算该套餐下的费用 |
| `apple-music-lyrics.json` | Apple Music 中每首歌匹配到的歌词编号，重启后再次播放时直接使用 |
| `agenda\` | “计划”页的日程、待办和便签（包括便签中的图片），标准日历格式（`.ics`），每条一个文件；从通知加入的条目另记来源应用、发送者（或标题）与图标，不含通知正文。不加密，以便重装 Windows 后仍能读取。用同步工具同步这个文件夹时，这些内容（包括来源信息）会随文件上传到你选择的日历服务器 |
| `shelf.dat`、`shelf\` | 剪贴板记录、文件中转的文件路径和两者的分类、最近使用的表情与符号，以及复制的图片和网页、Word 等附带的格式（每条一个文件），不加密。`shelf.dat` 损坏时，原文件另存为 `shelf\shelf.unreadable-日期-时间.dat`，它和其中记录的图片保留到手动删除这个文件。普通的剪贴板记录在退出 BrimDeck 时清除（异常退出的，在下次启动时清除），开启“退出后保留历史”时改为保留，超过所选保存时长后删除；“常用”和一直保留的分类中的内容保留到手动删除 |
| `themes\` | 自定义的面板主题文件 |
| `backups\` | 导入配置前自动保存的备份（最近 5 份），内容与导出的配置文件相同；其中的 API 密钥与邮箱授权码是 `secrets.dat` 的原样副本，仍按当前用户加密，只能在本机本账户导入 |
| `sensor-stops.json`、`sensor-pending.json` | 系统监控因电脑卡住而停止读取的项目（硬盘或显卡的型号、主板型号与 BIOS 版本），以及正在读取的项目，用于在下次启动时发现上次卡住的读取；在设置中重新开启后删除对应记录 |
| `crash.log` | 错误记录，超过 1 MB 时清空 |
| `notices\notices.dat`、`notices\icons\` | 开启通知且保存通知历史时：通知历史（默认 24 小时、最多 500 条），使用 Windows 的加密功能按当前用户加密；应用图标（来自 Windows，不含通知内容）。`notices` 文件夹的权限只开放给当前用户；旧版本存在安装目录中的记录会在首次启动时移到这里 |
| `notices.log` | 通知的错误记录，只含错误类型、错误码与调用位置，不含标题和正文；超过 256 KB 时轮换 |
| `notice-banners.json` | 打开“统一关闭其他应用的通知横幅”时：BrimDeck 关掉了横幅的应用 ID 和改动前 `ShowBanner` 的原值，用于原样恢复；以及你在 Windows 里重新打开了横幅、BrimDeck 不再改动的应用 ID。全部恢复且开关关闭后删除 |
| `wechat-gate.json` | 打开微信的“读取消息内容”时：微信程序文件中那 1 个字节的位置（每个微信版本查找一次后记下），以及 BrimDeck 改动过的微信进程的编号和启动时间，用于改回原样；不含聊天内容。读到的消息与其他通知一样进入通知历史 |
| `monitor.log` | 系统监控读取失败的记录（错误信息，以及读取没有回应的硬盘、显卡或主板的名称），同一项失败十分钟内只记一次，不含读数；超过 1 MB 时清空 |
| `weather.log` | 后台读取天气没有取到新数据、恢复读取、当前位置移动（只记距离）与网络恢复的记录，只含时间、次数与原因，不含地名、坐标和密钥；同类记录十分钟内只记一次；超过 256 KB 时清空 |

## 导出的配置文件

在“设置 › 显示器与配置 › 备份”中导出的 `.brimbackup` 文件是普通的 ZIP 压缩包，不加密，保存在你选择的位置，BrimDeck 不会上传。它包含全部设置（所有配置、自动切换规则、每台显示器使用的配置），以及导出时选择的自定义主题、设置中正在使用的导入提示音、手动添加的模型单价和手动填写的 API 密钥。选择导出 API 密钥时，密钥以明文写入文件，请自行妥善保管，需要时可以用压缩软件加密。

以下内容不会导出：CodeBuddy、WorkBuddy 与小米账号的登录、邮箱的授权码与微软账号登录、剪贴板同步的连接与配对、剪贴板记录、文件中转、通知记录与 Agent 会话记录、缓存的额度与价格、日志。日程、待办和便签保存在 `agenda` 文件夹中，在“设置 › 日程与待办”中单独导出。自定义来源的脚本按原样导出，写在脚本里的内容也会一起导出。

导入时，这台电脑上各 Agent 工具是否开启（Hooks 写在各工具自己的设置文件中），以及微信、钉钉是否读取消息内容，保持这台电脑原来的状态，需要时在这台电脑上重新开启。

## 联网与安全

- 仅连接以下地址：各工具的官方接口、你在设置中填写的站点、OpenRouter 模型目录及记录中用到的模型的渠道列表（同步模型单价，只发送模型名称）、歌词服务（LRCLIB、网易云音乐、QQ 音乐、酷狗音乐、汽水音乐、酷我）、播放器提供的封面地址，以及 GitHub Releases（检查更新；启用增强传感器时下载传感器服务与 PawnIO 官方模块）。
- 下载更新时，BrimDeck 默认先从 GitHub 下载，速度足够时只连接 GitHub。速度持续较慢或下载失败时，会连接 gh-proxy 的节点（v4、cdn、v6、axisnow.gh-proxy.org）测试速度，并改用更快的线路。你也可以在“下载线路”中固定使用一条线路；展开线路列表时，会逐个连接这些节点测试速度。这些节点会看到你的 IP 地址和所下载的文件名。版本信息 `update.json` 始终直接从 GitHub 读取，下载的文件必须与其中记录的大小和 SHA-256 一致才会安装。
- Claude 桌面版的数据目录包括 `%APPDATA%\Claude`、商店版 `%LOCALAPPDATA%\Packages\Claude_*\LocalCache\Roaming\Claude` 和 `%LOCALAPPDATA%\Packages\AnthropicPBC.Claude_*\LocalCache\Roaming\Claude`，以及 `%LOCALAPPDATA%\Claude-Data\<安装名>`。
- 读取的登录令牌仅在内存中使用，不写入磁盘；Claude 桌面版与 Grok Bot 桌面版的登录缓存使用当前用户的 Windows 加密功能在内存中解密。
- 自定义脚本在沙盒中运行，无法访问文件、进程或 .NET 对象，限制详见[支持的工具](ai-tools.md#自定义脚本)。
- 系统监控的读数（包括温度和硬盘空间）只在本机读取和显示，不保存、不上传。硬盘空间来自各盘符的文件系统，盘符所在的物理硬盘通过 Windows 的卷信息查询。温度默认通过 Windows 自带的接口读取：CPU 用性能计数器中的 ACPI 热区，GPU 用显卡驱动报告的数据（显卡内核接口没有时，改用 NVIDIA、AMD、Intel 驱动自带的接口），硬盘以不可读写的方式打开后查询其温度；不需要管理员权限，不安装驱动。如果正在运行 HWiNFO（已开启共享内存）或 LibreHardwareMonitor（已开启远程网页服务，只连接本机 localhost:8085），也会从中读取 CPU 温度和功耗。启用[增强传感器](enhanced-sensors.md)后，CPU 温度和功耗由 BrimDeck 的传感器服务通过 PawnIO 驱动从处理器读取。
- 网络流量统计读取 Windows 自己记录的各网络流量（与 Windows 设置中的“数据使用量”相同），只在本机读取和显示，不保存、不上传。
- 整机功耗和本机电池同样只在本机读取和显示，不保存、不上传，且只在系统监控页或收起行选了该读数时读取：CPU 功率来自 Windows 能量计（Energy Meter）的性能计数器，NVIDIA 显卡功率来自显卡驱动自带的 nvidia-smi.exe（只在显卡有负载、且页面或收起行要显示功耗时由 BrimDeck 启动，随 BrimDeck 退出而结束；显卡空闲时不读取，以免唤醒休眠的独立显卡），电池电量、充放电功率和容量来自 Windows 的电池接口，电源模式和节电模式来自 Windows 的电源接口；不需要管理员权限，不安装驱动。
- 帧率默认不读取。开启“显示帧率”时，需要把当前用户加入 Windows 的“Performance Log Users”组，Windows 会请求一次管理员确认；之后只读取前台程序绘制画面的事件，用来计算帧率并显示程序名称，不保存、不上传。
- 设备电量只在设备电量页、收起行的“设备电量”或“设置 › 显示与设备”显示时读取，不保存、不上传，也不联网。蓝牙设备的电量来自 Windows 自己读取的数值（与“Windows 设置 › 蓝牙和其他设备”一致），必要时读取设备的蓝牙电池服务；使用 2.4G 接收器或数据线的设备通过其 HID 接口发送只读查询；Xbox 手柄通过 Windows 游戏控制器接口；AirPods 与 Beats 只在已连接时从近距离的蓝牙广播中读取；手机的电量优先来自 Phone Link 在本机保存的“开始”面板卡片（只读该文件，不通过它联网），未连接时回退到蓝牙。支持的品牌见[设备电量支持](devices.md)。不会配对、断开或改动任何设备与 Windows 设置，不需要管理员权限，不安装驱动。在设置中调整过顺序、名称、颜色或显示位置的设备记在 `settings.json` 里（设备标识、名称、类型、自定义名称、颜色与显示位置）。
- 剪贴板记录只在“记录剪贴板”开启时读取系统剪贴板中的文字和图片，连同复制它的应用的进程名一起保存在本机，不上传。“不记录的应用”中的应用，以及密码管理器等应用声明不希望被剪贴板历史保存的内容，不会记录。文件中转只记录文件的路径，并读取文件的图标、大小和修改时间用于显示，不读取文件内容，也不复制文件。详见[剪贴板与文件中转](clipboard.md)。
- 律动条所用的声音仅在内存中分析，不会保存。
- 天气：开启天气页、收起时显示天气或天气提醒后，BrimDeck 把所显示地点的坐标发给天气服务（中国大陆用小米天气与中国天气网，其他地区用 Open-Meteo，美国的预警用美国国家气象局；选用和风天气时发给和风天气，并带上你自己的 API Key）。使用点阵天空的自动背景或手动选择经典双丘以外的背景时，无论地点和天气来源，BrimDeck 还会向 Open-Meteo 查询周边海拔。查询以取整到 0.05° 网格的坐标为中心，结果缓存在本机。定位当前位置时坐标还会发给 BigDataCloud，没有系统定位时网络地址由中国天气网或 ipwho.is 查询；添加城市时，输入的地名发给小米天气、中国天气网或 Open-Meteo 的地点搜索。这些服务都不需要账号。在设置中关闭天气页、收起时不显示天气并关闭两种天气提醒后，不再发出这些请求。详见[天气](weather.md#数据来源)。
- 通知（默认打开）只读取当前用户的 Windows 通知、经本地通道由 `brim` 命令（以及旧名称 `BrimDeck.Notify.exe`、`brim-notify`）发来的通知，以及已开启的 WSL 发行版里的桌面通知，不联网；只有打开“统一关闭其他应用的通知横幅”时才会改动 Windows 设置（当前用户各应用的 `ShowBanner`），并在关闭、退出或卸载时按记录恢复；本地通道只接受当前用户在本机的连接。WSL 通知默认关闭，按发行版开启后才在其中安装代理。时间类通知（闹钟、邮件、日程提醒）只按应用 ID 和通知文字在本机分类，不读取邮箱、日历或时钟应用的数据；设置中的时间类来源列表只检查这些应用是否安装。详见[通知](notices.md#隐私)。
- 邮箱（默认没有连接）：在 设置 › 通知 › 邮箱 中连接邮箱后，BrimDeck 直接连接该邮箱自己的 IMAP 服务器（993 端口，加密连接），以只读方式读取收件箱中新邮件的发件人、主题、时间和完整正文，用来显示通知；通知历史中保存的是纯文字。HTML 邮件以富文本显示，查看时从收件箱读取 HTML 正文，只在内存中缓存富文本。图片默认不加载。开启“加载邮件图片”后，BrimDeck 会读取内嵌图片，并直接向图片所在服务器请求远程图片。发件人可能由此得知你打开了邮件。BrimDeck 不下载附件，不改变已读状态，不发送或删除邮件。授权码或应用专用密码用 DPAPI 加密保存在本机的 `secrets.dat`，只发往邮箱自己的服务器；移除邮箱时一并删除。详见[邮箱](mail.md)。

## 网易云音乐完整控制

- 完整控制需要网易云开启本机调试端口。通过 BrimDeck 启用时，使用的端口为 127.0.0.1:21631。
- 端口开启期间，本机其他程序和浏览器网页可能借此操控网易云，读取其页面内容与登录状态。
- BrimDeck 连接前会确认端口仅监听本机地址且属于网易云进程，但无法消除端口本身带来的风险。
- 通过这个端口，BrimDeck 读取正在播放的歌曲、进度、播放模式和当前歌曲是否已喜欢，只在您点击按钮时让网易云执行对应的操作。点击红心时，由网易云自己把歌曲加入或移出您账户中的"我喜欢的音乐"。为显示红心，BrimDeck 只取得网易云是否已登录、当前歌曲是否已喜欢这两项结果，不读取或保存您的账户信息和其他歌曲。
- 临时启用时，端口会一直开到网易云以普通方式重新启动为止：退出 BrimDeck、完整控制连接失败（BrimDeck 改为只读取播放信息）都不会关闭它。
- 打开"始终启用完整控制"开关后，BrimDeck 会修改网易云安装目录中 `libcef.dll` 的 2 处字节，修改后网易云每次启动都会打开这个调试端口。端口会一直存在，直到在"设置 › 播放器 › 网易云音乐"中关闭"始终启用完整控制"后网易云再次启动，或网易云更新换掉这个文件；退出 BrimDeck 不会关闭它。
- 请仅在可信的环境中启用。

## 酷狗音乐完整控制

- 完整控制会修改酷狗安装目录中 `libcef.dll` 的 9 处字节，修改后酷狗每次启动都会打开本机调试端口 127.0.0.1:12233。
- 端口开启期间，本机其他程序可能借此操控酷狗，读取其页面内容与登录状态。
- BrimDeck 连接前会确认端口仅监听本机地址且属于酷狗进程，但无法消除端口本身带来的风险。
- 通过这个端口，BrimDeck 只读取正在播放的歌曲、播放状态、进度、时长、封面地址和歌曲的哈希值，只在您点击播放、暂停、上一首或下一首时让酷狗执行对应的操作，不读取或保存您的账户信息。
- 歌曲的哈希值和时长会发送给酷狗的歌词服务，用于查询这首歌的歌词。
- 端口会一直存在，直到在"设置 › 播放器 › 酷狗音乐"中关闭"始终启用完整控制"后酷狗再次启动，或酷狗更新换掉这个文件；退出 BrimDeck 不会关闭它。请仅在可信的环境中启用。
