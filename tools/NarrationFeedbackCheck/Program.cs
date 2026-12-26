using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;

namespace NarrationFeedbackCheck;

internal sealed class CaseFailure : Exception
{
    internal string Token { get; }
    internal CaseFailure(string token, string detail) : base(detail) { Token = token; }
}

internal sealed class CaseResult
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "failed";
    public string FailureToken { get; set; } = "";
    public string Message { get; set; } = "";
    public long DurationMs { get; set; }
    public List<string> Observations { get; set; } = new();
}

internal sealed class ResultDocument
{
    public string Tool { get; set; } = "NarrationFeedbackCheck";
    public string Wiring { get; set; } = "完整接线镜像中的真实设置/键表/桥接代码 + 测试替身发布端";
    public string Timestamp { get; set; } = "";
    public int ExitCode { get; set; }
    public int Total { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public List<CaseResult> Cases { get; set; } = new();
}

internal static class Records
{
    internal const string StoryOpen = "[Description] chapter kind=story id=101 instance=1 event=open";
    internal const string StoryClose = "[Description] chapter kind=story id=101 instance=1 event=close";
    internal const string Begin = "[Description] chapter kind=start id=101 instance=1 event=begin ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene";
    internal const string Caption = "[Description] chapter kind=start id=101 instance=1 event=caption 口述测试 ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene";
    internal const string Gap = "[Description] chapter kind=start id=101 instance=1 event=gap ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene";
    internal const string Embedded = "[Description] chapter kind=start id=101 instance=1 event=embedded last=458";
    internal const string FilmReturn = "[Description] chapter kind=start id=101 instance=1 event=film-return ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene";
    internal const string Resume = "[Description] chapter kind=start id=101 instance=1 event=resume unavailable asset=";
    internal const string CutSkip = "[Description] chapter kind=cut id=101 instance=1 event=skip last=458";
    internal const string Timing = "[Description] chapter kind=start id=101 instance=1 samples=7 meanUs=101.5 maxUs=1212.0";
    internal const string ResultVoice = "[Description] chapter kind=start id=101 instance=1 cue=1080 at=1120 result=voice";
    internal const string ResultReader = "[Description] chapter kind=start id=101 instance=1 cue=1081 at=1121 result=reader";
    internal const string ResultBusy = "[Description] chapter kind=start id=101 instance=1 cue=1082 at=1122 result=busy";
    internal const string ResultMissed = "[Description] chapter kind=start id=101 instance=1 cue=1083 at=1123 result=missed";
    internal const string ResultFailed = "[Description] chapter kind=start id=101 instance=1 cue=1084 at=1124 result=failed";

    internal static string Open(int id, int instance = 1) => "[Description] chapter kind=story id=" + id + " instance=" + instance + " event=open";
    internal static string Close(int id, int instance = 1) => "[Description] chapter kind=story id=" + id + " instance=" + instance + " event=close";
    internal static string Result(int cue, string result = "voice") =>
        "[Description] chapter kind=start id=101 instance=1 cue=" + cue + " at=" + (cue + 40) + " result=" + result;
}

internal sealed class CaseContext
{
    internal readonly string Directory;
    internal readonly List<string> Observations = new();
    private int _fixtureIndex;

    internal CaseContext(string directory)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
    }

    internal Fixture NewFixture(string label, bool initialize = true)
    {
        Fixture.ResetGlobal();
        var dir = Path.Combine(Directory, label + "-" + (++_fixtureIndex));
        if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
        System.IO.Directory.CreateDirectory(dir);
        var f = new Fixture(dir);
        NarrationFeedback.DesktopResolver = () => f.Desktop;
        if (initialize) f.Initialize();
        return f;
    }

    internal void Observe(string key, object? value)
    {
        Observations.Add(key + "=" + Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
    }
}

internal sealed class Fixture
{
    internal readonly string Dir, Mod, LogDir, Desktop;
    internal SettingGroup Group = null!;

    internal Fixture(string dir)
    {
        Dir = dir;
        Mod = Path.Combine(dir, "mod");
        LogDir = Path.Combine(Mod, "descriptions");
        Desktop = Path.Combine(dir, "desktop");
        System.IO.Directory.CreateDirectory(Mod);
        System.IO.Directory.CreateDirectory(Desktop);
    }

    internal SettingDef FeedbackDef => Group.Items.Single(d => d.Key == NarrationFeedbackSettings.FeedbackKey);
    internal SettingDef ExportDef => Group.Items.Single(d => d.Key == NarrationFeedbackSettings.ExportKey);

    internal static void ResetGlobal()
    {
        try { NarrationFeedbackBridge.Stop(); } catch { }
        try { NarrationFeedback.Stop(); } catch { }
        if (NarrationFeedback.ExportBusy) SpinWait.SpinUntil(() => !NarrationFeedback.ExportBusy, 5000);
        FThreading.ClearForTests();
        A11yTolk.ClearForTests();
        A11yLog.ClearForTests();
        WkConfig.ClearForTests();
        NarrationFeedback.DesktopResolver = () => throw new InvalidOperationException("测试未注入模拟桌面");
    }

    internal void Initialize()
    {
        NarrationFeedbackBridge.Stop();
        NarrationFeedback.Stop();
        KeyTable.Init();
        Group = WiredProbe.BuildNarrationFeedbackMenu();
        ExtractedSettingsRegistry.ApplyLoadedGroup(Group);
        KeyConfig.Apply();
        NarrationFeedback.Start(Mod);
        NarrationFeedbackBridge.Start();
    }

    internal void StopRuntime()
    {
        NarrationFeedbackBridge.Stop();
        NarrationFeedback.Stop();
    }

    internal string ValueText => ExtractedSettingsRegistry.ValueText(FeedbackDef);
    internal void ToggleOn() => ExtractedSettingsRegistry.ToggleBool(FeedbackDef);
    internal void ToggleOff() => ExtractedSettingsRegistry.ToggleBool(FeedbackDef);
    internal void Publish(string line) => AudioDescriptionHandler.MirrorOnlyPublishFeedback(line);
    internal string[] Logs => System.IO.Directory.Exists(LogDir)
        ? System.IO.Directory.EnumerateFiles(LogDir, "chapters-*.log").OrderBy(x => x, StringComparer.Ordinal).ToArray()
        : Array.Empty<string>();
    internal string[] Zips => System.IO.Directory.Exists(Desktop)
        ? System.IO.Directory.EnumerateFiles(Desktop, "*.zip").OrderBy(x => x, StringComparer.Ordinal).ToArray()
        : Array.Empty<string>();
    internal byte[] MarkerBytes => File.Exists(Path.Combine(LogDir, "chapters.series"))
        ? File.ReadAllBytes(Path.Combine(LogDir, "chapters.series")) : Array.Empty<byte>();
    internal string LogText(int index = 0) => new UTF8Encoding(false, true).GetString(Program.ReadBytesShared(Logs[index]));
    internal string[] LogLines(int index = 0) => LogText(index).Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

    internal bool PressKey(FKey key, bool shift = false, bool ctrl = false, bool alt = false)
    {
        var entry = KeyTable.Match(key, shift, ctrl, alt);
        if (entry == null) return false;
        entry.Fn();
        return true;
    }

    internal int WaitUiEnqueued(int before, int timeoutMs = 8000)
    {
        if (!SpinWait.SpinUntil(() => FThreading.EnqueuedCount > before, timeoutMs))
            throw new CaseFailure("ASYNC_COMPLETION_TIMEOUT", "等待导出完成投递超时");
        return FThreading.RunPending();
    }

    internal void TriggerF8AndWait()
    {
        int before = FThreading.EnqueuedCount;
        if (!PressKey(EKeys.F8)) throw new CaseFailure("F8_NOT_BOUND", "按默认 F8 没有任何键位命中");
        WaitUiEnqueued(before);
        if (!SpinWait.SpinUntil(() => !NarrationFeedback.ExportBusy, 5000))
            throw new CaseFailure("EXPORT_STILL_BUSY", "完成提示已出但导出仍占用");
    }

    internal void TriggerMenuAndWait()
    {
        int before = FThreading.EnqueuedCount;
        ExportDef.RunAction?.Invoke();
        WaitUiEnqueued(before);
        if (!SpinWait.SpinUntil(() => !NarrationFeedback.ExportBusy, 5000))
            throw new CaseFailure("EXPORT_STILL_BUSY", "完成提示已出但导出仍占用");
    }
}

internal sealed class DenyWrite : IDisposable
{
    private readonly string _path, _identity;
    private bool _applied;

    internal DenyWrite(string path)
    {
        _path = path;
        _identity = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        var p = Process.Start(new ProcessStartInfo("icacls.exe")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { path, "/deny", _identity + ":(OI)(CI)(WD,AD)" },
        }) ?? throw new InvalidOperationException("无法启动 icacls");
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new CaseFailure("ACL_SETUP_FAILED", "icacls deny 失败: " + output);
        try
        {
            using (File.Create(Path.Combine(path, "wkaccess-probe.tmp"))) { }
            File.Delete(Path.Combine(path, "wkaccess-probe.tmp"));
            throw new CaseFailure("ACL_SETUP_FAILED", "deny 后仍可写入测试目录");
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        _applied = true;
    }

    public void Dispose()
    {
        if (!_applied) return;
        _applied = false;
        var p = Process.Start(new ProcessStartInfo("icacls.exe")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { _path, "/remove:d", _identity },
        }) ?? throw new InvalidOperationException("无法启动 icacls 恢复");
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException("ACL_RESTORE_FAILED " + output);
        string probe = Path.Combine(_path, ".wkaccess-restore-check.tmp");
        using (File.Create(probe)) { }
        File.Delete(probe);
    }
}

