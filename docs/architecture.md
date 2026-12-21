# 技术方案与待验证项

当前版本使用 C#、.NET 10、Windows App SDK 1.8.12 和 WinUI 3，目标为 Windows 11 x64。项目依赖见 [WinCaptionFlow.csproj](../src/WinCaptionFlow/WinCaptionFlow.csproj)，构建步骤见 [Windows 工作流](../.github/workflows/windows.yml)。已实现会话内字幕整理和复制。热键与焦点输入仍处于设计阶段。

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

- 在窗口消息循环中使用 [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey) 和 `MOD_NOREPEAT`，处理 `WM_HOTKEY`。绑定变更时先验证新组合键，再替换旧绑定。保存失败回滚，退出释放注册。
- 开启时记录当前前台窗口、焦点元素和最新快照范围。将当时所有可见文本连同尚不稳定的尾部标为既有内容。后续对齐时跟踪该边界，避免把旧尾部变稳定误判为新增。已发文字即使被系统改写也不回删，列表仍可显示修订。
- 等快捷键修饰键释放后再输入。每批发送前复核会话编号、焦点、可编辑性、密码属性和选区，避免替换已选正文。停用或失焦时使会话失效并丢弃队列。重新启用创建新会话。
- 评估 [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) 的 Unicode 文本输入方式，过滤控制字符，将换行转换为空格，不借用剪贴板。它受 Windows 权限隔离限制，且焦点检查与输入无法原子完成。短批发送并检测部分写入，异常时停用并提示核对，不自动重试或提权。对无法安全识别的编辑器保留手动复制路径。

## 单文件与配置

按 [Windows App SDK 分发说明](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/unpackage-winui-app?tabs=csharp)采用非打包、自包含的 WinUI 3 发布方式。设置 `WindowsPackageType=None`、`WindowsAppSDKSelfContained=true`、`SelfContained=true`、`EnableMsixTooling=true`、`PublishSingleFile=true` 和 `IncludeAllContentForSelfExtract=true`。

单文件指用户只需取得一个 EXE，运行时可能解包依赖。以 `Environment.ProcessPath` 定位原始可执行文件，配置不得跟随当前工作目录或解包目录。初始内容建议如下。

```json
{
  "schemaVersion": 1,
  "hotkey": null
}
```

设置保存先校验，再在同目录写入临时文件并替换。损坏或版本未知时保留原件并提示。只保存有效组合键等偏好，启动时重新注册，不持久化输入开启状态、焦点目标或字幕。
