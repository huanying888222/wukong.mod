using WkAccess.A11y;
using WkAccess.Core.Review;
using WkAccess.BM.UI;
using WkAccess.A11yMod;
using UnrealEngine.InputCore;
using static WkAccess.A11y.A11yTolk;

int passed = 0;
void Check(bool ok, string what)
{
    if (!ok) throw new Exception(what);
    passed++;
}

void Key(FKey key, string expected)
{
    int start = Spoken.Count;
    Check(ReviewMode.TryHandleKey(key, false, false, false), $"did not consume {key}");
    Check(Spoken.Count == start + 1 && Spoken[^1] == expected, $"{key} expected {expected} got {Spoken[^1]}");
}

void Pad(FKey key, string expected)
{
    int start = Spoken.Count;
    Check(ReviewShortcutGamepad.HandleKey(key, true), $"did not consume {key}");
    Check(ReviewShortcutGamepad.HandleKey(key, true), $"held {key}");
    Check(ReviewShortcutGamepad.HandleKey(key, false), $"release {key}");
    Check(Spoken.Count == start + 1 && Spoken[^1] == expected, $"{key} expected {expected} got {Spoken[^1]}");
}

// Running this suite repeatedly uses the same path. A fresh process must start with zero entries.
const string folder = "mod-review-test";
SpeechHistory.Init(folder);
ReviewMode.Start();
Check(SpeechHistory.Count == 0, "fresh process");
Check(!ReviewMode.TryHandleKey(EKeys.Enter, false, false, false), "closed");
Check(ReviewMode.OpenAtLatest() && Spoken[^1] == "复查，没有记录", "empty");
Key(EKeys.Left, "目标，暂无记录");
Key(EKeys.Right, "全部，暂无记录");
Key(EKeys.Enter, "暂无朗读历史。");
ReviewMode.Toggle();
SpeechHistory.Add(null);
SpeechHistory.Add("  ");
Check(SpeechHistory.Count == 0, "empty input");
for (int i = 0; i < 5000; i++) SpeechHistory.Add("消息" + i);
Check(SpeechHistory.Count == 5000 && SpeechHistory.GetAt(0) == "消息0", "no truncation");
Check(SpeechHistory.GetAt(-1) == null && SpeechHistory.GetAt(5000) == null, "read bounds");
Check(ReviewMode.OpenAtLatest() && Spoken[^1] == "复查，共5000条。消息4999", "newest");
int spokenCount = Spoken.Count;
Check(ReviewMode.OpenAtLatest() && Spoken.Count == spokenCount, "open twice");
Check(ReviewMode.TryHandleKey(EKeys.Left, true, false, false) && Spoken.Count == spokenCount, "modified direction");
Check(ReviewMode.TryHandleKey(EKeys.Enter, false, true, false) && Spoken.Count == spokenCount, "no clear");
Check(!ReviewMode.TryHandleKey(new("Other"), false, false, false), "unrelated key");
Key(EKeys.Down, "已经是最新一条。");
Key(EKeys.PageUp, "消息4979");
Key(EKeys.Up, "消息4978");
Key(EKeys.PageDown, "消息4998");
Key(EKeys.Down, "消息4999");
Key(EKeys.Home, "消息0");
Key(EKeys.PageUp, "已经是最旧一条。");
Key(EKeys.PageDown, "消息20");
Key(EKeys.End, "消息4999");
SpeechHistory.AddObtained("获得药材；4");
SpeechHistory.AddObtained("获得药材；4");
SpeechHistory.AddConsumed("消耗药材；1", "role", "1", "i");
SpeechHistory.AddConsumed("消耗药材；1", "role", "2", "i");
SpeechHistory.AddGrowth("升至31级");
SpeechHistory.AddConsumed("消耗药材；1", "role", "1", "i");
SpeechHistory.AddResults("击败，广智");
SpeechHistory.AddExploration("回目");
SpeechHistory.AddGuidance("跳跃");
SpeechHistory.AddDialogue("村民；别过桥");
SpeechHistory.AddTarget("开门");
Check(SpeechHistory.Count == 5010, "distinct events");
Key(EKeys.Enter, "消息4999");
Key(EKeys.Right, "获得，药材；4");
Key(EKeys.Up, "药材；4");
Key(EKeys.Right, "消耗，药材；1");
Key(EKeys.Up, "药材；1");
Key(EKeys.Up, "已经是最旧一条。");
Key(EKeys.Right, "成长与养成，升至31级");
Key(EKeys.Right, "战果与挑战，击败，广智");
Key(EKeys.Right, "探索与进度，回目");
Key(EKeys.Right, "教学与重要提示，跳跃");
Key(EKeys.Right, "对白，村民；别过桥");
Key(EKeys.Right, "目标，开门");
Key(EKeys.Right, "全部，开门");
Pad(EKeys.Gamepad_DPad_Left, "目标，开门");
Pad(EKeys.Gamepad_DPad_Right, "全部，开门");
Pad(EKeys.Gamepad_DPad_Up, "村民；别过桥");
Pad(EKeys.Gamepad_DPad_Down, "开门");
Pad(EKeys.Gamepad_FaceButton_Bottom, "开门");
Pad(EKeys.Gamepad_FaceButton_Right, "复查关闭");
Check(SpeechHistory.Count == 5010 && !ReviewMode.IsOpen, "read-only");
int returns = 0;
bool RestoreGroup() { returns++; Spoken.Add("复查记录 6/9"); return true; }
Check(ReviewMode.FromSettings(RestoreGroup), "settings review");
int beforeBack = Spoken.Count;
ReviewMode.Back();
Check(!ReviewMode.IsOpen && returns == 1 && Spoken.Count == beforeBack + 1 &&
    Spoken[^1] == "复查记录 6/9", "back did not restore the parent exactly once");
