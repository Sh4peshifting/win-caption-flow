# 技术方案与待验证项

当前版本使用 C#、.NET 10、Windows App SDK 1.8.12 和 WinUI 3，目标为 Windows 11 x64。项目依赖见 [WinCaptionFlow.csproj](../src/WinCaptionFlow/WinCaptionFlow.csproj)，构建步骤见 [Windows 工作流](../.github/workflows/windows.yml)。应用支持会话内字幕整理、复制、设置页绑定快捷键，以及向焦点输入框追加新字幕。

## 先验证三项关键能力

1. **可读性**　在本机启动原生实时字幕，用 Actions 生成的最小程序确认哪些 UI Automation 节点包含正文，能否观察追加、修订和滚动。若无可用文本，先记录受影响的系统版本和控件能力，向用户说明限制。
2. **可分发性**　尽早用最小 WinUI 3 窗口验证单文件发布，检查脱离构建目录后能否独立启动，在原 EXE 所在位置创建配置。验证通过后再扩充界面。
3. **输入边界**　先在测试编辑框用合成字幕验证开启边界、停止、焦点丢失和权限限制。真实字幕源和输入目标分别验证通过后再联调。

## 字幕获取

[LiveCaptionReader](../src/WinCaptionFlow/LiveCaptionReader.cs) 在后台定位系统目录下的 LiveCaptions.exe 主窗口，通过 UI Automation 按 AutomationId 查找 `CaptionsTextBlock`。先读取 CurrentName，空值时尝试 TextPattern。读取中每 300 毫秒轮询，等待中每 900 毫秒重试。缓存的节点每 3 秒重新定位一次，读取错误时丢弃。界面只处理变化的快照，不遍历其他应用的文字。

[微软的文本控件规范](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-supporttextcontroltype)允许文本控件不提供 TextPattern。实时字幕窗口的具体结构和事件支持需要逐版实测。窗口失效时释放订阅，取消旧读取任务，提示连接中断，重试后重新定位。只向界面线程派发状态或段落变化。

## 从可见文本到段落

1. [主窗口](../src/WinCaptionFlow/MainWindow.xaml.cs) 串行轮询，丢弃旧读取器的迟到结果。采用本地时间显示段落第一次出现的时刻，用单调时钟判断两次有效变更之间的停顿。
2. [CaptionHistory](../src/WinCaptionFlow/CaptionHistory.cs) 对比去掉视觉折行的快照。相同文本不动，前缀未变时追加增量。滚动和修订同时出现时查找最长可用前缀匹配，替换变化的尾部。无重叠时，优先修订尚未结束的末句，遇到停顿或完整句末则保留前文。对齐缓冲区额外保留约 1024 个字符的前文以应对窗口重新展开，按行裁剪。已滚出的历史行在本次会话内继续保留。
3. [SentenceSplitter](../src/WinCaptionFlow/SentenceSplitter.cs) 从受影响的行开始重新断句。中英文句末标点、连续标点和闭引号合并处理，数字间的小数点不拆分。正文至少 2 秒不变后，下一次新增内容另起一段。该阈值是停顿的近似值，不测量音频静音长度。
4. [CaptionRow](../src/WinCaptionFlow/CaptionRow.cs) 以递增 ID 记录顺序，创建时固定时间戳。文本修订通知列表更新原对象，保留勾选。段落合并时已消失的行会移除。行内复制直接取该行，多选复制按 ID 排序后用 Windows 换行连接，写入时不附加时间或尾部换行。

例如，快照依次为“预算是三”、“预算是四”、“预算是四万。何时上线？”时，应得到“预算是四万。”和“何时上线？”两段。首段时间沿用第一次观察时间。若只看见相同快照，无法完全区分重复发言和重复读取。无法可靠对齐时暂停向外输入，避免重新输入屏幕上整段文字。

## 全局快捷键与输入

- [设置页](../src/WinCaptionFlow/SettingsPage.xaml) 只在录制按钮获得焦点时处理按键。[GlobalShortcut](../src/WinCaptionFlow/GlobalShortcut.cs) 在主窗口使用 [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey) 和 `MOD_NOREPEAT`，处理 `WM_HOTKEY`。先以独立 ID 注册新组合键，配置保存成功后才注销旧组合。失败则回滚，关闭窗口时释放注册。
- [输入会话](../src/WinCaptionFlow/MainWindow.Input.cs) 开启时重新读取系统快照，排除当时已有的全部可见正文。识别到系统的 `ReadyToCaptionTextBlock` 表示已就绪但当前没有正文。只有能确认来源可用时才启动。停用、断开或重新连接会使旧的异步结果失效，丢弃未发送内容。
- [LiveTail](../src/WinCaptionFlow/LiveTail.cs) 不依赖段落完成或历史选择。按快照的前缀及滚动重叠跟踪已发送位置，记录未发字符的首次出现时间，变化的尾部重新计时。约每 250 毫秒检查一次，稳定 600 毫秒后按完整文本元素分批输出。若修订跨过已发送位置或无法可靠对齐，停止输入，不尝试删除已发文字。
- [EditorTarget](../src/WinCaptionFlow/EditorTarget.cs) 在后台读取 UI Automation 焦点和选区端点，检查控件为可编辑、非密码、启用的 Edit 或 Document。每次复核前台窗口、进程、控件运行时 ID 及选区状态，不读取编辑器正文。无法确认安全状态时拒绝输入。检查基于轮询，无法保证捕获两次检查之间非常短暂的焦点切换。
- 等修饰键释放后使用 [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) 的 Unicode 模式，过滤控制字符，不借用剪贴板。它受 Windows 权限隔离限制，且焦点检查与输入无法原子完成。写入数量不符时停用并提示核对，不自动重试或提权。目标应用忽略合成按键时，系统返回成功也不保证文字已显示。

## 单文件与配置

按 [Windows App SDK 分发说明](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/unpackage-winui-app?tabs=csharp)采用非打包、自包含的 WinUI 3 发布方式。设置 `WindowsPackageType=None`、`WindowsAppSDKSelfContained=true`、`SelfContained=true`、`EnableMsixTooling=true`、`PublishSingleFile=true` 和 `IncludeAllContentForSelfExtract=true`。

单文件指用户只需取得一个 EXE，运行时可能解包依赖。以 `Environment.ProcessPath` 定位原始可执行文件，配置不得跟随当前工作目录或解包目录。初始内容建议如下。

```json
{
  "schemaVersion": 1,
  "hotkey": null
}
```

绑定后 `hotkey` 为含 `Modifiers` 和 `Key` 的对象，使用 Win32 修饰键位和虚拟键码，例如 Ctrl + Shift + K 对应 6 和 75。[设置保存](../src/WinCaptionFlow/Settings.cs) 先校验，再在同目录写入临时文件并替换。损坏或版本未知时保留原件并提示。只保存有效组合键等偏好，启动时重新注册，不持久化输入开启状态、焦点目标或字幕。
