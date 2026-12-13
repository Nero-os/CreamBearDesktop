# 奶油小熊桌面端

Windows x64 · 0.4.0

## 第一次打开

解压整个压缩包，双击同目录的 `CreamBear.exe`。保留旁边的 `web`、`runtimes` 和 DLL。运行需要 .NET 10 Desktop Runtime x64、Microsoft Edge WebView2 和支持图形加速的 Windows。此版本在开发机上本地构建，未签名。

- 点小熊或「摸摸头」让它点头。「打个盹」会闭眼，再点一次叫醒。
- 「桌宠模式」会切换成透明置顶窗口。拖动小熊可移动，双击小熊、点击右上角还原按钮、按 Esc 或双击系统托盘图标可返回。
- 「聊天」在本地模式支持「你好」「晚安」「摸摸头」「Codex 进度」等固定口令。其他消息保留为输入草稿，连接网关后手动发送。Enter 发送，Shift + Enter 换行。朗读按钮使用本机中文语音包。
- 「日记」可以选择心情、写作、编辑和删除。保存后才会写入本机。
- 点右上角 × 退出，退出后不再检查任务。

## 记忆与人格

- 「记忆 → 设定人格」提供可编辑的性格模板。你可以分条写下身份、语气和兴趣。只有共享后，云端小熊才会使用这些资料。它们不覆盖 Hermes 原有的人格文件。
- 「新记忆」支持关于你、小熊人格、共同经历、项目记忆、重要约定。聊天气泡旁的心形按钮和日记的「记住」可摘录内容，超过 400 个字符时只填入开头，请在保存前核对。可按来源、内容或分类查找。支持编辑、锁定、解锁和删除。
- 默认存到「仅本机」，随用户资料用 DPAPI 加密。选择「共享副本」会建立一条独立的共享记录。修改或删除其中一条，不影响另一条。在「共享」页新建时默认勾选共享，保存前可取消。手动设置的其他网关不会收到这些记忆。
- 「共享」和「待确认」使用专用 SSH 配对，点标签或刷新按钮读取最新内容。共享记忆保存在服务器 ~/.hermes/creambear/memory.sqlite3，受 Linux 文件权限保护，数据库本身没有加密。共享范围是整个配对的 Hermes 实例，其他可调用此工具的会话也能访问。请勿存放密钥和敏感信息。
- 桌面聊天会将确认共享的资料作为背景发给模型，优先选取小熊人格、锁定项和最近更新的记录，单次约 3600 字符。微信端按需调用 MCP 工具。可以对小熊说「请用 recall_creambear 查一下我和你的约定」或「请用 suggest_creambear 把我喜欢简短回答这件事提交到记忆空间」。提议须经桌面确认后才进入共享记忆。模型是否主动调用工具取决于会话与模型。
- 本机最多 500 条，共享最多 200 条，待确认最多 30 条。锁定用于防止在记忆界面误改或误删。删除仅移除对应记忆，不会清理过往对话、备份、模型服务商记录或 Hermes 自己的记忆。新版本不导入旧聊天和云端原有记忆。

已有 v0.3 配对的用户只需升级一次桥接程序。开发目录执行 `python cloud/upgrade.py` 生成 `dist/Upgrade-Memory.txt`，在 ubuntu 的 OrcaTerm 中完整粘贴运行。脚本核对旧版本、备份程序、升级并重启用户级 Hermes 网关，成功显示 `CREAMBEAR_MEMORY_READY`。升级期间微信会短暂离线。出现 STOP 时请先检查提示，出现 ROLLED_BACK 时已恢复旧程序。用 v0.4 的 cloud/pack.py 新配对时已包含最新桥接程序。

## Codex 监工

本机有 E 盘 MineAI 项目时默认选择它，其他项目请点「监工 → 切换目录」，选择 Codex 会话启动时的工作目录。支持关闭监工、开启 Windows 通知及关注某个会话。没有关注时提醒当前目录中检测到的结束和中断。首次读取不会为旧记录发通知。Windows 勿扰设置可能阻止弹窗。

