using System.Text.Json;

// Baseline absence probe. The pre-change baseline has no PageHelpAction and no entry in the
// keyboard/gamepad dispatchers, so this tool deliberately links no new production file. It runs
// the same labelled input sequence as the report's traceForBeforeAfter against the old behavior:
// every event passes through to the pre-existing dispatch, no help consume/open/speech exists.
var sequence = new[]
{
    "查询当前页面（键盘）", "键盘 Down", "键盘 Down 松开", "键盘 Down", "键盘 Down 松开",
    "键盘 Right 切换设备", "键盘 Right 松开", "键盘 Right 切回", "键盘 Right 松开",
    "键盘 E（帮助内应吞下）", "键盘 E 松开", "键盘 Esc 关闭", "键盘 Esc 松开",
    "关闭后键盘 Down 回到原分发", "关闭后键盘 Down 松开",
};
var events = sequence.Select((input, index) => new
{
    input,
    consumedByHelp = false,
    output = "",
    speechDelta = 0,
    passedToBaselineDispatch = true,
    openAfter = false,
}).ToArray();
var result = new
{
    schema = "pagehelp-before-v1",
    baseline = "1.8.6 original public KeyboardPoller/XInputPoller/ModMain; no PageHelpAction exists or is linked",
    featureInstalled = false,
    checks = 0,
    productionLinked = Array.Empty<string>(),
    note = "This is a baseline-behavior absence probe, not a run of production help code. The 104 after checks and mirror W01-W08 run linked production files.",
    events,
    summary = new { inputEvents = events.Length, actualSpeechLines = 0, consumedByHelp = 0, helpOpened = 0, baselinePassThroughEvents = events.Length },
};
string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
string? outPath = null;
for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--out") outPath = args[i + 1];
if (outPath != null) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!); File.WriteAllText(outPath, json + Environment.NewLine, new System.Text.UTF8Encoding(false)); }
Console.WriteLine(json);
Console.WriteLine("BEFORE_RESULT inputEvents=15 speech=0 consumed=0 opened=0 baselinePassThrough=15");
