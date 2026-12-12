# 奶油小熊桌面端

Windows x64 · 0.2.0

## 第一次打开

解压整个压缩包，双击同目录的 `CreamBear.exe`。保留旁边的 `web`、`runtimes` 和 DLL。运行需要 .NET 10 Desktop Runtime x64、Microsoft Edge WebView2 和支持图形加速的 Windows。此版本在开发机上本地构建，未签名。

- 点小熊或「摸摸头」让它点头。「打个盹」会闭眼，再点一次叫醒。
- 「桌宠模式」会切换成透明置顶窗口。拖动小熊可移动，双击小熊、点击右上角还原按钮、按 Esc 或双击系统托盘图标可返回。
- 「聊天」在本地模式支持「你好」「晚安」「摸摸头」「Codex 进度」等固定口令。其他消息保留为输入草稿，连接网关后手动发送。Enter 发送，Shift + Enter 换行。朗读按钮使用本机中文语音包。
- 「日记」可以选择心情、写作、编辑和删除。保存后才会写入本机。
- 点右上角 × 退出，退出后不再检查任务。

## Codex 监工

本机有 E 盘 MineAI 项目时默认选择它，其他项目请点「监工 → 切换目录」，选择 Codex 会话启动时的工作目录。支持关闭监工、开启 Windows 通知及关注某个会话。没有关注时提醒当前目录中检测到的结束和中断。首次读取不会为旧记录发通知。Windows 勿扰设置可能阻止弹窗。

程序每 12 秒读取一次当前 Windows 用户的 Codex 会话日志，优先使用 CODEX_HOME，其次使用用户目录里的 .codex。仅检查最近修改的 80 份 rollout 文件，最多显示匹配目录的 30 个会话。首次读取每个匹配文件的末尾最多 16 MiB，之后增量读取。标题来自 session_index.jsonl，缺少标题时显示会话编号。日志格式变化、记录不完整或任务持续很久都可能导致状态未知。10 分钟没有更新会显示「暂无新记录」。本轮结束不代表编译或测试通过。

监工只读取本机数据，不会控制 Codex 或替你批准命令。「Codex 进度」即使联网也在本地回答。联网后可以手动把任务标题和时间放入聊天草稿，核对后再发送。日记、Codex 原始记录不会自动上传。此版本没有安装 OpenClaw Node，也没有配置微信主动推送。

## 连接 Hermes Agent

在「设置 → 云端聊天」选择 Hermes Agent。桌面端通过 Hermes 内置 API Server 聊天，使用独立的 X-Hermes-Session-Id 维持会话。它不会自动接管微信会话。仅安装 Hermes 或接好微信不代表已启用 API Server。

1. 在服务器上确认实际使用的 Hermes 配置和服务管理方式。可用 `hermes gateway status` 查看状态。腾讯云托管服务可能采用自己的启动方式，请勿在已有网关之外再启动一份。
2. 参考 [Hermes API Server 文档](https://hermesagent.com/docs/user-guide/features/api-server)。在实际使用的 Hermes 环境中设定 `API_SERVER_ENABLED=true`、`API_SERVER_HOST=127.0.0.1`、`API_SERVER_PORT=8642` 及非空的随机 `API_SERVER_KEY`。保留已有配置，先备份，不要覆盖微信凭据。若已有密钥，优先复用。重启正确的网关可能短暂影响微信。请勿开放公网 API 端口。
3. SSH 模式使用 Windows OpenSSH 客户端。先在本机 PowerShell 使用同一账号、端口和密钥确认能登录，首次连接前用腾讯云可信控制台核对主机指纹。浏览器免密登录不会自动让 Windows SSH 获得权限。把公钥配置到服务器，私钥只留在本机。加密私钥可先加载到 Windows ssh-agent。也可以使用已有的私有 HTTPS 入口或本机隧道。
4. 在设置中选择 SSH 安全转发，填服务器 IP 或主机名、SSH 用户及端口、远端 API 端口。可选择本机私钥，留空使用默认密钥或代理。点「检查服务」时不发送 API 密钥。提示可达后，在桌面端本地填写 API_SERVER_KEY 并点「验证并保存」。验证调用模型列表，首次聊天才会验证实际模型响应。

每次请求使用独立的 OpenSSH 标准流转发到远端回环地址，不打开本地监听端口。不读取自定义 SSH 配置，不会自动接受未知主机指纹。连接中断后下次请求重新连接，避免自动重发聊天命令。若使用私有地址直连，可在「连接方式」切换到「私有网关地址」。

### 与 MCP 的区别

腾讯云「自定义 MCP Server」用于让云端 Hermes 调用外部工具。桌面聊天由桌面端主动请求 Hermes API。当前监工为本机只读功能，没有向云端发布 MCP 服务。如果需要微信查询进度，可独立部署经过身份验证的只读 MCP 服务，通过私网提供任务状态和时间。不要将服务器回环地址当作电脑地址。详情见 [Hermes MCP 文档](https://hermesagent.com/docs/user-guide/features/mcp)。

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
dotnet publish CreamBear.csproj -c Release --no-self-contained -o dist/win-x64
dotnet run --project tests/Checks.csproj
```

测试使用临时目录和模拟的网关响应。附加 `-- --local` 可只读检查本机 MineAI 会话。运行 `CreamBear.exe --preview` 会在程序目录的上一级生成 preview 文件夹，使用隔离数据捕获五个页面并执行界面自检，随后退出。

## 素材与运行库

奶油小熊原画、头像、模型与动作取自本机提供的 Cream_Bear_Live2D_Finished 工程。web/vendor/live2dcubismcore.js 来自已有直播工程，版权归 Live2D Inc. 所有，保留原许可头。WebView2 运行组件附微软许可与声明。此为本地个人版本，公开分发前请核实人物、模型及对应运行库的授权。
