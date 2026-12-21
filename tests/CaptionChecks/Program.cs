using WinCaptionFlow;

int passed = 0;
var start = new DateTime(2026, 1, 1, 9, 1, 2);
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
    passed++;
}

void Replay(string name, string[] frames, params string[] expected)
{
    var history = new CaptionHistory();
    for (int i = 0; i < frames.Length; i++)
        history.Observe(frames[i], start.AddMilliseconds(300 * i), 300 * i);
    Check(history.Rows.Select(row => row.Text).SequenceEqual(expected), name);
}

Replay("duplicates", ["今天", "今天", "今天几号？"], "今天几号？");
Replay("full revision", ["三点", "四点开会。", "四点开会。带资料吗？"], "四点开会。", "带资料吗？");
Replay("tail rewrite", ["预算是三", "预算是四", "预算是四万。何时上线？"], "预算是四万。", "何时上线？");
Replay("roll", ["甲。乙。", "乙。丙。", "丙。丁。"], "甲。", "乙。", "丙。", "丁。");
Replay("partial line", ["开场。请问明天", "问明天几点开会？"], "开场。", "请问明天几点开会？");
Replay("scroll and edit", ["结束。预算是三", "预算是四万。"], "结束。", "预算是四万。");
Replay("shrink then grow", ["明天上午开会。", "上午开会。", "上午开会。请准时。"], "明天上午开会。", "请准时。");
Replay("restore clipped start", ["明天上午开会。", "上午开会。", "明天上午开会。请准时。"], "明天上午开会。", "请准时。");
Replay("expand after scroll", ["甲。乙。", "乙。丙。", "甲。乙。丙。丁。"], "甲。", "乙。", "丙。", "丁。");
Replay("distinct repeats", ["好。", "好。好。"], "好。", "好。");
Replay("quotes", ["他说：“确定吗？！", "他说：“确定吗？！”好。"], "他说：“确定吗？！”", "好。");
Replay("numbers", ["版本 3.", "版本 3.14。Ready? Yes!"], "版本 3.14。", "Ready?", "Yes!");
Replay("visual wrap", ["  明天\r\n开会。Hello\nworld!  "], "明天开会。", "Hello world!");
Replay("replacement after stop", ["第一句。", "下一句。"], "第一句。", "下一句。");
Replay("blank frame", ["问题", "", "问题。"], "问题。");
Replay("punctuation revision", ["好。明天？", "好，明天？"], "好，明天？");

var h = new CaptionHistory();
void Feed(string value, int ms) => h.Observe(value, start.AddMilliseconds(ms), ms);
Feed("第一", 0);
var first = h.Rows.Single();
Feed("第一段", 1000);
Feed("第一段", 2800);
Feed("第一段第二段", 3000);
Check(h.Rows.Count == 2 && h.Rows[1].Text == "第二段", "unchanged frames do not reset pause");
Feed("第一段新内容", 3300);
Check(h.Rows.Count == 2 && h.Rows[1].Text == "新内容", "pause survives tail rewrite");
Check(ReferenceEquals(first, h.Rows[0]) && first.Timestamp == "09:01:02" &&
      h.Rows[1].Timestamp == "09:01:05", "timestamp and identity preserved");
h.Disconnect();
Feed("第一段新内容", 3600);
Feed("第一段新内容第三段", 3900);
Check(h.Rows.Count == 3, "reconnect without duplicate");
var copied = CaptionRow.Format([h.Rows[2], first, first]);
Check(copied == "第一段\r\n第三段" && CaptionRow.Format([]) == "", "copy order, unique, no metadata");
Feed("第一段新内容第三段已修订", 4200);
Check(copied == "第一段\r\n第三段" && CaptionRow.Format([h.Rows[2]]) == "第三段已修订", "snapshot copy");
var rapid = new CaptionHistory();
var afterPause = new CaptionHistory();
afterPause.Observe("请问几点开始？", start, 0);
afterPause.Observe("请问地点在哪里？", start.AddSeconds(4), 4000);
Check(afterPause.Rows.Count == 2, "independent questions with similar starts");
for (int i = 0; i < 1000; i++)
    rapid.Observe($"第{i}段。第{i+1}段。", start, 100 * i);
Check(rapid.Rows.Count == 1001 && rapid.Rows.Select((r, i) => r.Text == $"第{i}段。").All(ok => ok),
    "long rolling session and same-second order");
var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
try
{
    var settings = new Settings(path);
    var binding = new Shortcut(6, 75);
    Check(settings.Initialize() == null && settings.Binding == null, "no default shortcut");
    Check(binding.ToString() == "Ctrl + Shift + K" && settings.Save(binding) == null, "save chord");
    var restored = new Settings(path);
    Check(restored.Initialize() == null && restored.Binding == binding, "restore chord");
    Check(restored.Save(new(4, 65)) != null && restored.Binding == binding, "reject shift-only");
    Check(restored.Save(null) == null && restored.Binding == null, "clear binding");
    File.WriteAllText(path, """{"schemaVersion":1,"hotkey":{"Modifiers":9,"Key":75}}""");
    var broken = new Settings(path);
    Check(broken.Initialize() != null && broken.Save(binding) != null && File.ReadAllText(path).Contains(":9"),
        "preserve unknown binding");
}
finally { File.Delete(path); }
var tail = new LiveTail("旧句。请问");
Check(tail.Observe("旧句。请问明天", 100) && tail.TakeStable(699) == "", "exclude old and unstable text");
Check(tail.Observe("请问明天三点", 500) && tail.TakeStable(700) == "明天", "mid-sentence start across scroll");
Check(tail.Observe("请问明天四点", 800) && tail.TakeStable(1100) == "" &&
    tail.TakeStable(1400) == "四点" && tail.TakeStable(2100) == "", "revise before commit, deliver once");
Check(!tail.Observe("请问明天五点", 2200), "stop on revision of committed text");
var fresh = new LiveTail("停用期间");
Check(fresh.Observe("停用期间新😀\r\n字幕\t", 0) && fresh.TakeStable(1000) == "新😀字幕",
    "reactivation skips backlog, keeps Unicode, no enter");
Check(!fresh.Observe("无关的新窗口", 1100), "reject lost alignment");
var empty = new LiveTail("");
Check(empty.Observe("第一句话", 0) && empty.TakeStable(600) == "第一句话", "start before speech");
Console.WriteLine($"{passed} checks passed");