ReviewMode.Back();
Check(returns == 1 && !ReviewMode.IsOpen, "stale back reopened review");
Check(ReviewMode.FromSettings(RestoreGroup), "pad review");
Pad(EKeys.Gamepad_FaceButton_Right, "复查记录 6/9");
Check(returns == 2 && !ReviewMode.IsOpen, "pad parent");
Check(ReviewMode.FromSettings(RestoreGroup), "escape review");
ReviewMode.Toggle();
Check(ReviewMode.OpenAtLatest(), "shortcut from world");
ReviewMode.Back();
Check(returns == 2 && !ReviewMode.IsOpen && Spoken[^1] == "复查关闭", "shortcut inherited settings parent");
Check(ReviewMode.FromSettings(RestoreGroup), "pre reload review");
ReviewMode.Stop();
ReviewMode.Start();
ReviewMode.Back();
Check(returns == 2 && !ReviewMode.IsOpen, "reload leaked parent");
ReviewMode.Toggle();
var old = SpeechHistory.Current!;
var newOwner = ReviewLog.ForSession(folder.ToUpperInvariant() + Path.DirectorySeparatorChar);
Check(!old.Active && !ReviewMode.IsOpen && !old.Append(ReviewCategory.Target, "ignored", 9000), "stale owner");
Check(old.ReadAt(ReviewCategory.All, 0) == null && old.Count() == 0, "no stale read");
Check(!ReviewMode.TryHandleKey(EKeys.Up, false, false, false), "stale keyboard");
SpeechHistory.Stop();
Check(newOwner.Active && newOwner.Count() == 5010, "stale Stop");
Check(newOwner.Append(ReviewCategory.Dialogue, " a\nb ", 1234), "append");
Check(!newOwner.Append(ReviewCategory.Dialogue, "a b", 6233), "adjacent within five seconds");
Check(newOwner.Append(ReviewCategory.Dialogue, "a b", 6234), "dedup expiry");
Check(newOwner.Append(ReviewCategory.Target, "a b", 6235), "same text other category");
Check(newOwner.Append(ReviewCategory.Consumed, "消耗药材；1", 6236, "role2", "1", "i"), "different save");
Check(!newOwner.Append(ReviewCategory.Consumed, "消耗药材；1", 6237, "role", "1", "i"), "same event after reload");
Check(newOwner.Append(ReviewCategory.Consumed, "消耗灵蕴；1", 6238, "role", "1", "j"), "same event different item");
newOwner.Stop();
SpeechHistory.Init(folder);
Check(SpeechHistory.Count == 5015 && SpeechHistory.GetAt(0) == "消息0", "hot reload");
SpeechHistory.Init(folder + "-different");
Check(SpeechHistory.Count == 0, "slot isolation");
ReviewMode.Stop();
SpeechHistory.Stop();
// CurrentData is shared by the live benchmark and the history picker. Compare samples too.
bool Current(bool running = false, bool historical = false, int n = 12, int first = 8, int last = 20) =>
    PerformanceResult.Current(running, historical, 10, 12, n, 8, 20, first, last);
Check(Current(), "current benchmark");
Check(!Current(running: true) && !Current(historical: true), "test or history open");
Check(!Current(n: 0) && !Current(n: 11), "record size");
Check(!Current(first: 1) && !Current(last: 19), "older chosen, popup closed");
string? Report(string average, string memory) => PerformanceResult.Format("Text Block", new[]
{
    ("average", average, 60), ("high", "80", 80), ("low", "25", 31),
    ("fps95", "44", 44), ("cpu", "51", 51), ("gpu", "97", 97)
}, memory, 6.26f, "Text Block", new[]
{
    ("帧生成", "开启", false), ("系统版本", "11", true), ("驱动", "Text Block", true)
});
Check(Report("24", "6.3") == null && Report("", "6.3") == null, "hidden or placeholder average");
const string report = "性能测试结果；平均60帧；最高80帧；95%的时间达到44帧；处理器平均51%；显卡平均97%；平均显存6.3 GB；画质信息。帧生成 开启；系统信息。系统版本 11";
Check(Report("60", "6.3") == report, "displayed values with graphics and system");
Check(Report("60", "6,3") == report.Replace("6.3", "6,3"), "localized decimals");
Check(Report("60", "7") == report.Replace("；平均显存6.3 GB", ""), "incorrect memory omitted");
PerformanceResult.Remember(report);
PerformanceResult.SpeakLast();
Check(Spoken[^1] == report, "F3 latest");
PerformanceResult.Clear();
PerformanceResult.SpeakLast();
Check(Spoken[^1] == "暂无性能测试结果", "unload");
Console.WriteLine($"Review and benchmark passed {passed} checks.");
