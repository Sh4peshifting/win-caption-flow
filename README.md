# Win Caption Flow

Win Caption Flow 是一款 Windows 11 会议字幕工具。当前版本用 WinUI 3 显示系统实时字幕的最新正文，可以选中文字或点击“复制字幕”复制当前内容。

## 下载与使用

1. 登录 GitHub，打开 [Windows x64 构建](https://github.com/Sh4peshifting/win-caption-flow/actions/workflows/windows.yml)，选择 `master` 上最近一次成功运行，在 Artifacts 下载 `WinCaptionFlow.exe`。
2. 将 EXE 放在可写目录中，双击运行。首次启动可能需要等待依赖解包。程序在 EXE 同目录创建 `settings.json`，无需在本机安装开发环境。
3. 按 `Win + Ctrl + L` 打开系统实时字幕。首次使用按系统提示完成语言设置，播放与所选语言匹配的语音。应用会自动连接，若迟迟没有正文，可点击“重新连接”。
4. 等待字幕更新，点击“复制字幕”后粘贴到目标应用，检查内容并自行发送。

**下载提示**　当前工作流直接上传 EXE。若使用 `gh run download` 遇到 `zip: not a valid zip file`（已在 gh 2.102.0 复现），请通过上面的 GitHub 网页下载。可用 `Get-FileHash .\WinCaptionFlow.exe` 与同一次运行的启动检查步骤中打印的 SHA-256 比对。

**当前限制**　界面只显示最近一次读取到的非空正文，断开后保留最后一帧。系统滚出或修订的内容可能随更新消失。底部时间是最近一次更新的时间，不会复制到剪贴板。

## 后续计划

计划将字幕整理成带时间戳的段落，支持逐段复制、多选复制，并在独立设置页配置向焦点输入框实时输入的快捷键。这些功能尚未实现。

例如，列表中显示以下三段虚构的会议发言。

| 时间 | 正文 | 选择 |
| --- | --- | --- |
| 09:41:02 | 这次更新会影响哪些用户？ | ✓ |
| 09:41:05 | 我先共享一下屏幕。 | |
| 09:41:09 | 需要提前备份吗？ | ✓ |

点击“复制所选”得到以下纯文本。

```text
这次更新会影响哪些用户？
需要提前备份吗？
```

## 运行环境与隐私

- 使用 WinUI 3 原生控件。系统实时字幕要求 Windows 11 22H2 或更高版本，具体应用兼容范围待实机验证。首次使用可能需要下载语言文件，详见 [Microsoft 实时字幕指南](https://support.microsoft.com/en-us/accessibility/windows/use-live-captions-to-better-understand-audio)。
- 当前提供 x64 构建。已在 Windows 11 26H2 的中文实时字幕环境中验证正文读取。详见[验证记录](docs/verification.md)。
- 应用不自行录音，不保存会议历史，也不直接连接 ChatGPT。复制的文字可能进入系统剪贴板历史。实时输入的文字由目标应用接收，请在分享前确认会议内容可以外发。

## 项目文档

- [需求与验收标准](docs/requirements.md) 定义交互、异常处理和默认行为。
- [技术方案](docs/architecture.md) 说明字幕读取、增量处理、焦点输入和分发方案。
- [验证清单](docs/verification.md) 区分云端自动化测试和本机实测。
- [开发约定](AGENTS.md) 说明工作流程、提交身份和变更范围。

本项目采用 [MIT 许可证](LICENSE)。
