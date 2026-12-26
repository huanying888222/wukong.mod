using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CultureInfo = System.Globalization.CultureInfo;

namespace WkAccess.BM.UI;

// 只由玩家主动导出时在一次性后台工作里调用。这里不读取游戏状态、通用日志、
// WkConfig、邀请或调用方给的任意文件；输入只认记录目录顶层的固定格式会话日志。
internal static class NarrationFeedbackArchive
{
    internal const string Prefix = "WKAccess口述影像日志-";
    internal const int MaxSessions = 30;
    internal const int MaxEvents = 512;
    internal const int MaxLineLength = 1024;
    internal const int MaxSessionBytes = 2 * 1024 * 1024;

    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Regex Session = new Regex(
        @"\Achapters-(?:0[1-9]|[12][0-9]|30)-[a-f0-9]{32}\.log\z", RegexOptions.CultureInvariant);
    private static readonly Regex Package = new Regex(
        @"\A" + Prefix + @"[0-9]{8}-[0-9]{6}-(?:[a-f0-9]{6}-)?[A-F0-9]{12}\.zip\z",
        RegexOptions.CultureInvariant);

    // 与协作版 ChapterLogExport 的原允许格式一致。资产只能引用游戏内的
    // /Game 或 /Movies 相对资源名；字幕锚点最多 16 个汉字/数字；行尾禁止夹带。
    private const string Asset = @"(?=.{1,512}\z)/(?:Game|Movies)/(?:[a-zA-Z0-9_\-\u3400-\u9fff]+/)*" +
                                 @"[a-zA-Z0-9_\-\u3400-\u9fff]+(?:\.[a-zA-Z0-9_\-\u3400-\u9fff]+)?";
    private const string Overlay = @"(?:LoadingAdaptor|SeqMediaPlayer|ChapterMovie)";
    private const string Position =
        @"event=(?:begin|film|(?<handoff>film-return)|gap|caption [\u3400-\u9fff0-9]{1,16}|resume|world-resume|seek|landed|dismiss|visible|uncover-" +
        Overlay + @") (?:unavailable asset=(?:" + Asset + @")?|" +
        @"ms=(?<ms>[0-9]{1,10}) length=(?<length>[0-9]{1,10}) lang=(?:zh-Hans|zh-CN|zh-Hans-CN) asset=" + Asset + ")";
    private const string Stop =
        @"event=(?:(?<handoff>embedded)|pause|world-pause|paused|pause-owner|muted|sync|marked|skip|confirm|blackout|death|new-film|film-end|" +
        @"page-end|inactive|left-game|language|seeking|lost-player|changed|failure|reset|end|leave|cut|(?:overlay|blocked)-" +
        Overlay + @") last=(?:-1|[0-9]{1,10})";
    private const string Float = @"-?[0-9]{1,10}(?:[.,][0-9]{1,9})?";
    private const string Film = @"confirmed source=(?:ChapterMovie|Ending) from=" + Float + " to=" + Float + " asset=" + Asset;
    private const string Timing = @"samples=[0-9]{1,10} meanUs=" + Float + " maxUs=" + Float;
    private const string Result = @"cue=[0-9]{1,10} at=[0-9]{1,10} result=(?:voice|reader|busy|missed|failed)";
    private static readonly Regex Record = new Regex(
        @"\A\[Description\] chapter kind=(?<kind>story|start|cut|media|bink) id=(?<id>[1-9][0-9]{0,9}) " +
        @"instance=(?<instance>[0-9]{1,10}) (?:(?<story>event=(?:open|close))|(?<movie>" + Film + @")|" +
        Position + "|" + Stop + "|" + Timing + "|" + Result + @")\z",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>写入前与导出时共用同一份允许格式；任何控制字符、换行或超长行都拒绝。</summary>
    internal static bool IsAllowedRecord(string? line)
    {
        if (string.IsNullOrEmpty(line) || line!.Length > MaxLineLength) return false;
        for (int i = 0; i < line.Length; i++)
            if (char.IsControl(line[i]) || line[i] == '\u2028' || line[i] == '\u2029') return false;
        try
        {
            var m = Record.Match(line);
            if (!m.Success) return false;
            // 正则单独会放过“kind=start + event=open”这类跨字段矛盾；写入前也执行与导出
            // 完全相同的语义校验，不能等打包时才发现已落盘了不合法行。
            string kind = m.Groups["kind"].Value;
            bool film = kind == "media" || kind == "bink";
            return m.Groups["story"].Success == (kind == "story") &&
                !(m.Groups["movie"].Success && !film) && !(m.Groups["handoff"].Success && film) &&
                int.TryParse(m.Groups["id"].Value, out _) && int.TryParse(m.Groups["instance"].Value, out _) &&
                (!m.Groups["ms"].Success || (int.TryParse(m.Groups["ms"].Value, out var ms) &&
                    int.TryParse(m.Groups["length"].Value, out var length) && ms < length));
        }
        catch (RegexMatchTimeoutException) { return false; }
    }

    internal static (string Status, int Scenes, string FileName) Run(string folder, string desktop)
        => Run(folder, desktop, DateTime.Now, () => Guid.NewGuid());

    // 供离线回放固定命名时刻与临时文件标识；生产入口只走上面的默认时钟。
    internal static (string Status, int Scenes, string FileName) Run(
        string folder, string desktop, DateTime now, Func<Guid> makeGuid)
    {
        try
        {
            if (!LocalPath(folder)) throw new InvalidDataException();
            if (!Directory.Exists(folder)) return ("empty", 0, "");
            var directory = RegularDirectory(folder);
            var files = directory.EnumerateFiles("chapters-*.log", SearchOption.TopDirectoryOnly)
                .Where(f => Session.IsMatch(f.Name)).Take(MaxSessions + 1)
                .OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
            if (files.Length > MaxSessions) throw new InvalidDataException();
            int scenes = 0;
            using (var buffer = new MemoryStream())
            {
                var zip = new StoredZip(buffer);
                foreach (var file in files)
                {
                    var snapshot = Snapshot(file, out int count);
                    if (count == 0) continue;
                    // 只用标准库 System.dll 的字节写标准存储式 ZIP，工程不必添加新程序集引用。
                    zip.Add(file.Name, snapshot);
                    scenes += count;
                }
                if (scenes == 0) return ("empty", 0, "");
                var output = RegularDirectory(desktop);
                if (output.FullName.Equals(directory.FullName, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                return Save(output, scenes, zip.Finish(), now, makeGuid);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
            ex is InvalidDataException || ex is ArgumentException || ex is NotSupportedException ||
            ex is System.Security.SecurityException || ex is CryptographicException || ex is RegexMatchTimeoutException)
        {
            return ("failed", 0, "");
        }
    }

    private static bool LocalPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
        (Path.DirectorySeparatorChar != '\\' || (path!.Length >= 3 && path[1] == ':' &&
            (path[2] == '\\' || path[2] == '/')));

    private static DirectoryInfo RegularDirectory(string? path)
    {
        if (!LocalPath(path)) throw new InvalidDataException();
        var dir = new DirectoryInfo(path!);
        for (DirectoryInfo? p = dir; p != null; p = p.Parent)
            if (!p.Exists || (p.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException();
        return dir;
    }

    private static byte[] Snapshot(FileInfo file, out int count)
    {
        if ((file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException();
        using (var source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            long end = source.Length;
            if (end > MaxSessionBytes) throw new InvalidDataException();
            var bytes = new byte[(int)end];
            // 固定本次快照长度；AutoFlush 可能正写到 UTF-8 字符或 CRLF 的一半。
            for (int pos = 0; pos < bytes.Length;)
            {
                int n = source.Read(bytes, pos, bytes.Length - pos);
                if (n == 0) throw new EndOfStreamException();
                pos += n;
            }
            int complete = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            using (var reader = new StringReader(Utf8.GetString(bytes, 0, complete)))
            {
                var text = new StringBuilder();
                var scenes = new HashSet<string>(StringComparer.Ordinal);
                int records = 0;
                TimeSpan? start = null;
                while (reader.ReadLine() is string line)
                {
                    if (++records > MaxEvents || line.Length < 14 || line.Length > 1037 ||
                        line[12] != ' ' || !DateTime.TryParseExact(line.Substring(0, 12), "HH:mm:ss.fff",
                            Invariant, DateTimeStyles.None, out var time)) throw new InvalidDataException();
                    var body = line.Substring(13);
                    var m = Record.Match(body);
                    string kind = m.Groups["kind"].Value;
                    bool film = kind == "media" || kind == "bink";
                    if (!m.Success || m.Groups["story"].Success != (kind == "story") ||
                        (m.Groups["movie"].Success && !film) || (m.Groups["handoff"].Success && film) ||
                        !int.TryParse(m.Groups["id"].Value, out _) ||
                        !int.TryParse(m.Groups["instance"].Value, out _) ||
                        (m.Groups["ms"].Success && (!int.TryParse(m.Groups["ms"].Value, out var ms) ||
                            !int.TryParse(m.Groups["length"].Value, out var length) || ms >= length)))
                        throw new InvalidDataException();

                    // 故事边界和它的起始/剪辑位置算同一段；影片确认与播放位置也共用实例。
                    scenes.Add((film ? "film" : "story") + "/" + m.Groups["id"].Value + "/" + m.Groups["instance"].Value);
                    start ??= time.TimeOfDay;
                    var offset = time.TimeOfDay - start.Value;
                    if (offset < TimeSpan.Zero) offset += TimeSpan.FromDays(1);
                    // 去掉本机墙上时刻，只保留相对首条记录的毫秒数；正文逐字保留。
                    text.Append(offset.ToString(@"hh\:mm\:ss\.fff", Invariant)).Append(' ').Append(body).Append('\n');
                }
                count = scenes.Count;
                return Utf8.GetBytes(text.ToString());
            }
        }
    }

    private static (string Status, int Scenes, string FileName) Save(
        DirectoryInfo output, int scenes, byte[] bytes, DateTime now, Func<Guid> makeGuid)
    {
        using (var sha = SHA256.Create())
        {
            string tag = BitConverter.ToString(sha.ComputeHash(bytes), 0, 6).Replace("-", "");
            string suffix = "-" + tag + ".zip";
            foreach (var prior in output.EnumerateFiles(Prefix + "*" + suffix, SearchOption.TopDirectoryOnly))
            {
                if (!Package.IsMatch(prior.Name) || (prior.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    prior.Length != bytes.Length) continue;
                using (var stream = File.OpenRead(prior.FullName))
                {
                    if (stream.Length != bytes.Length) continue;
                    using (var reader = new BinaryReader(stream))
                        if (reader.ReadBytes(bytes.Length).SequenceEqual(bytes)) return ("unchanged", scenes, prior.Name);
                }
            }
            string name = Prefix + now.ToString("yyyyMMdd-HHmmss", Invariant) + suffix;
            string path = Path.Combine(output.FullName, name);
            if (File.Exists(path) || Directory.Exists(path))
            {
                name = Prefix + now.ToString("yyyyMMdd-HHmmss", Invariant) + "-" +
                    makeGuid().ToString("N").Substring(0, 6) + suffix;
                path = Path.Combine(output.FullName, name);
            }
            string temp = Path.Combine(output.FullName, ".wkaccess-" + makeGuid().ToString("N") + ".tmp");
            bool owned = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                File.Move(temp, path);
                owned = false;
            }
            finally { if (owned) File.Delete(temp); }
            return ("ok", scenes, name);
        }
    }

    /// <summary>
    /// 仅本导出器使用的确定性 ZIP 写入器：UTF-8 名称、method 0 (stored)、固定 2000-01-01 00:00
    /// DOS 时间、不写数据描述符/额外字段/注释。输入已是白名单快照；不读取解包文件。
    /// 固定内容 → 固定字节，才能在不覆盖旧包的前提下识别“没有新增”的重复导出。
    /// </summary>
    private sealed class StoredZip
    {
        private sealed class Item
        {
            internal byte[] Name = Array.Empty<byte>();
            internal uint Crc, Size, Offset;
        }

        private readonly MemoryStream _out;
        private readonly List<Item> _items = new List<Item>();
        private static readonly uint[] CrcTable = BuildCrcTable();
        private const ushort DosDate = ((2000 - 1980) << 9) | (1 << 5) | 1;

        internal StoredZip(MemoryStream output) { _out = output; }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        private static uint Crc32(byte[] bytes)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = 0; i < bytes.Length; i++) c = CrcTable[(c ^ bytes[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        private void U16(ushort value)
        {
            _out.WriteByte((byte)value);
            _out.WriteByte((byte)(value >> 8));
        }

        private void U32(uint value)
        {
            _out.WriteByte((byte)value);
            _out.WriteByte((byte)(value >> 8));
            _out.WriteByte((byte)(value >> 16));
            _out.WriteByte((byte)(value >> 24));
        }

        internal void Add(string name, byte[] bytes)
        {
            var item = new Item { Name = Utf8.GetBytes(name), Crc = Crc32(bytes), Size = (uint)bytes.Length };
            if (_out.Position > uint.MaxValue || _items.Count >= ushort.MaxValue) throw new InvalidDataException();
            item.Offset = (uint)_out.Position;
            // local file header
            U32(0x04034B50u); U16(20); U16(0x0800); U16(0); U16(0); U16(DosDate);
            U32(item.Crc); U32(item.Size); U32(item.Size);
            U16((ushort)item.Name.Length); U16(0);
            _out.Write(item.Name, 0, item.Name.Length);
            _out.Write(bytes, 0, bytes.Length);
            _items.Add(item);
        }

        internal byte[] Finish()
        {
            if (_out.Position > uint.MaxValue) throw new InvalidDataException();
            uint centralStart = (uint)_out.Position;
            foreach (var item in _items)
            {
                // central directory file header，版本、UTF-8 标志、存储方法及固定时间与本地头一致
                U32(0x02014B50u); U16(20); U16(20); U16(0x0800); U16(0); U16(0); U16(DosDate);
                U32(item.Crc); U32(item.Size); U32(item.Size);
                U16((ushort)item.Name.Length); U16(0); U16(0); U16(0); U16(0);
                U32(0); U32(item.Offset);
                _out.Write(item.Name, 0, item.Name.Length);
            }
            if (_out.Position > uint.MaxValue) throw new InvalidDataException();
            uint centralSize = (uint)_out.Position - centralStart;
            // end of central directory：单卷、无目录注释
            U32(0x06054B50u); U16(0); U16(0); U16((ushort)_items.Count); U16((ushort)_items.Count);
            U32(centralSize); U32(centralStart); U16(0);
            if (_out.Length > uint.MaxValue) throw new InvalidDataException();
            return _out.ToArray();
        }
    }
}
