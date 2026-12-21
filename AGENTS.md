# Win Caption Flow 开发约定

适用于整个仓库。面向 Windows 11 的会议字幕工具，帮助用户把系统实时字幕整理成可复制的段落，或按需输入到当前编辑框。文档、界面和面向用户的错误提示默认使用简体中文。

## 开始工作

- 先读 [README](README.md)、[需求与验收](docs/requirements.md) 和 [技术方案](docs/architecture.md)。先检查 `git status -sb`，保留用户的修改和现有提交。
- 区分已验收功能、设计目标和待验证假设。行为变化时同步更新需求、测试和使用说明。不能把设计稿或构建成功写成实机验证通过。
- 本地可编辑文件、检查 Git、操作 GitHub 和运行已构建的程序。依赖还原、编译、自动化测试和发布统一通过 GitHub Actions 完成。不要在本机安装开发工具链、还原依赖或运行构建。

## 产品约束

- 窗口、导航、字幕列表、多选、按钮和独立设置页使用 Windows App SDK 的 WinUI 3 原生控件。保留键盘操作、焦点提示、无障碍名称和系统主题支持。
- 唯一字幕来源是 Windows 11 实时字幕。不要录制会议音频、引入另一套语音识别服务或在读取失败时静默切换来源。系统版本差异集中在字幕读取层处理。
- 将字幕快照对齐、尾部修订、分段和复制格式化与 UI 分离。时间戳是显示元数据，单段复制、多段复制和实时输入都只输出正文。多选按原始顺序输出。
- 实时输入默认关闭，由可配置的全局快捷键切换。仅输入开启后新增且稳定的文字。关闭时取消待发内容。焦点改变或目标安全性不明时停止输入。禁止自动发送、模拟回车提交或主动调用 ChatGPT。
- 字幕只在当前会话内保留。设置文件、日志、测试夹具、提交和 CI 产物不得包含实际会议内容或凭据。用虚构字幕覆盖回归场景。
- 交付物为单个可直接运行的 `.exe`。设置写入原始可执行文件同目录的 `settings.json`。目录不可写时明确提示，不要静默改存其他位置。

## 验证与交付

- 按 [验证清单](docs/verification.md) 选择覆盖本次变更的场景。新增分段、复制、设置或输入逻辑时补充可在 Actions 执行的确定性测试。
- 应用变更应检查对应提交的 Actions 结果。实机测试使用该提交的 Windows 产物。记录测试环境、结果和未验证项，避免附带真实字幕。
- 纯文档变更检查相对链接、需求一致性、`git diff --cached --check` 和暂存内容。无需为文档搭建本地构建环境。

## Git 与 GitHub

- 仓库为 [Sh4peshifting/win-caption-flow](https://github.com/Sh4peshifting/win-caption-flow)。操作远端使用本机 `gh` 的 `Sh4peshifting` 身份。不要输出令牌、把凭据写入远端 URL 或永久切换其他项目的账号。
- 代理创建的每个提交，Author 和 Committer 都必须为 `Codex <codex@openai.com>`。只设置仓库级 `git config --local user.name Codex` 和 `git config --local user.email codex@openai.com`。提交前检查 `git var GIT_AUTHOR_IDENT`、`git var GIT_COMMITTER_IDENT`，提交后用 `git log -1 --format=fuller` 复核。
- 每个提交只解决一个可独立审查的问题，相关测试随实现一起提交。按文件或区块暂存，检查 `git diff --cached`，采用 Conventional Commits，例如 `fix(captions): avoid duplicating revised text`。不要把多个功能、无关格式调整和生成文件混在一起。
- 推送前检查上游和提交范围。保持已有历史，不强推、不擅自改写他人提交。完成后核对工作区、远端分支和提交哈希。