程序每 12 秒读取一次当前 Windows 用户的 Codex 会话日志，优先使用 CODEX_HOME，其次使用用户目录里的 .codex。仅检查最近修改的 80 份 rollout 文件，最多显示匹配目录的 30 个会话。首次读取每个匹配文件的末尾最多 16 MiB，之后增量读取。标题来自 session_index.jsonl，缺少标题时显示会话编号。日志格式变化、记录不完整或任务持续很久都可能导致状态未知。10 分钟没有更新会显示「暂无新记录」。本轮结束不代表编译或测试通过。

监工只读取本机数据，不会控制 Codex 或替你批准命令。「Codex 进度」即使联网也在本地回答。联网后可以手动把任务标题和时间放入聊天草稿，核对后再发送。日记、Codex 原始记录不会自动上传。此版本没有安装 OpenClaw Node，也没有配置微信主动推送。

## 腾讯云专用配对

已经配对的电脑进入「设置 → 奶油小熊 · 腾讯云 Hermes」，点「连接并验证」。无需手动输入密钥。每次打开程序后会恢复上次保存的连接。服务器公钥和专用 SSH 私钥保存在当前用户的 `%LOCALAPPDATA%\CreamBearDesktop\pair`，不会打包或提交。安装包本身不含使用你云端的权限。

打开「允许微信小熊查询 Codex 进度」后，程序将最新状态和事件时间发给自己的 Hermes。只同步关注的会话，未关注时选择当前目录中最近的会话。状态改变后下次检查会发送一次，持续运行时约每分钟刷新。不会自动发送路径、会话 ID、标题、代码、聊天或日记。关闭开关停止后续同步。电脑休眠、断网、退出后，服务器保留最后一条记录，超过 180 秒标为过期。

在已绑定的微信对话中可问「请调用 creambear 的 get_codex_status，告诉我 Codex 最新进度和最后同步时间，过期请注明」。工具只读取快照，不能执行命令。聊天仍使用 Hermes 自己的模型及工具权限，模型调用可能计费。配对不会让微信、桌面端和 Codex 共享对话历史。

专用 SSH 公钥受服务器 restrict 和强制命令限制，仅处理检查、状态快照、记忆管理和聊天请求。Hermes API 只通过服务器回环地址访问，密钥保留在服务器。MCP 使用 Hermes 本地 stdio 模式，不依赖腾讯云公网连接器。不要把配对程序部署为公开的 HTTP 服务。

### 停用与恢复

「移除本机连接」停止该客户端的后续自动同步，服务器授权依旧保留。若要撤销设备，请在 ubuntu 的 ~/.ssh/authorized_keys 仅移除带有 creambear-desktop 和对应公钥的行，并从 ~/.hermes/config.yaml 的 mcp_servers 下仅移除 creambear。若没有其他客户端依赖本次开启的 API，可参照 ~/.hermes/creambear/backup-* 恢复原来的 API_SERVER_* 设置。核对后重启用户级 hermes-gateway，微信可能短暂离线。不要用备份覆盖其后新加入的微信或其他连接配置。

## 连接 Hermes Agent

在「设置 → 云端聊天」选择 Hermes Agent。桌面端通过 Hermes 内置 API Server 聊天，使用独立的 X-Hermes-Session-Id 维持会话。它不会自动接管微信会话。仅安装 Hermes 或接好微信不代表已启用 API Server。