internal static partial class Program
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    private static string _out = "", _work = "";

    private static void Check(bool condition, string token, string? detail = null)
    {
        if (!condition) throw new CaseFailure(token, detail ?? token);
    }

    private static void Equal<T>(T actual, T expected, string token)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
            throw new CaseFailure(token, token + "：期望=" + expected + "，实际=" + actual);
    }

    private static void Has(string text, string part, string token)
    {
        if (text.IndexOf(part, StringComparison.Ordinal) < 0)
            throw new CaseFailure(token, token + "：缺少「" + part + "」于「" + text + "」");
    }

    private static void NotHas(string text, string part, string token)
    {
        if (text.IndexOf(part, StringComparison.Ordinal) >= 0)
            throw new CaseFailure(token, token + "：不应出现「" + part + "」于「" + text + "」");
    }

    private static string Hex32(char c = 'a') => new string(c, 32);
    private static string SessionName(int n, char c = 'a') => "chapters-" + n.ToString("00") + "-" + Hex32(c) + ".log";
    private static byte[] FixedGuid() => Guid.Parse("00112233-4455-6677-8899-aabbccddeeff").ToByteArray();
    private static Guid DeterministicGuid() => new Guid("00112233-4455-6677-8899-aabbccddeeff");
    private static readonly DateTime FixedNow = new DateTime(2026, 12, 26, 13, 14, 15);
    private static readonly Regex ZipNamePattern = new Regex(@"\AWKAccess口述影像日志-20261226-131415-[A-F0-9]{12}\.zip\z", RegexOptions.CultureInvariant);
    private static readonly Regex AnyZipNamePattern = new Regex(@"\AWKAccess口述影像日志-[0-9]{8}-[0-9]{6}-(?:[a-f0-9]{6}-)?[A-F0-9]{12}\.zip\z", RegexOptions.CultureInvariant);
    private static readonly Regex LogNamePattern = new Regex(@"\Achapters-0[1-9]-[a-f0-9]{32}\.log\z", RegexOptions.CultureInvariant);

    internal static byte[] ReadBytesShared(string p)
    {
        // 与导出器相同：真实 Writer 开着时以 ReadWrite 共享读取，不要求它为了测试而关闭。
        using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    private static string Sha(byte[] b) { using var h = SHA256.Create(); return Convert.ToHexString(h.ComputeHash(b)).ToLowerInvariant(); }
    private static string ShaFile(string p) => Sha(ReadBytesShared(p));

    private static (string Status, int Scenes, string FileName) RunArchive(string folder, string desktop) =>
        NarrationFeedbackArchive.Run(folder, desktop, FixedNow, DeterministicGuid);

    private static (string Status, int Scenes, string FileName) RunArchive(string folder, string desktop, DateTime now, Func<Guid> makeGuid) =>
        NarrationFeedbackArchive.Run(folder, desktop, now, makeGuid);

    private static Dictionary<string, byte[]> ReadZip(string path)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(path);
        foreach (var e in archive.Entries)
        {
            using var input = e.Open();
            using var mem = new MemoryStream();
            input.CopyTo(mem);
            result[e.FullName] = mem.ToArray();
        }
        return result;
    }

    private static string TextOf(Dictionary<string, byte[]> zip, string name)
    {
        Check(zip.ContainsKey(name), "ZIP_EXPECTED_ENTRY_MISSING", "ZIP 缺少 " + name + "；实际=" + string.Join(",", zip.Keys));
        return new UTF8Encoding(false, true).GetString(zip[name]);
    }

    private static string NewSub(CaseContext ctx, string label)
    {
        string dir = Path.Combine(ctx.Directory, label);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string[] EntriesText(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static readonly string[] RoundTripRecords =
    {
        "[Description] chapter kind=story id=10104101 instance=2 event=open",
        "[Description] chapter kind=start id=10104101 instance=2 event=begin ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene",
        "[Description] chapter kind=start id=10104101 instance=2 event=caption 口述测试 ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene",
        "[Description] chapter kind=start id=10104101 instance=2 event=gap ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene",
        "[Description] chapter kind=start id=10104101 instance=2 event=embedded last=458",
        "[Description] chapter kind=start id=10104101 instance=2 event=film-return ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene",
        "[Description] chapter kind=start id=10104101 instance=2 event=film-return unavailable asset=",
        "[Description] chapter kind=start id=10104101 instance=2 event=overlay-LoadingAdaptor last=458",
        "[Description] chapter kind=start id=10104101 instance=2 event=blocked-SeqMediaPlayer last=-1",
        "[Description] chapter kind=start id=10104101 instance=2 event=uncover-ChapterMovie ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene",
        "[Description] chapter kind=start id=10104101 instance=2 event=resume unavailable asset=",
        "[Description] chapter kind=cut id=10104101 instance=2 event=skip last=458",
        "[Description] chapter kind=start id=10104101 instance=2 samples=7 meanUs=101.5 maxUs=1212.0",
        "[Description] chapter kind=story id=10104101 instance=2 event=close",
        "[Description] chapter kind=bink id=1099 instance=0 confirmed source=Ending from=0 to=15.75 asset=/Movies/A.bk2",
        "[Description] chapter kind=bink id=1099 instance=0 event=film ms=1 length=15750 lang=zh-CN asset=/Movies/A.bk2",
        "[Description] chapter kind=bink id=1099 instance=0 event=film-end last=13380",
        "[Description] chapter kind=media id=2099 instance=0 confirmed source=ChapterMovie from=0 to=15 asset=/Game/A.A",
        "[Description] chapter kind=start id=10104101 instance=2 cue=1080 at=1120 result=voice",
        "[Description] chapter kind=start id=10104101 instance=2 cue=1081 at=1121 result=reader",
        "[Description] chapter kind=start id=10104101 instance=2 cue=1082 at=1122 result=busy",
        "[Description] chapter kind=start id=10104101 instance=2 cue=1083 at=1123 result=missed",
        "[Description] chapter kind=start id=10104101 instance=2 cue=1084 at=1124 result=failed",
    };

    private static void A01(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        Equal(s.FeedbackDef.DefaultBool, false, "DEFAULT_BOOL_OFF");
        Check(!NarrationFeedback.Enabled, "DEFAULT_ACTUAL_OFF");
        Check(!Directory.Exists(s.LogDir), "DEFAULT_NO_RECORD_DIRECTORY");
        Equal(s.ValueText, "关闭", "DEFAULT_DISPLAY_OFF");
        s.Publish(Records.StoryOpen);
        NarrationFeedback.Record(Records.Begin);
        Check(!Directory.Exists(s.LogDir) && s.Logs.Length == 0 && s.MarkerBytes.Length == 0, "DEFAULT_INPUT_NO_FILES");
        Check(!NarrationFeedback.Enabled, "DEFAULT_INPUT_STILL_OFF");
        int ttsBefore = A11yTolk.SnapshotForTests().Length;
        int queuedBefore = FThreading.EnqueuedCount;
        Check(s.PressKey(EKeys.F8), "DEFAULT_F8_ACTION_REGISTERED");
        s.WaitUiEnqueued(queuedBefore);
        Check(!NarrationFeedback.Enabled, "EXPORT_DID_NOT_ENABLE");
        Check(!Directory.Exists(s.LogDir) && s.Logs.Length == 0 && s.MarkerBytes.Length == 0, "EXPORT_DID_NOT_CREATE_CAPTURE_FILES");
        Check(!WkConfig.Has(NarrationFeedbackSettings.FeedbackKey), "EXPORT_DID_NOT_WRITE_ENABLE_CONFIG");
        Equal(s.Zips.Length, 0, "EMPTY_EXPORT_NO_ZIP");
        var said = A11yTolk.SnapshotForTests();
        Equal(said.Length, ttsBefore + 1, "EMPTY_EXPORT_ONE_NOTICE");
        Has(said.Last().Text, "没有可导出", "EMPTY_EXPORT_NOTICE_TEXT");
        Check(!said.Last().Interrupt, "EXPORT_NOTICE_NON_INTERRUPTING");
        Check(said.Last().BypassSuppress && said.Last().BypassBannerHold, "EXPORT_NOTICE_USES_EXISTING_BYPASS");
        ctx.Observe("TTS", said.Last().Text);
        ctx.Observe("files", "none");
    }

    private static void A02(CaseContext ctx)
    {
        var s = ctx.NewFixture("main", initialize: false);
        Directory.CreateDirectory(s.LogDir);
        string invite = Path.Combine(s.LogDir, "feedback.invite");
        File.WriteAllText(invite, "WKAD-FEEDBACK1", Utf8);
        File.WriteAllText(Path.Combine(s.LogDir, "trace.enabled"), "1", Utf8);
        File.WriteAllText(Path.Combine(s.LogDir, "chapters.once"), "1", Utf8);
        string before = ShaFile(invite);
        s.Initialize();
        Check(!NarrationFeedback.Enabled, "OLD_INVITE_MUST_NOT_ENABLE");
        Check(!File.Exists(Path.Combine(s.LogDir, "chapters.series")), "OLD_INVITE_MUST_NOT_CREATE_MARKER");
        s.Publish(Records.StoryOpen);
        NarrationFeedback.Record(Records.Begin);
        Equal(s.Logs.Length, 0, "OLD_INVITE_NO_LOG");
        Equal(ShaFile(invite), before, "OLD_INVITE_UNTOUCHED");
        s.ToggleOn();
        Check(NarrationFeedback.Enabled, "EXPLICIT_ENABLE_AFTER_OLD_INVITE");
        Equal(s.MarkerBytes.Length, 0, "EXPLICIT_ENABLE_NO_AUTO_SESSION");
        Equal(ShaFile(invite), before, "OLD_INVITE_STILL_UNTOUCHED");

        var z = ctx.NewFixture("saved-false", initialize: false);
        Directory.CreateDirectory(z.LogDir);
        File.WriteAllText(Path.Combine(z.LogDir, "feedback.invite"), "WKAD-FEEDBACK1", Utf8);
        WkConfig.SetBool(NarrationFeedbackSettings.FeedbackKey, false);
        z.Initialize();
        Check(!NarrationFeedback.Enabled && !File.Exists(Path.Combine(z.LogDir, "chapters.series")), "SAVED_FALSE_BEATS_OLD_INVITE");
        ctx.Observe("invites", "ignored; no enrollment, preserved bytes");
    }

    private static void A03(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        Check(!NarrationFeedback.Enabled, "PRECONDITION_OFF");
        int enq = FThreading.EnqueuedCount;
        s.ToggleOn();
        Check(NarrationFeedback.Enabled, "F3_EXPLICIT_ENABLE_ACTIVE");
        Check(WkConfig.TryGetBool(NarrationFeedbackSettings.FeedbackKey, out bool chosen) && chosen, "EXPLICIT_CHOICE_PERSISTED");
        string text = A11yTolk.SnapshotForTests().Last().Text;
        Has(text, NarrationFeedbackSettings.DisplayName, "ENABLE_PROMPT_NAME");
        Has(text, "日志可能透露剧情进度", "ENABLE_PROMPT_SPOILER");
        Has(text, "只保存在本机", "ENABLE_PROMPT_LOCAL_ONLY");
        Has(text, "F8键", "ENABLE_PROMPT_CURRENT_BINDING");
        Has(text, "ZIP", "ENABLE_PROMPT_ZIP");
        Check(A11yTolk.SnapshotForTests().Last().Interrupt, "ENABLE_PROMPT_USES_SETTINGS_ANNOUNCE_RULE");
        Equal(s.MarkerBytes.Length, 0, "ENABLE_ONLY_NO_SESSION_CONSUMED");
        Equal(s.Logs.Length, 0, "ENABLE_ONLY_NO_SESSION_FILE");
        s.Publish(Records.StoryOpen);
        Equal(s.Logs.Length, 1, "FIRST_VALID_EVENT_CREATES_ONE_SESSION");
        Equal(s.MarkerBytes.Length, 1, "FIRST_VALID_EVENT_CONSUMES_ONE_ORDINAL");
        Check(LogNamePattern.IsMatch(Path.GetFileName(s.Logs[0])), "SESSION_NAME_WHITELIST");
        Equal(s.LogLines().Length, 1, "FIRST_VALID_EVENT_ONE_LINE");
        Check(Regex.IsMatch(s.LogLines()[0], @"\A\d{2}:\d{2}:\d{2}\.\d{3} " + Regex.Escape(Records.StoryOpen) + @"\z"), "WRITER_LINE_FORMAT");
        ctx.Observe("prompt", Regex.Replace(text, "“|”", "'"));
        ctx.Observe("afterFirstEvent", "1 file, 1 line, marker length 1");
    }

    private static void A04(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.StoryOpen);
        Equal(s.MarkerBytes.Length, 1, "FIRST_RUN_RECORDED");
        A11yTolk.ClearForTests();
        s.Initialize();
        Check(NarrationFeedback.Enabled, "RESTART_EXPLICIT_TRUE_RESTORES");
        Equal(s.MarkerBytes.Length, 1, "RESTART_DOES_NOT_CONSUME_BEFORE_EVENT");
        Equal(A11yTolk.SnapshotForTests().Length, 0, "RESTART_READS_CHOICE_SILENTLY");
        s.Publish(Records.StoryClose);
        Equal(s.MarkerBytes.Length, 2, "SECOND_RUN_FIRST_EVENT_CONSUMES_SECOND_ORDINAL");
        Equal(s.Logs.Length, 2, "SECOND_RUN_NEW_SESSION_FILE");
        Check(Path.GetFileName(s.Logs[1]).StartsWith("chapters-02-", StringComparison.Ordinal), "SECOND_ORDINAL_FILENAME");
        s.ToggleOff();
        Has(A11yTolk.SnapshotForTests().Last().Text, "关闭", "OFF_ANNOUNCED");
        Check(WkConfig.TryGetBool(NarrationFeedbackSettings.FeedbackKey, out bool chosen) && !chosen, "OFF_PERSISTED_FALSE");
        byte[] frozen = ReadBytesShared(s.Logs[0]);
        A11yTolk.ClearForTests();
        s.Initialize();
        Check(!NarrationFeedback.Enabled, "RESTART_EXPLICIT_FALSE_STAYS_OFF");
        Equal(A11yTolk.SnapshotForTests().Length, 0, "FALSE_RESTART_SILENT");
        s.Publish(Records.StoryOpen);
        Equal(s.Logs.Length, 2, "FALSE_RESTART_NO_NEW_SESSION");
        Equal(s.MarkerBytes.Length, 2, "FALSE_RESTART_NO_QUOTA_CHANGE");
        Check(ReadBytesShared(s.Logs[0]).SequenceEqual(frozen), "FALSE_RESTART_NO_APPENDS");
        ctx.Observe("restart", "explicit true resumes new ordinal; explicit false stays off");
    }

    private static void A05(CaseContext ctx)
    {
        var s = ctx.NewFixture("main", initialize: false);
        WkConfig.SetBool(NarrationFeedbackSettings.FeedbackKey, true);
        s.Initialize();
        Check(!NarrationFeedback.Enabled, "SAVED_TRUE_WITHOUT_COUNTER_OFF");
        Check(!Directory.Exists(s.LogDir) && s.MarkerBytes.Length == 0, "SAVED_TRUE_NEVER_REGENERATES_COUNTER");
        Equal(A11yTolk.SnapshotForTests().Length, 0, "SAVED_TRUE_NO_ENABLE_NOTICE");
        s.Publish(Records.StoryOpen);
        NarrationFeedback.Record(Records.Begin);
        Equal(s.Logs.Length, 0, "SAVED_TRUE_NO_COUNTER_NO_WRITE");
        int before = FThreading.EnqueuedCount;
        Check(s.PressKey(EKeys.F8), "SAVED_TRUE_EXPORT_STILL_AVAILABLE");
        s.WaitUiEnqueued(before);
        Has(A11yTolk.SnapshotForTests().Last().Text, "没有可导出", "SAVED_TRUE_EXPORT_EMPTY");
        Check(!Directory.Exists(s.LogDir) && s.MarkerBytes.Length == 0, "SAVED_TRUE_EXPORT_DOES_NOT_REGENERATE");
        ctx.Observe("reason", "saved true alone is not explicit enrollment in this run");
    }

    private static void A06(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.Open(101));
        s.Publish(Records.Close(101));
        s.Publish(Records.Open(202));
        Equal(s.LogLines().Length, 3, "PRECONDITION_THREE_RECORDS");
        byte[] source = ReadBytesShared(s.Logs[0]);
        byte[] marker = (byte[])s.MarkerBytes.Clone();
        s.ToggleOff();
        Check(!NarrationFeedback.Enabled, "OFF_IMMEDIATELY_INACTIVE");
        Has(A11yTolk.SnapshotForTests().Last().Text, "关闭", "OFF_VOICE");
        s.Publish(Records.Open(303));
        NarrationFeedback.Record(Records.Open(304));
        Check(ReadBytesShared(s.Logs[0]).SequenceEqual(source) && s.MarkerBytes.SequenceEqual(marker), "OFF_NO_MORE_WRITES");
        int ttsBefore = A11yTolk.SnapshotForTests().Length;
        int enq = FThreading.EnqueuedCount;
        Check(s.PressKey(EKeys.F8), "OFF_F8_STILL_STARTS_EXPLICIT_EXPORT");
        s.WaitUiEnqueued(enq);
        Check(!NarrationFeedback.Enabled, "EXPORT_AFTER_OFF_DOES_NOT_REENABLE");
        Check(WkConfig.TryGetBool(NarrationFeedbackSettings.FeedbackKey, out bool chosen) && !chosen, "EXPORT_AFTER_OFF_LEAVES_CHOICE_FALSE");
        Check(ReadBytesShared(s.Logs[0]).SequenceEqual(source) && s.MarkerBytes.SequenceEqual(marker), "EXPORT_AFTER_OFF_RECORDS_UNCHANGED");
        Equal(s.Zips.Length, 1, "OFF_EXPORTS_OLD_RECORDS");
        Check(AnyZipNamePattern.IsMatch(Path.GetFileName(s.Zips[0])), "OFF_EXPORT_NAME");
        var said = A11yTolk.SnapshotForTests();
        Equal(said.Length, ttsBefore + 1, "OFF_EXPORT_ONE_NOTICE");
        Has(said.Last().Text, "已导出", "OFF_EXPORT_SUCCESS_TEXT");
        Has(said.Last().Text, "2 段过场", "OFF_EXPORT_SCENE_COUNT");
        Check(!said.Last().Interrupt, "OFF_EXPORT_NOTICE_NON_INTERRUPTING");
        var zip = ReadZip(s.Zips[0]);
        Equal(zip.Count, 1, "OFF_EXPORT_ONE_SESSION");
        var lines = EntriesText(TextOf(zip, Path.GetFileName(s.Logs[0])));
        Equal(lines.Length, 3, "OFF_EXPORT_OLD_THREE_LINES");
        Has(TextOf(zip, Path.GetFileName(s.Logs[0])), Records.Open(202), "OFF_EXPORT_CONTAINS_OLD");
        ctx.Observe("notice", said.Last().Text);
        ctx.Observe("bytes", "source and marker unchanged; one zip, 2 scenes, 3 rows");
    }

    private static void A07(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.StoryOpen);
        string firstFile = s.Logs[0];
        Equal(s.MarkerBytes.Length, 1, "PRE_PAUSE_QUOTA_ONE");
        s.ToggleOff();
        s.Publish(Records.StoryClose);
        Equal(s.LogLines().Length, 1, "PAUSED_DID_NOT_WRITE");
        s.ToggleOn();
        Check(NarrationFeedback.Enabled, "RESUME_SAME_RUN_ACTIVE");
        Has(A11yTolk.SnapshotForTests().Last().Text, "日志可能透露剧情进度", "RESUME_PROMPT_AGAIN");
        Equal(s.Logs.Length, 1, "RESUME_NO_SECOND_SESSION_FILE");
        Equal(s.MarkerBytes.Length, 1, "RESUME_DID_NOT_CONSUME_ANOTHER_ORDINAL");
        s.Publish(Records.Caption);
        Equal(s.Logs.Length, 1, "RESUME_SAME_LOG_FILE");
        Equal(s.LogLines().Length, 2, "RESUME_APPENDS_SAME_SESSION");
        Equal(s.MarkerBytes.Length, 1, "RESUME_QUOTA_STILL_ONE");
        Check(File.Exists(firstFile), "RESUME_KEEPS_ORIGINAL_FILE");
        ctx.Observe("marker", "1 before pause -> 1 after resume");
    }

    private static void A08(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.StoryOpen);
        NarrationFeedback.Record(Records.Begin);
        Equal(s.LogLines().Length, 2, "RECORD_REVALIDATES_ACTIVE_ACCEPT");
        byte[] frozen = ReadBytesShared(s.Logs[0]);
        s.StopRuntime();
        NarrationFeedback.Record(Records.StoryClose);
        s.Publish(Records.StoryClose);
        Check(ReadBytesShared(s.Logs[0]).SequenceEqual(frozen), "RECORD_REVALIDATES_STOP_NO_WRITE");
        Equal(s.MarkerBytes.Length, 1, "STOP_NO_QUOTA_CHANGE");
        s.Initialize();
        Check(NarrationFeedback.Enabled, "NEW_LIFECYCLE_RESTORES_SAVED_TRUE");
        NarrationFeedback.Record(Records.Caption);
        Equal(s.Logs.Length, 2, "NEW_LIFECYCLE_NEW_SESSION");
        Equal(s.LogLines(1).Length, 1, "NEW_LIFECYCLE_WRITES_ONLY_ONCE");
        Equal(s.MarkerBytes.Length, 2, "NEW_LIFECYCLE_QUOTA_TWO");
        ctx.Observe("directEntry", "active accepts; after Stop ignores; new round accepts into new file");
    }

    private static void RejectInvalid(CaseContext ctx, string label, string line)
    {
        var s = ctx.NewFixture("invalid-" + label);
        s.ToggleOn();
        Check(NarrationFeedback.Enabled, "INVALID_PRECONDITION_ACTIVE");
        int tts = A11yTolk.SnapshotForTests().Length;
        s.Publish(line);
        if (NarrationFeedback.Enabled || s.Logs.Length != 0 || s.MarkerBytes.Length != 0)
            throw new CaseFailure("INVALID_RECORD_ACCEPTED", "非法记录 " + label + " 被写入或消耗了会话额度");
        Equal(A11yTolk.SnapshotForTests().Length, tts, "INVALID_RECORD_NO_TTS");
        byte[] frozen = s.MarkerBytes;
        s.Publish(Records.StoryOpen);
        NarrationFeedback.Record(Records.Begin);
        Check(s.Logs.Length == 0 && s.MarkerBytes.SequenceEqual(frozen), "INVALID_RECORD_FAILS_CLOSED");
    }

    private static void P01(CaseContext ctx)
    {
        var invalid = new (string Label, string Line)[]
        {
            ("ordinary-log", "23:59:59.500 [WkAccess] private ordinary log"),
            ("config-json", "{\"audio.description.feedback\":true,\"private\":\"x\"}"),
            ("save-bytes", "C:\\Users\\Alice\\Documents\\save.sav private"),
            ("bare-private", "private"),
            ("unknown-event", "[Description] chapter kind=start id=101 instance=1 event=unknown last=45"),
            ("bad-result", "[Description] chapter kind=start id=101 instance=1 cue=1 at=2 result=private"),
            ("caption-17", "[Description] chapter kind=start id=101 instance=1 event=caption 12345678901234567 ms=458 length=1000 lang=zh-Hans asset=/Game/A"),
            ("suffix-secret", Records.StoryOpen + " secret"),
            ("absolute-user-path", "[Description] chapter kind=start id=101 instance=1 event=begin ms=1 length=2 lang=zh-Hans asset=/Users/Alice/secret"),
            ("traversal", "[Description] chapter kind=start id=101 instance=1 event=begin ms=1 length=2 lang=zh-Hans asset=/Game/../secret"),
            ("open-on-start", "[Description] chapter kind=start id=101 instance=1 event=open"),
            ("embedded-on-film", "[Description] chapter kind=bink id=1099 instance=0 event=embedded last=1"),
            ("extra-film-return-stop", "[Description] chapter kind=bink id=1099 instance=0 event=film-return last=1"),
            ("bad-id-zero", "[Description] chapter kind=story id=0 instance=1 event=open"),
            ("bad-ms-order", "[Description] chapter kind=start id=101 instance=1 event=begin ms=17000 length=17000 lang=zh-Hans asset=/Game/A"),
            ("bad-duration-overflow", "[Description] chapter kind=start id=101 instance=99999999999 event=begin ms=1 length=2 lang=zh-Hans asset=/Game/A"),
            ("plain-file-url", "file://alice/private.txt"),
        };
        foreach (var pair in invalid) RejectInvalid(ctx, pair.Label, pair.Line);
        ctx.Observe("rejectedBeforeAnyFile", invalid.Length);
    }

    private static void P02(CaseContext ctx)
    {
        var invalid = new (string Label, string Line)[]
        {
            ("crlf", Records.StoryOpen + "\r\nprivate"),
            ("lf", Records.StoryOpen + "\nprivate"),
            ("cr", Records.StoryOpen + "\rprivate"),
            ("tab", Records.StoryOpen + "\t"),
            ("nul", Records.StoryOpen + "\0"),
            ("u2028", Records.StoryOpen + "\u2028"),
            ("u2029", Records.StoryOpen + "\u2029"),
            ("over-1024", Records.StoryOpen + new string('x', 1025)),
            ("over-1024-valid-prefix", (Records.Begin + new string(' ', 1025)).Substring(0, 1025)),
        };
        foreach (var pair in invalid) RejectInvalid(ctx, pair.Label, pair.Line);
        ctx.Observe("rejectedControlOrOverlong", invalid.Length);
    }

    private static void P03(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        for (int i = 1; i <= 511; i++)
        {
            s.Publish(Records.StoryOpen);
            Check(NarrationFeedback.Enabled, "QUOTA_EARLY_STOP", "第 " + i + " 条后不应停用");
        }
        Equal(s.LogLines().Length, 511, "QUOTA_511_WRITTEN");
        s.Publish(Records.Caption);
        Equal(s.LogLines().Length, 512, "QUOTA_512_EXACT");
        Check(!NarrationFeedback.Enabled, "QUOTA_DEACTIVATES_AT_512");
        Equal(s.MarkerBytes.Length, 1, "QUOTA_NO_EXTRA_ORDINAL");
        int tts = A11yTolk.SnapshotForTests().Length;
        s.ToggleOn();
        Equal(A11yTolk.SnapshotForTests().Length, tts + 1, "QUOTA_REENABLE_REFUSED_WITH_NOTICE");
        Equal(A11yTolk.SnapshotForTests().Last().Text, NarrationFeedback.Ended, "QUOTA_REENABLE_USES_LIMIT_TEXT");
        s.Publish(Records.StoryOpen);
        NarrationFeedback.Record(Records.Begin);
        Equal(s.LogLines().Length, 512, "QUOTA_NO_513TH");
        Equal(s.Logs.Length, 1, "QUOTA_NO_AUTOMATIC_NEW_SESSION");
        Equal(s.MarkerBytes.Length, 1, "QUOTA_MARKER_UNCHANGED_AFTER_REFUSAL");
        ctx.Observe("cap", "512 accepted; 513th refused; marker 1");
    }

    private static void P04(CaseContext ctx)
    {
        var corrupt = ctx.NewFixture("corrupt", initialize: false);
        Directory.CreateDirectory(corrupt.LogDir);
        byte[] bad = { 0, 2, 3 };
        File.WriteAllBytes(Path.Combine(corrupt.LogDir, "chapters.series"), bad);
        corrupt.Initialize();
        Check(!NarrationFeedback.Enabled, "CORRUPT_COUNTER_NOT_ARMED");
        corrupt.ToggleOn();
        Check(!NarrationFeedback.Enabled, "CORRUPT_COUNTER_REFUSES_ENABLE");
        Equal(A11yTolk.SnapshotForTests().Last().Text, NarrationFeedback.Unavailable, "CORRUPT_COUNTER_MESSAGE");
        Check(!WkConfig.Has(NarrationFeedbackSettings.FeedbackKey), "CORRUPT_COUNTER_NOT_PERSISTED_ON");
        Check(File.ReadAllBytes(Path.Combine(corrupt.LogDir, "chapters.series")).SequenceEqual(bad), "CORRUPT_COUNTER_NOT_REWRITTEN");
        Equal(corrupt.Logs.Length, 0, "CORRUPT_COUNTER_NO_LOG");

        var full = ctx.NewFixture("full", initialize: false);
        Directory.CreateDirectory(full.LogDir);
        byte[] thirty = Enumerable.Range(1, 30).Select(i => (byte)i).ToArray();
        File.WriteAllBytes(Path.Combine(full.LogDir, "chapters.series"), thirty);
        full.Initialize();
        full.ToggleOn();
        Check(!NarrationFeedback.Enabled, "FULL_COUNTER_REFUSES_ENABLE");
        Equal(A11yTolk.SnapshotForTests().Last().Text, NarrationFeedback.Unavailable, "FULL_COUNTER_MESSAGE");
        Check(!WkConfig.Has(NarrationFeedbackSettings.FeedbackKey), "FULL_COUNTER_NOT_PERSISTED_ON");
        Check(File.ReadAllBytes(Path.Combine(full.LogDir, "chapters.series")).SequenceEqual(thirty), "FULL_COUNTER_NOT_REWRITTEN");
        Equal(full.Logs.Length, 0, "FULL_COUNTER_NO_LOG");

        var saved = ctx.NewFixture("saved-true-corrupt", initialize: false);
        Directory.CreateDirectory(saved.LogDir);
        File.WriteAllBytes(Path.Combine(saved.LogDir, "chapters.series"), bad);
        WkConfig.SetBool(NarrationFeedbackSettings.FeedbackKey, true);
        saved.Initialize();
        Check(!NarrationFeedback.Enabled, "SAVED_TRUE_CORRUPT_STAYS_OFF");
        saved.Publish(Records.StoryOpen);
        Equal(saved.Logs.Length, 0, "SAVED_TRUE_CORRUPT_NO_SESSION");
        Check(File.ReadAllBytes(Path.Combine(saved.LogDir, "chapters.series")).SequenceEqual(bad), "SAVED_TRUE_CORRUPT_PRESERVED");
        ctx.Observe("marker", "corrupt and 30-byte full both fail closed without rewrite");
    }

    private static void P05(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        for (int i = 1; i <= 30; i++)
        {
            if (i > 1) s.Initialize();
            Check(NarrationFeedback.Enabled, "SESSION_ORDINAL_NOT_RESTORED", "i=" + i);
            s.Publish(Records.Open(400 + i));
            Equal(s.Logs.Length, i, "SESSION_COUNT_INCREMENT");
            Equal(s.MarkerBytes.Length, i, "SESSION_QUOTA_INCREMENT");
        }
        s.Initialize();
        Check(!NarrationFeedback.Enabled, "THIRTY_SESSIONS_BLOCKS_THIRTY_FIRST");
        s.Publish(Records.Open(777));
        Equal(s.Logs.Length, 30, "THIRTY_SESSIONS_NO_EXTRA_LOG");
        Equal(s.MarkerBytes.Length, 30, "THIRTY_SESSIONS_MARKER_INTACT");
        for (int i = 1; i <= 30; i++) Equal((byte)s.MarkerBytes[i - 1], (byte)i, "COUNTER_PREFIX_APPEND_ONLY");
        int tts = A11yTolk.SnapshotForTests().Length;
        s.ToggleOn();
        Equal(A11yTolk.SnapshotForTests().Last().Text, NarrationFeedback.Unavailable, "THIRTY_SESSIONS_ENABLE_REFUSED");
        Check(!NarrationFeedback.Enabled, "THIRTY_SESSIONS_STILL_OFF");
        Equal(s.Logs.Length, 30, "THIRTY_SESSIONS_NO_RETRY_FILE");
        ctx.Observe("sessions", "30 persisted across restarts; 31st stays off");
    }

    private static void P06(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        Equal(s.MarkerBytes.Length, 0, "WRITE_FAIL_PRECONDITION_MARKER");
        using (new DenyWrite(s.LogDir))
        {
            A11yTolk.Speak("模拟口述开始", false);
            s.Publish(Records.Open(701));
            A11yTolk.Speak("模拟口述正常结束", false);
            Check(!NarrationFeedback.Enabled, "WRITE_FAIL_DEACTIVATES");
            Equal(s.Logs.Length, 0, "WRITE_FAIL_NO_PARTIAL_SESSION");
        }
        var spoken = A11yTolk.SnapshotForTests();
        Equal(spoken[^2].Text, "模拟口述开始", "WRITE_FAIL_NARRATION_BEFORE_OK");
        Equal(spoken[^1].Text, "模拟口述正常结束", "WRITE_FAIL_RECORD_DOES_NOT_THROW_INTO_NARRATION");
        Check(!NarrationFeedback.Enabled && s.Logs.Length == 0, "WRITE_FAIL_STAYS_CLOSED");
        int quotaAfterFailure = s.MarkerBytes.Length;
        Check(quotaAfterFailure <= 1, "WRITE_FAIL_COUNTER_AT_MOST_ONE_CONSUMED");
        s.Publish(Records.Close(701));
        s.Initialize();
        Check(NarrationFeedback.Enabled, "WRITE_FAIL_RECOVERS_AFTER_RESTART");
        s.Publish(Records.Open(702));
        Equal(s.Logs.Length, 1, "WRITE_FAIL_RECOVERY_WRITES");
        Equal(s.LogLines().Length, 1, "WRITE_FAIL_RECOVERY_ONE_ROW");
        Check(Path.GetFileName(s.Logs[0]).StartsWith("chapters-0" + (quotaAfterFailure + 1) + "-", StringComparison.Ordinal), "WRITE_FAIL_RECOVERY_NEXT_ORDINAL");
        Equal(s.MarkerBytes.Length, quotaAfterFailure + 1, "WRITE_FAIL_RECOVERY_QUOTA_APPEND");
        ctx.Observe("unwritableDirectory", "publish returned normally; no session file; restart resumes next ordinal");
    }

    private static void P07(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.StoryOpen);
        byte[] good = ReadBytesShared(s.Logs[0]);
        s.Publish("23:59:59.500 [WkAccess] ordinary private log after start");
        Check(!NarrationFeedback.Enabled, "RUNTIME_INVALID_FAILS_CLOSED");
        Check(ReadBytesShared(s.Logs[0]).SequenceEqual(good), "RUNTIME_INVALID_NOT_APPENDED");
        Equal(s.MarkerBytes.Length, 1, "RUNTIME_INVALID_NO_NEW_ORDINAL");
        s.Publish(Records.StoryClose);
        NarrationFeedback.Record(Records.Begin);
        Check(ReadBytesShared(s.Logs[0]).SequenceEqual(good), "RUNTIME_INVALID_NO_RECOVERY_WITHOUT_EXPLICIT_RESTART");
        ctx.Observe("failClosed", "writer closed and bridge detached after invalid runtime line");
    }

    private static void C01(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        Equal(s.Logs.Length, 0, "ACTIVE_EMPTY_PRECONDITION");
        A11yTolk.ClearForTests();
        int enq = FThreading.EnqueuedCount;
        Check(s.PressKey(EKeys.F8), "ACTIVE_EMPTY_F8");
        s.WaitUiEnqueued(enq);
        var spoken = A11yTolk.SnapshotForTests();
        Equal(spoken.Length, 1, "ACTIVE_EMPTY_ONE_NOTICE");
        Has(spoken[0].Text, "没有可导出", "ACTIVE_EMPTY_TEXT");
        Check(!spoken[0].Interrupt, "ACTIVE_EMPTY_NON_INTERRUPTING");
        Check(NarrationFeedback.Enabled, "EMPTY_EXPORT_LEAVES_SWITCH_ON");
        Check(WkConfig.TryGetBool(NarrationFeedbackSettings.FeedbackKey, out bool chosen) && chosen, "EMPTY_EXPORT_LEAVES_CONFIG_ON");
        Equal(s.MarkerBytes.Length, 0, "EMPTY_EXPORT_NO_ORDINAL");
        Equal(s.Logs.Length, 0, "EMPTY_EXPORT_NO_LOG");
        Equal(s.Zips.Length, 0, "EMPTY_EXPORT_NO_ZIP_OR_TEMP");
        ctx.Observe("notice", spoken[0].Text);
    }

    private static void C02(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        foreach (var line in RoundTripRecords) s.Publish(line);
        Equal(s.LogLines().Length, RoundTripRecords.Length, "ROUNDTRIP_PRECONDITION_ROWS");
        string sourcePath = s.Logs[0];
        string sourceName = Path.GetFileName(sourcePath);
        string sourceHash = ShaFile(sourcePath);
        byte[] marker = (byte[])s.MarkerBytes.Clone();
        A11yTolk.ClearForTests();
        s.TriggerF8AndWait();
        var spoken = A11yTolk.SnapshotForTests();
        Equal(spoken.Length, 1, "ROUNDTRIP_ONE_COMPLETION");
        Has(spoken[0].Text, "已导出", "ROUNDTRIP_SUCCESS_TEXT");
        Has(spoken[0].Text, "3 段过场", "ROUNDTRIP_SCENE_COUNT");
        Check(!spoken[0].Interrupt, "ROUNDTRIP_COMPLETION_NON_INTERRUPTING");
        Check(spoken[0].BypassSuppress && spoken[0].BypassBannerHold, "ROUNDTRIP_COMPLETION_EXISTING_EXIT");
        Equal(s.Zips.Length, 1, "ROUNDTRIP_ONE_ZIP");
        string zipPath = s.Zips[0];
        Check(AnyZipNamePattern.IsMatch(Path.GetFileName(zipPath)), "ROUNDTRIP_ZIP_NAME");
        using (var za = ZipFile.OpenRead(zipPath))
        {
            Equal(za.Entries.Count, 1, "ROUNDTRIP_ONE_ENTRY");
            var entry = za.Entries[0];
            Equal(entry.FullName, sourceName, "ROUNDTRIP_ENTRY_BASENAME_ONLY");
            Equal(entry.LastWriteTime.Year, 2000, "ROUNDTRIP_FIXED_YEAR");
            Equal(entry.LastWriteTime.Month, 1, "ROUNDTRIP_FIXED_MONTH");
            Equal(entry.LastWriteTime.Day, 1, "ROUNDTRIP_FIXED_DAY");
            Equal(entry.CompressedLength, entry.Length, "ROUNDTRIP_STORED_STANDARD_ZIP");
        }
        var zip = ReadZip(zipPath);
        string text = TextOf(zip, sourceName);
        var lines = EntriesText(text);
        Equal(lines.Length, RoundTripRecords.Length, "ROUNDTRIP_ALL_ROWS");
        long previous = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            Check(Regex.IsMatch(lines[i].Substring(0, 13), @"\A\d{2}:\d{2}:\d{2}\.\d{3} "), "ROUNDTRIP_RELATIVE_TIME_FORMAT", "row=" + i);
            Equal(lines[i].Substring(13), RoundTripRecords[i], "ROUNDTRIP_BODY_EXACT");
            var tm = TimeSpan.ParseExact(lines[i].Substring(0, 12), @"hh\:mm\:ss\.fff", System.Globalization.CultureInfo.InvariantCulture);
            Check(tm.TotalMilliseconds >= previous, "ROUNDTRIP_RELATIVE_ORDER");
            previous = (long)tm.TotalMilliseconds;
        }
        Check(lines[0].StartsWith("00:00:00.000 ", StringComparison.Ordinal), "ROUNDTRIP_FIRST_REL_ZERO");
        NotHas(text, DateTime.Now.ToString("HH:mm:ss"), "ROUNDTRIP_NO_LOCAL_WALL_TIME");
        Equal(ShaFile(sourcePath), sourceHash, "ROUNDTRIP_SOURCE_UNCHANGED");
        Check(s.MarkerBytes.SequenceEqual(marker), "ROUNDTRIP_QUOTA_UNCHANGED");
        Check(NarrationFeedback.Enabled, "ROUNDTRIP_SWITCH_STILL_ON");
        string zipHash = ShaFile(zipPath);
        A11yTolk.ClearForTests();
        s.TriggerF8AndWait();
        Has(A11yTolk.SnapshotForTests().Single().Text, "没有新增", "ROUNDTRIP_REPEAT_UNCHANGED_TEXT");
        Equal(s.Zips.Length, 1, "ROUNDTRIP_REPEAT_NO_NEW_FILE");
        Equal(ShaFile(zipPath), zipHash, "ROUNDTRIP_REPEAT_BYTES_IDENTICAL");
        Equal(ShaFile(sourcePath), sourceHash, "ROUNDTRIP_REPEAT_SOURCE_UNCHANGED");
        Check(NarrationFeedback.Enabled, "ROUNDTRIP_REPEAT_SWITCH_ON");
        ctx.Observe("zip", Path.GetFileName(zipPath));
        ctx.Observe("rows", lines.Length);
        ctx.Observe("scenes", 3);
        ctx.Observe("repeat", "unchanged, same single file and SHA-256");
    }

    private static void C03(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.Open(301));
        s.Publish(Records.Open(302));
        s.ToggleOff();
        int tts = A11yTolk.SnapshotForTests().Length;
        s.TriggerMenuAndWait();
        var spoken = A11yTolk.SnapshotForTests();
        Equal(spoken.Length, tts + 1, "F3_EXPORT_ONE_COMPLETION");
        Has(spoken.Last().Text, "已导出", "F3_EXPORT_SUCCESS");
        Has(spoken.Last().Text, "2 段过场", "F3_EXPORT_SCENES");
        Check(!spoken.Last().Interrupt, "F3_EXPORT_NON_INTERRUPTING");
        Equal(s.Zips.Length, 1, "F3_EXPORT_ONE_ZIP");
        Check(!NarrationFeedback.Enabled, "F3_EXPORT_KEEPS_RECORDING_OFF");
        Check(WkConfig.TryGetBool(NarrationFeedbackSettings.FeedbackKey, out bool chosen) && !chosen, "F3_EXPORT_KEEPS_CONFIG_FALSE");
        s.Publish(Records.Open(303));
        Equal(s.LogLines().Length, 2, "F3_EXPORT_DID_NOT_RESUME_WRITER");
        Equal(s.MarkerBytes.Length, 1, "F3_EXPORT_DID_NOT_CHANGE_QUOTA");
        A11yTolk.ClearForTests();
        s.TriggerF8AndWait();
        Has(A11yTolk.SnapshotForTests().Single().Text, "没有新增", "F8_AND_F3_SHARE_SAME_EXPORT");
        Equal(s.Zips.Length, 1, "F3_THEN_F8_ONE_ZIP");
        Check(!NarrationFeedback.Enabled, "F8_EXPORT_AFTER_DISABLED_STILL_OFF");
        ctx.Observe("sharedAction", "F3 item and F8 both export; switch stayed off");
    }

    private static void C04(CaseContext ctx)
    {
        var s = ctx.NewFixture("unwired-old", initialize: false);
        Directory.CreateDirectory(s.LogDir);
        string name = SessionName(1, 'a');
        string path = Path.Combine(s.LogDir, name);
        File.WriteAllText(path, "23:59:59.500 " + Records.StoryOpen + "\r\n", Utf8);
        string hash = ShaFile(path);
        s.Initialize();
        Check(!NarrationFeedback.Enabled && !File.Exists(Path.Combine(s.LogDir, "chapters.series")), "PREEXISTING_LOGS_DO_NOT_ENABLE");
        int enq = FThreading.EnqueuedCount;
        s.ExportDef.RunAction?.Invoke();
        s.WaitUiEnqueued(enq);
        Has(A11yTolk.SnapshotForTests().Last().Text, "已导出", "PREEXISTING_LOGS_EXPORT_OK");
        Equal(s.Zips.Length, 1, "PREEXISTING_LOGS_ONE_ZIP");
        Check(ReadZip(s.Zips[0]).ContainsKey(name), "PREEXISTING_OLD_RECORD_PACKAGED");
        Check(!NarrationFeedback.Enabled && !File.Exists(Path.Combine(s.LogDir, "chapters.series")), "EXPORT_OLD_LOGS_NEVER_ENROLLS");
        Check(!WkConfig.Has(NarrationFeedbackSettings.FeedbackKey), "EXPORT_OLD_LOGS_NO_CONFIG_KEY");
        Equal(ShaFile(path), hash, "EXPORT_OLD_LOGS_SOURCE_UNCHANGED");
        Equal(s.Logs.Length, 1, "EXPORT_OLD_LOGS_NO_NEW_CAPTURE");
        ctx.Observe("oldLogsExport", "existing whitelisted log packaged with default-off and no marker");
    }

    private static void C05(CaseContext ctx)
    {
        string logs = Path.Combine(NewSub(ctx, "logs"), "");
        string desk = NewSub(ctx, "desk");
        string valid = SessionName(1, 'a');
        File.WriteAllText(Path.Combine(logs, valid), "10:00:00.000 " + Records.StoryOpen + "\r\n", Utf8);
        foreach (var decoy in new[]
                 {
                     "chapters-secret.log", "chapters-00-" + Hex32('b') + ".log", "chapters-31-" + Hex32('b') + ".log",
                     "chapters-01-" + Hex32('b').ToUpperInvariant() + ".log", "chapters-01-" + Hex32('b') + ".log.old",
                     "chapters-01-short.log", "WkAccess.log", "WkConfig.json", "chapters.series", "feedback.invite",
                 })
            File.WriteAllText(Path.Combine(logs, decoy), "10:00:00.000 " + Records.StoryOpen + "\r\n", Utf8);
        Directory.CreateDirectory(Path.Combine(logs, "nested"));
        File.WriteAllText(Path.Combine(logs, "nested", SessionName(2, 'c')), "10:00:00.000 " + Records.StoryOpen + "\r\n", Utf8);
        var result = RunArchive(logs, desk);
        Equal(result.Status, "ok", "ARCHIVE_WHITELIST_STATUS");
        Equal(result.Scenes, 1, "ARCHIVE_WHITELIST_ONLY_VALID_SCENES");
        Check(ZipNamePattern.IsMatch(result.FileName), "ARCHIVE_WHITELIST_FIXED_NAME");
        var zip = ReadZip(Path.Combine(desk, result.FileName));
        Equal(zip.Count, 1, "ARCHIVE_WHITELIST_ONE_ENTRY");
        Check(zip.ContainsKey(valid), "ARCHIVE_WHITELIST_VALID_ENTRY_KEPT");
        NotHas(string.Join("\n", zip.Keys), "secret", "ARCHIVE_WHITELIST_SECRET_NAME_ABSENT");
        NotHas(string.Join("\n", zip.Keys), "nested", "ARCHIVE_WHITELIST_NESTED_ABSENT");
        ctx.Observe("archiveEntries", string.Join(",", zip.Keys));
    }

    private static void C06(CaseContext ctx)
    {
        string logs = NewSub(ctx, "logs"), desk = NewSub(ctx, "desk");
        const string open = "[Description] chapter kind=story id=10104101 instance=2 event=open";
        const string trace = "[Description] chapter kind=start id=10104101 instance=2 ";
        const string movie = "[Description] chapter kind=bink id=1099 instance=0 ";
        const string position = " ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene";
        string[] rows =
        {
            "23:59:59.500 " + open,
            "23:59:59.510 " + trace + "event=begin" + position,
            "23:59:59.570 " + trace + "event=caption 口述测试" + position,
            "23:59:59.720 " + trace + "event=gap" + position,
            "23:59:59.725 " + trace + "event=embedded last=458",
            "23:59:59.730 " + trace + "event=film-return" + position,
            "23:59:59.735 " + trace + "event=film-return unavailable asset=",
            "23:59:59.740 " + trace + "event=overlay-LoadingAdaptor last=458",
            "23:59:59.780 " + trace + "event=blocked-SeqMediaPlayer last=-1",
            "23:59:59.820 " + trace + "event=uncover-ChapterMovie" + position,
            "23:59:59.860 " + trace + "event=resume unavailable asset=",
            "23:59:59.930 " + trace.Replace("kind=start", "kind=cut") + "event=skip last=458",
            "23:59:59.950 " + trace + "samples=7 meanUs=101.5 maxUs=1212.0",
            "00:00:00.171 " + open.Replace("open", "close"),
            "00:00:00.300 " + movie + "confirmed source=Ending from=0 to=15.75 asset=/Movies/A.bk2",
            "00:00:00.320 " + movie + "event=film ms=1 length=15750 lang=zh-CN asset=/Movies/A.bk2",
            "00:00:00.340 " + movie + "event=film-end last=13380",
            "00:00:00.360 " + movie.Replace("kind=bink id=1099", "kind=media id=2099") + "confirmed source=ChapterMovie from=0 to=15 asset=/Game/A.A",
            "00:00:00.380 " + trace + "cue=1080 at=1120 result=voice",
            "00:00:00.390 " + trace + "cue=1081 at=1121 result=reader",
            "00:00:00.400 " + trace + "cue=1082 at=1122 result=busy",
            "00:00:00.410 " + trace + "cue=1083 at=1123 result=missed",
            "00:00:00.420 " + trace + "cue=1084 at=1124 result=failed",
        };
        string source = SessionName(1, 'a');
        File.WriteAllText(Path.Combine(logs, source), string.Join("\r\n", rows) + "\r\n", Utf8);
        var result = RunArchive(logs, desk);
        Equal(result.Status, "ok", "MIDNIGHT_EXPORT_OK");
        Equal(result.Scenes, 3, "MIDNIGHT_SCENES");
        string text = TextOf(ReadZip(Path.Combine(desk, result.FileName)), source);
        var lines = EntriesText(text);
        Equal(lines.Length, rows.Length, "MIDNIGHT_ALL_ROWS");
        Check(lines[0].StartsWith("00:00:00.000 ", StringComparison.Ordinal), "MIDNIGHT_FIRST_REL_ZERO");
        Check(lines[13].StartsWith("00:00:00.671 " + open.Replace("open", "close"), StringComparison.Ordinal), "MIDNIGHT_WRAPS_DAY_AND_HIDES_WALL_CLOCK");
        Check(lines[^1].StartsWith("00:00:00.920 ", StringComparison.Ordinal), "MIDNIGHT_LAST_OFFSET_920MS");
        for (int i = 0; i < rows.Length; i++) Equal(lines[i].Substring(13), rows[i].Substring(13), "MIDNIGHT_BODY_EXACT");
        NotHas(text, "23:59:59.500", "MIDNIGHT_NO_LOCAL_WALL_TIME");
        NotHas(text, "00:00:00.171 [", "MIDNIGHT_NO_ABSOLUTE_MIDNIGHT_STAMP");
        ctx.Observe("relativeTimes", "first 0ms; midnight close 671ms; last 920ms; 3 scenes");
    }

    private static void C07(CaseContext ctx)
    {
        string logs = NewSub(ctx, "logs"), desk = NewSub(ctx, "desk");
        string name = SessionName(1, 'd');
        string path = Path.Combine(logs, name);
        byte[] first = Utf8.GetBytes("23:59:59.500 " + Records.StoryOpen + "\r\n");
        byte[] second = Utf8.GetBytes("23:59:59.600 " + Records.Caption + "\r\n");
        int partial = Array.FindIndex(second, b => b >= 128) + 1;
        using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            fs.Write(first, 0, first.Length);
            fs.Write(second, 0, partial);
        }
        var a = RunArchive(logs, desk);
        Equal(a.Status, "ok", "PARTIAL_FIRST_EXPORT_OK");
        Equal(a.Scenes, 1, "PARTIAL_FIRST_SCENES");
        var firstLines = EntriesText(TextOf(ReadZip(Path.Combine(desk, a.FileName)), name));
        Equal(firstLines.Length, 1, "PARTIAL_TRAILING_FRAGMENT_EXCLUDED");
        Equal(firstLines[0].Substring(13), Records.StoryOpen, "PARTIAL_FIRST_BODY");
        using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write)) fs.Write(second, partial, second.Length - partial);
        byte[] frozen = File.ReadAllBytes(path);
        var b = RunArchive(logs, desk);
        Equal(b.Status, "ok", "PARTIAL_COMPLETION_EXPORT_OK");
        Equal(b.Scenes, 1, "PARTIAL_COMPLETION_SCENES");
        Check(a.FileName != b.FileName, "PARTIAL_NEW_BYTES_NEW_PACKAGE");
        var secondLines = EntriesText(TextOf(ReadZip(Path.Combine(desk, b.FileName)), name));
        Equal(secondLines.Length, 2, "PARTIAL_COMPLETED_SECOND_ROW_PACKAGED");
        Equal(secondLines[1].Substring(13), Records.Caption, "PARTIAL_COMPLETED_BODY");
        Check(File.ReadAllBytes(path).SequenceEqual(frozen), "PARTIAL_SOURCE_PRESERVED");
        Equal(Directory.GetFiles(desk).Length, 2, "PARTIAL_TWO_IMMUTABLE_PACKAGES");
        ctx.Observe("completeOnly", "first export 1 row; after completing UTF-8 char second export 2 rows; both zips retained");
    }

    private static void BadArchive(CaseContext ctx, string label, Action<string, string> setup, string token)
    {
        string logs = NewSub(ctx, "bad-" + label + "-logs"), desk = NewSub(ctx, "bad-" + label + "-desk");
        setup(logs, desk);
        var result = RunArchive(logs, desk);
        if (result.Status != "failed") throw new CaseFailure(token, token + "：" + label + " 实际 " + result.Status);
        Equal(Directory.GetFiles(desk).Length, 0, "BAD_ARCHIVE_NO_OUTPUT_OR_TEMP");
    }

    private static void C08(CaseContext ctx)
    {
        const string open = "[Description] chapter kind=story id=10104101 instance=2 event=open";
        const string trace = "[Description] chapter kind=start id=10104101 instance=2 ";
        const string movie = "[Description] chapter kind=bink id=1099 instance=0 ";
        const string position = " ms=458 length=17000 lang=zh-Hans asset=/Game/00Main/Maps/Test/TestScene.TestScene";
        string good = "23:59:59.500 " + open + "\r\n";
        var invalid = new (string Label, string Body)[]
        {
            ("private", "private"),
            ("caption17", trace + "event=caption 12345678901234567" + position),
            ("unknown", trace + "event=unknown last=45"),
            ("resultPrivate", trace + "cue=1 at=2 result=private"),
            ("extraSecret", trace + "event=begin" + position + " secret"),
            ("openOnStart", trace + "event=open"),
            ("embeddedOnFilm", movie + "event=embedded last=458"),
            ("filmReturnOnFilm", movie + "event=film-return" + position),
            ("embeddedExtra", trace + "event=embedded-extra last=458"),
            ("filmReturnStop", trace + "event=film-return last=458"),
            ("filmReturnUsers", trace + "event=film-return" + position.Replace("/Game/", "/Users/")),
            ("idZero", open.Replace("id=10104101", "id=0")),
            ("idOverflow", open.Replace("id=10104101", "id=9999999999")),
            ("msEqualsLength", trace + "event=begin" + position.Replace("length=17000", "length=458")),
            ("badKind", open.Replace("kind=story", "kind=bad")),
            ("tabTail", trace + "event=gap" + position + "\t"),
            ("fileCaption", trace + "event=caption file://alice" + position),
            ("endingWindowsPath", movie + "confirmed source=Ending from=1 to=2 asset=C:/Users/Bob"),
            ("traversal", trace + "event=begin" + position.Replace("/Game/", "/Game/../")),
            ("usersRoot", trace + "event=begin" + position.Replace("/Game/", "/Users/")),
            ("badLang", trace + "event=begin" + position.Replace("zh-Hans", "private")),
            ("badTime", "25:61:61.000 " + open),
            ("tooShortStamp", "1:02:03.004 " + open),
            ("noSpaceAfterStamp", "23:59:59.500" + open),
            ("noSpaceAt13", "23:59:59.500X" + open),
        };
        int idx = 0;
        foreach (var row in invalid)
        {
            idx++;
            string body = row.Body;
            BadArchive(ctx, "line" + idx, (logs, _) => File.WriteAllText(Path.Combine(logs, SessionName(1)), good + "23:59:59.600 " + body + "\r\n", Utf8), "ARCHIVE_CORRUPT_ACCEPTED");
        }
        BadArchive(ctx, "badutf8", (logs, _) => File.WriteAllBytes(Path.Combine(logs, SessionName(1)), new byte[] { 0xff, 0x0a }), "ARCHIVE_BAD_UTF8_ACCEPTED");
        BadArchive(ctx, "rows513", (logs, _) => File.WriteAllText(Path.Combine(logs, SessionName(1)), string.Concat(Enumerable.Repeat(good, 513)), Utf8), "ARCHIVE_513_ROWS_ACCEPTED");
        BadArchive(ctx, "oversize", (logs, _) => File.WriteAllBytes(Path.Combine(logs, SessionName(1)), new byte[2 * 1024 * 1024 + 1]), "ARCHIVE_OVERSIZE_ACCEPTED");
        ctx.Observe("invalidArchiveSamples", invalid.Length + 3);
    }

    private static void C09(CaseContext ctx)
    {
        string logs = NewSub(ctx, "rows-logs"), desk = NewSub(ctx, "rows-desk");
        string good = "10:00:00.000 " + Records.StoryOpen + "\r\n";
        File.WriteAllText(Path.Combine(logs, SessionName(1)), string.Concat(Enumerable.Repeat(good, 512)), Utf8);
        var r512 = RunArchive(logs, desk);
        Equal(r512.Status, "ok", "ARCHIVE_512_ACCEPTED");
        Equal(r512.Scenes, 1, "ARCHIVE_512_ONE_SCENE");
        Equal(EntriesText(TextOf(ReadZip(Path.Combine(desk, r512.FileName)), SessionName(1))).Length, 512, "ARCHIVE_512_ALL_ROWS");

        string logs30 = NewSub(ctx, "files30-logs"), desk30 = NewSub(ctx, "files30-desk");
        for (int i = 1; i <= 30; i++)
            File.WriteAllText(Path.Combine(logs30, SessionName(i)), "10:00:00.000 " + Records.Open(100 + i) + "\r\n", Utf8);
        var r30 = RunArchive(logs30, desk30);
        Equal(r30.Status, "ok", "ARCHIVE_30_FILES_ACCEPTED");
        Equal(r30.Scenes, 30, "ARCHIVE_30_SCENES");
        Equal(ReadZip(Path.Combine(desk30, r30.FileName)).Count, 30, "ARCHIVE_30_ENTRIES");
        string countBefore = ShaFile(Path.Combine(desk30, r30.FileName));
        // 合法名字的序号只能是 01..30；“第 31 个会话”仍须匹配名字白名单，因此用同一序号另一随机段。
        File.WriteAllText(Path.Combine(logs30, SessionName(30, 'b')), "10:00:00.000 " + Records.Open(131) + "\r\n", Utf8);
        var r31 = RunArchive(logs30, desk30);
        Equal(r31.Status, "failed", "ARCHIVE_31_FILES_REJECTED");
        Equal(Directory.GetFiles(desk30).Length, 1, "ARCHIVE_31_FAILURE_NO_NEW_OUTPUT");
        Equal(ShaFile(Path.Combine(desk30, r30.FileName)), countBefore, "ARCHIVE_31_FAILURE_OLD_PACKAGE_PRESERVED");
        ctx.Observe("acceptedBoundaries", "512 rows and 30 sessions; 513 rows and 31 sessions rejected");
    }

    private static void C10(CaseContext ctx)
    {
        string logs = NewSub(ctx, "logs"), desk = NewSub(ctx, "desk");
        string name = SessionName(1, 'e');
        File.WriteAllText(Path.Combine(logs, name), "10:00:00.000 " + Records.StoryOpen + "\r\n", Utf8);
        Equal(RunArchive("", desk).Status, "failed", "ARCHIVE_EMPTY_SOURCE_REJECTED");
        Equal(RunArchive("relative-logs", desk).Status, "failed", "ARCHIVE_RELATIVE_SOURCE_REJECTED");
        Equal(RunArchive(logs, "relative-desktop").Status, "failed", "ARCHIVE_RELATIVE_DESKTOP_REJECTED");
        Equal(RunArchive(logs, "").Status, "failed", "ARCHIVE_EMPTY_DESKTOP_REJECTED");
        Equal(RunArchive(logs, Path.Combine(ctx.Directory, "desktop-does-not-exist")).Status, "failed", "ARCHIVE_MISSING_DESKTOP_REJECTED");
        Equal(RunArchive(logs, logs).Status, "failed", "ARCHIVE_DESKTOP_SAME_AS_SOURCE_REJECTED");
        Equal(RunArchive(Path.Combine(ctx.Directory, "logs-does-not-exist"), desk).Status, "empty", "ARCHIVE_MISSING_SOURCE_EMPTY");
        Equal(Directory.GetFiles(desk).Length, 0, "ARCHIVE_BAD_DESTINATIONS_NO_FILES");
        ctx.Observe("badDestinations", "never falls back to cwd; never writes into source; missing source => empty");
    }

    private static void CreateJunction(string link, string target)
    {
        var p = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "/d", "/c", "mklink", "/J", link, target },
        }) ?? throw new InvalidOperationException("无法启动 cmd mklink");
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new CaseFailure("JUNCTION_SETUP_FAILED", "mklink /J 失败: " + output);
    }

    private static void C11(CaseContext ctx)
    {
        string target = NewSub(ctx, "target-logs");
        string desk = NewSub(ctx, "real-desk");
        File.WriteAllText(Path.Combine(target, SessionName(1, 'a')), "10:00:00.000 " + Records.StoryOpen + "\r\n", Utf8);
        string logsLink = Path.Combine(ctx.Directory, "logs-link"), deskLink = Path.Combine(ctx.Directory, "desk-link");
        CreateJunction(logsLink, target);
        CreateJunction(deskLink, desk);
        try
        {
            Equal(RunArchive(logsLink, desk).Status, "failed", "ARCHIVE_REPARSE_SOURCE_DIR_REJECTED");
            Equal(Directory.GetFiles(desk).Length, 0, "ARCHIVE_REPARSE_SOURCE_NO_OUTPUT");
            Equal(RunArchive(target, deskLink).Status, "failed", "ARCHIVE_REPARSE_DESKTOP_DIR_REJECTED");
            Equal(Directory.GetFiles(desk).Length, 0, "ARCHIVE_REPARSE_DESKTOP_NO_OUTPUT");
            Equal(Directory.GetFiles(target).Length, 1, "ARCHIVE_REPARSE_TARGET_UNTOUCHED");
        }
        finally
        {
            if (Directory.Exists(logsLink)) Directory.Delete(logsLink, false);
            if (Directory.Exists(deskLink)) Directory.Delete(deskLink, false);
        }
        ctx.Observe("reparse", "source directory junction and desktop junction both rejected, zero output");
    }

    private static void C12(CaseContext ctx)
    {
        string logs = NewSub(ctx, "logs"), desk = NewSub(ctx, "desk");
        string name = SessionName(1, 'a');
        File.WriteAllText(Path.Combine(logs, name), "10:00:00.000 " + Records.StoryOpen + "\r\n", Utf8);
        var first = RunArchive(logs, desk);
        Equal(first.Status, "ok", "DETERMINISTIC_FIRST_OK");
        Check(ZipNamePattern.IsMatch(first.FileName), "DETERMINISTIC_FIXED_NAME");
        string path = Path.Combine(desk, first.FileName);
        byte[] bytes = File.ReadAllBytes(path);
        string hash = Sha(bytes);
        var repeat = RunArchive(logs, desk);
        Equal(repeat.Status, "unchanged", "DETERMINISTIC_REPEAT_UNCHANGED");
        Equal(repeat.FileName, first.FileName, "DETERMINISTIC_REPEAT_SAME_NAME");
        Equal(Directory.GetFiles(desk).Length, 1, "DETERMINISTIC_REPEAT_NO_SECOND_FILE");
        Equal(ShaFile(path), hash, "DETERMINISTIC_REPEAT_SAME_BYTES");
        File.Delete(path);
        var again = RunArchive(logs, desk);
        Check(again.Status == "ok" && again.FileName == first.FileName, "DETERMINISTIC_REEXPORT_SAME_NAME");
        Check(File.ReadAllBytes(path).SequenceEqual(bytes), "DETERMINISTIC_REEXPORT_IDENTICAL_BYTES");
        string tagPart = first.FileName.Substring("WKAccess口述影像日志-20261226-131415-".Length);
        string tag = tagPart.Substring(0, tagPart.Length - 4);
        byte[] damaged = new byte[bytes.Length];
        File.WriteAllBytes(path, damaged);
        var avoid = RunArchive(logs, desk);
        Equal(avoid.Status, "ok", "DAMAGED_SAME_NAME_NEW_PACKAGE");
        string expected = "WKAccess口述影像日志-20261226-131415-001122-" + tag + ".zip";
        Equal(avoid.FileName, expected, "COLLISION_RANDOM_SUFFIX_NO_OVERWRITE");
        Check(File.ReadAllBytes(path).SequenceEqual(damaged), "DAMAGED_OLD_PACKAGE_NOT_OVERWRITTEN");
        Equal(Directory.GetFiles(desk).Length, 2, "COLLISION_TWO_FILES");
        Equal(ReadZip(Path.Combine(desk, avoid.FileName)).Count, 1, "COLLISION_NEW_ARCHIVE_VALID");
        ctx.Observe("stableBytes", hash);
        ctx.Observe("collision", avoid.FileName);
    }

    private static void C13(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.Open(501));
        string sourceHash = ShaFile(s.Logs[0]);
        byte[] marker = (byte[])s.MarkerBytes.Clone();
        A11yTolk.ClearForTests();
        int enq = FThreading.EnqueuedCount;
        using (new DenyWrite(s.Desktop))
        {
            Check(s.PressKey(EKeys.F8), "EXPORT_DENIED_STILL_HAS_KEY");
            s.WaitUiEnqueued(enq);
            Equal(s.Zips.Length, 0, "EXPORT_DENIED_NO_ZIP");
            Equal(Directory.GetFiles(s.Desktop).Length, 0, "EXPORT_DENIED_NO_TEMP");
        }
        var said = A11yTolk.SnapshotForTests();
        Equal(said.Length, 1, "EXPORT_DENIED_ONE_FAILURE_NOTICE");
        Has(said[0].Text, "导出失败", "EXPORT_DENIED_FAILURE_TEXT");
        Has(said[0].Text, "原记录未改动", "EXPORT_DENIED_REASSURES_RECORD");
        Check(!said[0].Interrupt, "EXPORT_DENIED_NON_INTERRUPTING");
        Check(NarrationFeedback.Enabled, "EXPORT_FAILURE_RECORDING_STILL_ON");
        Check(WkConfig.TryGetBool(NarrationFeedbackSettings.FeedbackKey, out bool chosen) && chosen, "EXPORT_FAILURE_CONFIG_STILL_ON");
        Check(s.MarkerBytes.SequenceEqual(marker) && ShaFile(s.Logs[0]) == sourceHash, "EXPORT_FAILURE_RECORDS_UNCHANGED");
        s.Publish(Records.Close(501));
        Equal(s.LogLines().Length, 2, "EXPORT_FAILURE_NARRATION_FEEDBACK_STILL_WRITES");
        A11yTolk.ClearForTests();
        s.TriggerF8AndWait();
        Has(A11yTolk.SnapshotForTests().Single().Text, "已导出", "EXPORT_RECOVERS_AFTER_DESKTOP_WRITABLE");
        Equal(s.Zips.Length, 1, "EXPORT_RECOVERY_ONE_ZIP");
        Equal(EntriesText(TextOf(ReadZip(s.Zips[0]), Path.GetFileName(s.Logs[0]))).Length, 2, "EXPORT_RECOVERY_INCLUDES_LATER_RECORD");
        Check(NarrationFeedback.Enabled, "EXPORT_RECOVERY_STILL_RECORDING");
        ctx.Observe("notice", said[0].Text);
    }

    private static void C14(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.Open(601));
        A11yTolk.ClearForTests();
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        int calls = 0;
        NarrationFeedback.DesktopResolver = () =>
        {
            Interlocked.Increment(ref calls);
            started.Set();
            if (!release.Wait(10000)) throw new TimeoutException("模拟桌面阻塞超时");
            return s.Desktop;
        };
        int enq = FThreading.EnqueuedCount;
        try
        {
            Check(s.PressKey(EKeys.F8), "SINGLE_FIRST_F8_HIT");
            Check(started.Wait(5000), "SINGLE_FIRST_WORKER_STARTED");
            Check(s.PressKey(EKeys.F8), "SINGLE_SECOND_F8_DISPATCHED");
            s.ExportDef.RunAction?.Invoke();
            Equal(Volatile.Read(ref calls), 1, "SINGLE_F3_AND_REPEAT_F8_DO_NOT_START_SECOND_WORK");
            Check(NarrationFeedback.ExportBusy, "SINGLE_BUSY_WHILE_BLOCKED");
            Equal(s.Zips.Length, 0, "SINGLE_NO_ZIP_WHILE_BLOCKED");
        }
        finally { release.Set(); }
        s.WaitUiEnqueued(enq);
        Check(SpinWait.SpinUntil(() => !NarrationFeedback.ExportBusy, 5000), "SINGLE_WORKER_FINISHED");
        Equal(Volatile.Read(ref calls), 1, "SINGLE_RESOLVER_CALLED_ONCE");
        Equal(s.Zips.Length, 1, "SINGLE_ONE_ZIP");
        Equal(A11yTolk.SnapshotForTests().Length, 1, "SINGLE_ONE_COMPLETION_NOTICE");
        Has(A11yTolk.SnapshotForTests()[0].Text, "已导出", "SINGLE_SUCCESS_TEXT");
        Check(NarrationFeedback.Enabled, "SINGLE_RECORDING_STAYS_ON");
        ctx.Observe("sameFrame", "one resolver call, one worker, one zip, one notice for F8+F8+F3");
    }

    private static void C15(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.Open(801));
        A11yTolk.ClearForTests();
        int enq = FThreading.EnqueuedCount;
        Check(s.PressKey(EKeys.F8), "STALE_UI_F8_HIT");
        Check(SpinWait.SpinUntil(() => FThreading.EnqueuedCount > enq && !NarrationFeedback.ExportBusy, 8000), "STALE_UI_FIRST_WORKER_DONE");
        Check(FThreading.PendingCount >= 1, "STALE_UI_CALLBACK_IS_PENDING");
        Equal(s.Zips.Length, 1, "STALE_UI_FIRST_EXPORT_ALREADY_SAVED");
        s.StopRuntime();
        A11yTolk.ClearForTests();
        s.Initialize();
        Check(NarrationFeedback.Enabled, "STALE_UI_NEW_SESSION_ENABLED");
        s.Publish(Records.Open(802));
        Equal(s.Logs.Length, 2, "STALE_UI_NEW_SESSION_HAS_NEW_RECORD");
        int tts = A11yTolk.SnapshotForTests().Length;
        Equal(tts, 0, "STALE_UI_NO_NOTICE_BEFORE_PUMP");
        FThreading.RunPending();
        Equal(A11yTolk.SnapshotForTests().Length, tts, "STALE_UI_COMPLETION_REPORTED");
        Check(NarrationFeedback.Enabled, "STALE_UI_PUMP_DOES_NOT_DISTURB_NEW_SWITCH");
        s.TriggerF8AndWait();
        Has(A11yTolk.SnapshotForTests().Last().Text, "已导出", "NEW_SESSION_EXPORT_STILL_REPORTS");
        Equal(s.Zips.Length, 2, "NEW_SESSION_EXPORT_ONE_MORE_ZIP");
        ctx.Observe("queuedOldCallback", "pumped after Stop+new Init+new record; zero old success speech; new export works");
    }

    private static void C16(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        s.ToggleOn();
        s.Publish(Records.Open(811));
        using var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        NarrationFeedback.DesktopResolver = () =>
        {
            started.Set();
            release.Wait(10000);
            return s.Desktop;
        };
        int enq = FThreading.EnqueuedCount;
        try
        {
            Check(s.PressKey(EKeys.F8), "INFLIGHT_F8_HIT");
            Check(started.Wait(5000), "INFLIGHT_WORKER_STARTED");
            s.StopRuntime();
            A11yTolk.ClearForTests();
            s.Initialize();
            Check(NarrationFeedback.Enabled, "INFLIGHT_NEW_SESSION_ENABLED");
            s.Publish(Records.Close(811));
            Equal(s.Logs.Length, 2, "INFLIGHT_NEW_SESSION_RECORD_CREATED");
        }
        finally { release.Set(); }
        Check(SpinWait.SpinUntil(() => !NarrationFeedback.ExportBusy, 8000), "INFLIGHT_OLD_WORKER_EXITS");
        Thread.Sleep(100);
        Equal(s.Zips.Length, 0, "STALE_INFLIGHT_STILL_WROTE");
        Equal(FThreading.PendingCount, 0, "STALE_INFLIGHT_SCHEDULED_NOTICE");
        Equal(A11yTolk.SnapshotForTests().Length, 0, "STALE_INFLIGHT_SPOKE");
        Check(NarrationFeedback.Enabled, "STALE_INFLIGHT_NEW_SESSION_UNAFFECTED");
        s.TriggerF8AndWait();
        Has(A11yTolk.SnapshotForTests().Last().Text, "已导出", "POST_INFLIGHT_NEW_EXPORT_OK");
        Equal(s.Zips.Length, 1, "POST_INFLIGHT_ONE_ZIP_FROM_NEW_REQUEST");
        Equal(EntriesText(TextOf(ReadZip(s.Zips[0]), Path.GetFileName(s.Logs[0]))).Length, 1, "POST_INFLIGHT_FIRST_SESSION_INTACT");
        ctx.Observe("inflightUnload", "stale worker released after new Init: no ZIP, no queued notice, no speech; new request works");
    }

    private static void E01(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        var entry = KeyTable.Get(NarrationFeedbackSettings.ExportKeyId);
        Check(entry != null, "KEY_ENTRY_REGISTERED");
        Equal(entry!.Id, NarrationFeedbackSettings.ExportKeyId, "KEY_ID_STABLE");
        Check(entry.Key.Equals(EKeys.F8), "KEY_DEFAULT_F8");
        Check(entry.PlayerEditable, "KEY_PLAYER_EDITABLE");
        Check(!entry.IsHold && entry.FnUp == null, "KEY_NOT_HOLD");
        Check(EqualityComparer<Action>.Default.Equals(entry.Fn, new Action(NarrationFeedback.ExportFromUserAction)), "KEY_FN_SAME_ACTION");
        Check(EqualityComparer<Action>.Default.Equals(entry.Fn, s.ExportDef.RunAction), "F3_ITEM_AND_KEY_SAME_DELEGATE");
        Check(ReferenceEquals(KeyTable.Match(EKeys.F8, false, false, false), entry), "KEY_MATCH_DEFAULT");
        Has(s.FeedbackDef.OnText, "F8键", "DEFAULT_PROMPT_BOUND_KEY");
        Check(!A11yLog.SnapshotForTests().Any(l => l.StartsWith("WARN", StringComparison.Ordinal)), "KEY_TABLE_SELF_CHECK_NO_WARNING");
        ctx.Observe("entry", entry.Name + " / " + KeyTable.Describe(entry));
    }

    private static void E02(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        string id = NarrationFeedbackSettings.ExportKeyId;
        KeyTable.SetKey(id, EKeys.F9, KeyTable.Req.No, KeyTable.Req.No, KeyTable.Req.No);
        var entry = KeyTable.Get(id)!;
        Check(entry.Key.Equals(EKeys.F9), "REBIND_ACTUAL_KEY_CHANGED");
        Check(KeyTable.Match(EKeys.F8, false, false, false) == null, "OLD_F8_UNBOUND");
        Check(ReferenceEquals(KeyTable.Match(EKeys.F9, false, false, false), entry), "NEW_F9_BOUND");
        ((Func<bool>)s.FeedbackDef.ReadBool!).Invoke();
        Has(s.FeedbackDef.OnText, "F9键", "REBIND_PROMPT_USES_ACTUAL_KEY");
        NotHas(s.FeedbackDef.OnText, "F8键", "REBIND_PROMPT_HIDES_OLD_KEY");
        s.ToggleOn();
        var prompt = A11yTolk.SnapshotForTests().Last().Text;
        Has(prompt, "F9键", "REBIND_ENABLE_PROMPT_ACTUAL");
        NotHas(prompt, "F8键", "REBIND_ENABLE_PROMPT_NO_OLD");
        s.Publish(Records.Open(901));
        A11yTolk.ClearForTests();
        int enq = FThreading.EnqueuedCount;
        Check(!s.PressKey(EKeys.F8), "OLD_PHYSICAL_F8_NO_ACTION");
        Equal(FThreading.EnqueuedCount, enq, "OLD_F8_DOES_NOT_EXPORT");
        Equal(s.Zips.Length, 0, "OLD_F8_NO_ZIP");
        Check(s.PressKey(EKeys.F9), "NEW_F9_TRIGGERS");
        s.WaitUiEnqueued(enq);
        Has(A11yTolk.SnapshotForTests().Last().Text, "已导出", "NEW_F9_EXPORT_SUCCESS");
        Equal(s.Zips.Length, 1, "NEW_F9_ONE_ZIP");
        Check(WkConfig.TryGetString("key." + id, out string savedName) && savedName == "F9", "REBIND_PERSISTED_ACTUAL_NAME");
        s.StopRuntime();
        A11yTolk.ClearForTests();
        s.Initialize();
        entry = KeyTable.Get(id)!;
        Check(entry.Key.Equals(EKeys.F9), "REBIND_SURVIVES_RESTART");
        Check(KeyTable.Match(EKeys.F8, false, false, false) == null, "OLD_F8_STILL_UNBOUND_AFTER_RESTART");
        Check(NarrationFeedback.Enabled, "REBIND_RESTART_CAPTURE_STILL_ON");
        ((Func<bool>)s.FeedbackDef.ReadBool!).Invoke();
        Has(s.FeedbackDef.OnText, "F9键", "REBIND_RESTART_PROMPT_F9");
        NotHas(s.FeedbackDef.OnText, "F8键", "REBIND_RESTART_PROMPT_NO_F8");
        s.Publish(Records.Open(902));
        enq = FThreading.EnqueuedCount;
        Check(!s.PressKey(EKeys.F8) && FThreading.EnqueuedCount == enq, "OLD_F8_STILL_DEAD_AFTER_RESTART");
        Check(s.PressKey(EKeys.F9), "NEW_F9_WORKS_AFTER_RESTART");
        s.WaitUiEnqueued(enq);
        Equal(s.Zips.Length, 2, "NEW_F9_RESTART_SECOND_ZIP");
        ctx.Observe("rebind", "F8 -> F9; old key inactive immediately and after restart; prompt follows actual key");
    }

    private static void E03(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        string id = NarrationFeedbackSettings.ExportKeyId;
        Check(KeyTable.FirstOverlap(id, EKeys.F8, KeyTable.Req.Any, KeyTable.Req.Any, KeyTable.Req.Any) == null, "DEFAULT_F8_NO_OVERLAP");
        var other = KeyTable.Add("test.other", "模拟已有占用", EKeys.F9, () => { }, playerEditable: true);
        Check(ReferenceEquals(KeyTable.FirstOverlap(id, EKeys.F9, KeyTable.Req.No, KeyTable.Req.No, KeyTable.Req.No), other), "CONFLICT_DETECTED_BY_ACTUAL_TABLE");
        ctx.Observe("conflict", "actual KeyTable.FirstOverlap finds an overlapping F9 entry; KeyCapture uses this exclusion");
    }

    private static void E04(CaseContext ctx)
    {
        var s = ctx.NewFixture("main");
        Equal(s.Group.Name, "字幕与口述", "GROUP_NAME");
        Equal(s.Group.Items.Count, 2, "GROUP_HAS_ONLY_OUR_TWO");
        Equal(s.Group.Items[0].Key, NarrationFeedbackSettings.FeedbackKey, "GROUP_ORDER_FEEDBACK_FIRST");
        Equal(s.Group.Items[1].Key, NarrationFeedbackSettings.ExportKey, "GROUP_ORDER_EXPORT_SECOND");
        var shared = new SettingGroup { Name = "字幕与口述" };
        foreach (var key in new[] { "speech.subtitles", "audio.description", "audio.description.narration", "audio.description.preview" })
            shared.Items.Add(new SettingDef { Key = key, Name = "其他组占位", Kind = SettingKind.Action });
        NarrationFeedbackSettings.Register(shared);
        Equal(shared.Items.Count, 6, "REGISTER_APPENDS_TWO_TO_SHARED_GROUP");
        string[] expected = { "speech.subtitles", "audio.description", "audio.description.narration", "audio.description.preview", "audio.description.feedback", "audio.description.export" };
        for (int i = 0; i < expected.Length; i++) Equal(shared.Items[i].Key, expected[i], "SHARED_ORDER");
        var own = shared.Items[4];
        ExtractedSettingsRegistry.ToggleBool(own);
        Check(NarrationFeedback.Enabled, "REGISTERED_SHARED_ITEM_ACTUALLY_ENABLES");
        NarrationFeedbackSettings.Register(shared);
        Equal(shared.Items.Count, 6, "REGISTER_IDEMPOTENT_NO_DUPLICATES");
        Check(NarrationFeedback.Enabled, "REGISTER_REPEAT_DOES_NOT_RESET_ACTIVE");
        ctx.Observe("sharedOrder", string.Join(",", expected));
    }

    private static (string Id, string Name, Action<CaseContext> Body)[] AllCases() => new (string, string, Action<CaseContext>)[]
    {
        ("A01", "无配置首次默认关闭；反馈不入库，按导出不偷开", A01),
        ("A02", "旧邀请/旧标记不自动加入；显式关闭压过旧邀请", A02),
        ("A03", "F3 主动开启：剧情进度提示、实际绑定提示、无预写文件", A03),
        ("A04", "重启读取明确选择：true 续记新会话，false 保持停写", A04),
        ("A05", "保存过 true 但额度文件缺失：不自动重建或加入", A05),
        ("A06", "关闭立即停写；关闭后 F8 仍只导出旧记录且不偷开", A06),
        ("A07", "同轮暂停后恢复继续原会话，不重复消耗额度", A07),
        ("A08", "Record 入口每次核验授权/存活；新一轮写新会话", A08),
        ("P01", "普通日志、配置/存档、路径/字段夹带逐类拒绝且不创建文件", P01),
        ("P02", "控制字符、换行、超长记录拒绝", P02),
        ("P03", "单会话 512 条上限：512 正好接受，512 后停用并退订", P03),
        ("P04", "额度文件损坏或已满：不开启、不改写、不覆盖", P04),
        ("P05", "跨重启累计 30 个会话额度：只追加字节，31 被拒", P05),
        ("P06", "目录不可写：异常不影响口述调用，重启后恢复", P06),
        ("P07", "已记录后收到非法行：停写退订，旧行保持完整", P07),
        ("C01", "主动开启但无记录：空导出提示且不改开关/无文件", C01),
        ("C02", "真实 Writer 全格式样例：后台导出、标准 ZIP 回读、相对时间、重复不变", C02),
        ("C03", "关闭后由 F3 导出旧记录：与 F8 同实现、不开启记录", C03),
        ("C04", "从未授权的旧日志也可显式导出，导出绝不加入记录", C04),
        ("C05", "导出只收白名单基名顶层文件，排除普通日志/配置/链接名/嵌套", C05),
        ("C06", "完整合法格式、跨午夜相对时间、去本机墙上时刻、正文逐字保留", C06),
        ("C07", "部分写入：只收完整换行前缀；补全后产生新包，旧包不改", C07),
        ("C08", "损坏/非法/超长日志与 513 行、超 2MiB 拒绝且无输出/临时残留", C08),
        ("C09", "导出边界：512 行与 30 会话接受，513 行/31 会话拒绝", C09),
        ("C10", "错误/相对/缺失/同源目标目录：合法拒绝或 empty，不回退当前目录", C10),
        ("C11", "日志目录或桌面目录为目录 junction 时拒绝入包/落盘", C11),
        ("C12", "确定性 ZIP 字节、重复判定未变、同名损坏旧包不覆盖", C12),
        ("C13", "模拟桌面不可写：失败通知不打断口述、不改记录；恢复后可导出", C13),
        ("C14", "同帧重复 F8 与 F3 动作单飞：一 worker、一 ZIP、一提示", C14),
        ("C15", "旧导出完成回调已排队后卸载/新轮：旧成功静音，新轮正常", C15),
        ("C16", "旧导出在途遇卸载/新轮：旧任务不落盘不通知，新轮独立正常", C16),
        ("E01", "默认 F8 走现有可改键表；与 F3 导出是同一委托", E01),
        ("E02", "改键 F8→F9：原键立即和重启后均失效，提示跟实际绑定", E02),
        ("E03", "现有键表冲突检测能发现重绑目标被占用", E03),
        ("E04", "共用字幕与口述组只追加本组两项、顺序正确、重复注册幂等", E04),
    };

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) _out = args[++i];
            else if (args[i] == "--work" && i + 1 < args.Length) _work = args[++i];
            // run.py 可保留 --interval 接口；本工具全部用确定性门闩，不靠延时碰运气。
        }
        if (string.IsNullOrWhiteSpace(_out) || string.IsNullOrWhiteSpace(_work))
        {
            Console.Error.WriteLine("用法: NarrationFeedbackCheck --out <目录> --work <临时目录>");
            return 4;
        }
        _out = Path.GetFullPath(_out);
        _work = Path.GetFullPath(_work);
        Directory.CreateDirectory(_out);
        Directory.CreateDirectory(_work);
        NarrationFeedback.DesktopResolver = () => throw new InvalidOperationException("程序没有注入模拟桌面");
        var doc = new ResultDocument { Timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture) };
        foreach (var c in AllCases())
        {
            var ctx = new CaseContext(Path.Combine(_work, c.Id));
            var result = new CaseResult { Id = c.Id, Name = c.Name };
            var watch = Stopwatch.StartNew();
            string token = "", message = "";
            try { c.Body(ctx); }
            catch (CaseFailure ex) { token = ex.Token; message = ex.Message; }
            catch (Exception ex) { token = "HARNESS_EXCEPTION"; message = ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace; }
            finally
            {
                try { Fixture.ResetGlobal(); }
                catch (Exception ex)
                {
                    if (token == "") { token = "CLEANUP_EXCEPTION"; message = ex.GetType().FullName + ": " + ex.Message; }
                }
            }
            watch.Stop();
            result.DurationMs = watch.ElapsedMilliseconds;
            result.Observations = ctx.Observations;
            if (token == "") result.Status = "pass";
            else { result.Status = "fail"; result.FailureToken = token; result.Message = message; }
            doc.Cases.Add(result);
        }
        doc.Total = doc.Cases.Count;
        doc.Passed = doc.Cases.Count(x => x.Status == "pass");
        doc.Failed = doc.Total - doc.Passed;
        doc.ExitCode = doc.Failed == 0 ? 0 : 3;
        var options = new JsonSerializerOptions
        {
            WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        File.WriteAllText(Path.Combine(_out, "results.json"), JsonSerializer.Serialize(doc, options) + "\n", new UTF8Encoding(false));
        var report = new StringBuilder();
        foreach (var r in doc.Cases)
        {
            report.Append(r.Status == "pass" ? "[PASS] " : "[FAIL] ").Append(r.Id).Append(' ').Append(r.Name).Append(" (").Append(r.DurationMs).AppendLine("ms)");
            if (r.Status != "pass") report.Append("   token=").Append(r.FailureToken).Append(" detail=").AppendLine(r.Message);
            foreach (var o in r.Observations) report.Append("   ").AppendLine(o);
        }
        report.AppendLine("TOTAL=" + doc.Total + " PASSED=" + doc.Passed + " FAILED=" + doc.Failed + " EXIT=" + doc.ExitCode);
        File.WriteAllText(Path.Combine(_out, "results.txt"), report.ToString(), new UTF8Encoding(false));
        Console.WriteLine("TOTAL=" + doc.Total + " PASSED=" + doc.Passed + " FAILED=" + doc.Failed + " EXIT=" + doc.ExitCode);
        return doc.ExitCode;
    }
}
