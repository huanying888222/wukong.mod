using System.Text.Json;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// This fixture compiles the EXACT pre-change CgSpeaker.cs saved at opening.
// It does not include any final source. Native movie events are replayed on the
// same offline stubs so old wording/counts can be contrasted with the new cue output.
var expected = new Dictionary<int, string>
{
    [3] = "进入剧情CG",
    [41] = "进入剧情CG",
    [42] = "",
    [43] = "",
    [2] = "",
    [1] = "",
};
var labels = new Dictionary<int, string>
{
    [3] = "normal StorySequence",
    [41] = "boss intro wording",
    [42] = "boss phase wording",
    [43] = "battle-finish asset token",
    [2] = "InteractorSequence shrine",
    [1] = "name card",
};
string? jsonPath = null;
for (int i = 0; i < args.Length; i++)
    if (args[i] == "--json" && i + 1 < args.Length) jsonPath = args[++i];
var outputs = new List<object>();
int mismatches = 0;
var events = BGS_EventCollectionCS.Events;
CgSpeaker.TryInit(new UObject());
foreach (var pair in expected)
{
    CgSpeaker.Reset("before replay reset");
    A11yTolk.Lines.Clear();
    events.Camera = pair.Key;
    var begin = events.Evt_NotifyMovieBegin ?? throw new Exception("baseline did not subscribe movie begin");
    begin(pair.Key, 1);
    string actual = string.Join("|", A11yTolk.Lines);
    if (actual != pair.Value) mismatches++;
    outputs.Add(new
    {
        sequence = pair.Key,
        description = labels[pair.Key],
        expectedOld = pair.Value,
        actualOld = actual,
        utterances = A11yTolk.Lines.ToArray(),
    });
    Console.WriteLine($"OLD seq={pair.Key} desc={labels[pair.Key]} -> [{(actual.Length == 0 ? "<silent>" : actual)}]");
}
Console.WriteLine($"OLD-BASELINE total={outputs.Count} mismatches={mismatches}");
if (jsonPath != null)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jsonPath))!);
    File.WriteAllText(jsonPath, JsonSerializer.Serialize(new
    {
        fixture = "opening original csharp/WkAccess/BM/UI/CgSpeaker.cs (before any edit)",
        originalSha256 = "298059b8d2d456f019c12a97487e67f653f33f27b4255dd35bca3978cdf11335",
        invocation = "real old CgSpeaker public TryInit + Evt_NotifyMovieBegin native callbacks",
        offlineOnly = true,
        cases = outputs,
        mismatches,
    }, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
}
return mismatches == 0 ? 0 : 3;