1. 在服务器上确认实际使用的 Hermes 配置和服务管理方式。可用 `hermes gateway status` 查看状态。腾讯云托管服务可能采用自己的启动方式，请勿在已有网关之外再启动一份。
2. 参考 [Hermes API Server 文档](https://hermesagent.com/docs/user-guide/features/api-server)。在实际使用的 Hermes 环境中设定 `API_SERVER_ENABLED=true`、`API_SERVER_HOST=127.0.0.1`、`API_SERVER_PORT=8642` 及非空的随机 `API_SERVER_KEY`。保留已有配置，先备份，不要覆盖微信凭据。若已有密钥，优先复用。重启正确的网关可能短暂影响微信。请勿开放公网 API 端口。
3. SSH 模式使用 Windows OpenSSH 客户端。先在本机 PowerShell 使用同一账号、端口和密钥确认能登录，首次连接前用腾讯云可信控制台核对主机指纹。浏览器免密登录不会自动让 Windows SSH 获得权限。把公钥配置到服务器，私钥只留在本机。加密私钥可先加载到 Windows ssh-agent。也可以使用已有的私有 HTTPS 入口或本机隧道。
4. 在设置中选择 SSH 安全转发，填服务器 IP 或主机名、SSH 用户及端口、远端 API 端口。可选择本机私钥，留空使用默认密钥或代理。点「检查服务」时不发送 API 密钥。提示可达后，在桌面端本地填写 API_SERVER_KEY 并点「验证并保存」。验证调用模型列表，首次聊天才会验证实际模型响应。

每次请求使用独立的 OpenSSH 标准流转发到远端回环地址，不打开本地监听端口。不读取自定义 SSH 配置，不会自动接受未知主机指纹。连接中断后下次请求重新连接，避免自动重发聊天命令。若使用私有地址直连，可在「连接方式」切换到「私有网关地址」。

### 与 MCP 的区别

腾讯云「自定义 MCP Server」用于让云端 Hermes 调用外部工具。专用配对通过 Hermes 的 stdio 工具实现这一能力，无需在腾讯云弹窗中再添加服务。手动配置的其他网关连接只用于聊天。详情见 [Hermes MCP 文档](https://hermesagent.com/docs/user-guide/features/mcp)。

## 连接自己的 OpenClaw

1. 在自己的私有网络或本机隧道里使用网关。网关的 Chat Completions 默认关闭，合并下方字段到已有配置时保留原来的微信和其他设置。不要直接将网关开放到公网。
2. 在「设置」选择 OpenClaw，可用 SSH 安全转发或选择「私有网关地址」填写 HTTPS 网关根地址或本机隧道地址 `http://127.0.0.1:18789`。智能体 ID 默认填 `default`，如奶油小熊是单独的智能体，填它自己的 ID。在密码框输入网关令牌。不要把令牌放进地址、聊天或 Git。
3. 点「验证并保存」检查 `GET /v1/models`。成功后回到聊天发送一条消息，验证 `POST /v1/chat/completions`。模型列表可用不一定意味着聊天端点已开启。共享令牌具有网关所有者权限，请仅连接你信任的私有网关。
4. 桌面端使用独立会话，不同步微信历史。新对话按钮会清除本机聊天记录并换用新的会话标识，云端历史仍由网关管理。停止等待不保证取消远程执行。

```json
{
  "gateway": {
    "http": {
      "endpoints": {
        "chatCompletions": { "enabled": true }
      }
    }
  }
}
```

参考 [OpenClaw 官方 HTTP 接口说明](https://docs.openclaw.ai/gateway/openai-http-api)。

## 数据与构建

令牌、网关设置、最近 160 条聊天消息和日记使用 Windows DPAPI 当前用户加密，写入 `%LOCALAPPDATA%\CreamBearDesktop\user.dat`。同一账户下运行的程序可能解密该文件。WebView2 数据目录位于同一文件夹。断开并移除令牌不会删除日记。加密文件不适合直接跨账户迁移。

在安装 .NET 10 SDK 的 Windows x64 环境中构建和测试。

```powershell
dotnet publish CreamBear.csproj -c Release --no-self-contained -o dist/CreamBear-0.4.0
dotnet run --project tests/Checks.csproj
python tests/test_cloud.py
node tests/animation.cjs
```

测试使用临时目录和模拟的网关响应。附加 `-- --local` 可只读检查本机 MineAI 会话，附加 `-- --paired-memory` 可通过已配对通道只读检查记忆列表。运行 `CreamBear.exe --preview` 会在程序目录的上一级生成 preview 文件夹，使用隔离数据捕获六个页面及人格卡片并执行界面自检，随后退出。

动画测试需要 Node.js，使用实际模型和模拟时钟检查衣领变形、连续点头、入睡与唤醒，以及不同刷新率下的绘制频率。客户端以每秒 60 帧为目标，实际帧率取决于 WebView2 和设备负载。

## 素材与运行库

奶油小熊原画、头像、模型与动作取自本机提供的 Cream_Bear_Live2D_Finished 工程。web/vendor/live2dcubismcore.js 来自已有直播工程，版权归 Live2D Inc. 所有，保留原许可头。WebView2 运行组件附微软许可与声明。此为本地个人版本，公开分发前请核实人物、模型及对应运行库的授权。
