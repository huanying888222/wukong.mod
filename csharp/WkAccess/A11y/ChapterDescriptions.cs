using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WkAccess.A11y;

/// <summary>Only verified, player-relative tracks are accepted. Authoring data never enters this catalog.</summary>
internal sealed class ChapterDescriptions
{
    internal sealed class Line
    {
        internal readonly int Start, Latest, Duration;
        internal readonly string Hash, Text;
        internal readonly string? ReaderText;
        internal Line(int start, int latest, int duration, string hash, string text, string? readerText = null)
        {
            Start = start;
            Latest = latest;
            Duration = duration;
            Hash = hash;
            Text = text;
            ReaderText = readerText;
        }
    }

    private readonly Dictionary<(string, int, string, int), List<Line>> _tracks = new();
    private readonly HashSet<(string, int)> _ids = new();
    private readonly string _folder;
    private ChapterDescriptions(string folder) => _folder = folder;
    internal bool Available => _tracks.Count != 0;
    internal bool Contains(string kind, int id) => _ids.Contains((kind, id));

    internal static ChapterDescriptions Load(string folder) => Load(folder,out _,out _,null);

    internal static ChapterDescriptions Load(string folder, out ChapterGaps? gaps, out ChapterGaps? edges,
                                              Action<string,Exception>? report)
    {
        ChapterDescriptions catalog;
        try { catalog=LoadFixed(folder); }
        catch (Exception ex) when (report!=null)
        {
            report("catalog",ex);
            catalog=new ChapterDescriptions(folder);
        }
        ChapterGaps? Optional(bool boundary,ChapterGaps? prior)
        {
            try
            {
                var table=ChapterGaps.Load(folder,boundary);
                table.CheckAgainst(prior,catalog);
                return table;
            }
            catch (Exception ex) when (report!=null || ex is InvalidDataException)
            {
                report?.Invoke(boundary ? "edges" : "gaps",ex);
                return null;
            }
        }
        gaps=Optional(false,null);
        edges=Optional(true,gaps);
        if (catalog._tracks.Keys.Any(k => k.Item1=="bink" &&
            k.Item3.StartsWith("/Movies/ChapterEnd/",StringComparison.Ordinal)))
            catalog.BindFilms(gaps,edges,report);
        return catalog;
    }

    private static ChapterDescriptions LoadFixed(string folder)
    {
        var catalog = new ChapterDescriptions(folder);
        var file = new FileInfo(Path.Combine(folder, "chapters.tsv"));
        if (!file.Exists) return catalog;
        if (file.Length > 1024 * 1024) throw new InvalidDataException("Oversized chapter catalog");
        var rows = File.ReadAllLines(file.FullName);
        if (rows.Length < 2 || rows.Length > 4097 || rows[0] != "WKAD3\t21393610\tzh-Hans")
            throw new InvalidDataException("Unsupported chapter catalog");
        foreach (var row in rows.Skip(1))
        {
            var r = row.Split('\t');
            if (r.Length != 9 || !(r[0] is "start" or "cut" or "bink" or "media") ||
                !int.TryParse(r[1], out int id) || id <= 0 ||
                !Regex.IsMatch(r[2], @"^/[\w/.-]{1,512}\z") || r[2].Contains("..") ||
                !int.TryParse(r[3], out int length) || length <= 0 ||
                !int.TryParse(r[4], out int start) || start < 0 ||
                !int.TryParse(r[5], out int latest) || latest < start || latest - start > 600 ||
                !int.TryParse(r[6], out int duration) || duration <= 0 || duration > 20000 ||
                latest > length - duration || !Regex.IsMatch(r[7], @"^[a-f0-9]{64}\z"))
                throw new InvalidDataException("Invalid chapter cue");
            DescriptionBank.CheckText(r[8]);
            var key = (r[0], id, r[2], length);
            if (!catalog._tracks.TryGetValue(key, out var lines))
            {
                catalog._tracks.Add(key, lines = new List<Line>());
                catalog._ids.Add((r[0], id));
            }
            if (lines.Count != 0 && lines.Last().Latest + lines.Last().Duration > start)
                throw new InvalidDataException("Overlapping chapter windows");
            lines.Add(new Line(start, latest, duration, r[7], r[8]));
        }
        return catalog;
    }

    private readonly HashSet<string> _linked = new();
    internal bool IsLinked(string hash) => _linked.Contains(hash);
    private readonly Dictionary<int, int[]> _parents = new();
    internal bool Accepts(string kind, int id, string asset) =>
        _tracks.Keys.Any(k => k.Item2 == id && k.Item1 == kind && k.Item3 == asset);
    internal int[] Parents(int id) => _parents.TryGetValue(id, out var list) ? list : Array.Empty<int>();

    // Both native players can present the same cut. Resolve the exact asset first.
    // Linked lines share their recording and event with the parent, including reader edits.
    private void BindFilms(ChapterGaps? gaps,ChapterGaps? edges,Action<string,Exception>? report)
    {
        using var stream = typeof(ChapterDescriptions).Assembly.GetManifestResourceStream("WKAD.Films")
            ?? throw new InvalidDataException("Missing film map");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is string row)
        {
            var r = row.Split('	');
            int id = int.Parse(r[0]), length = int.Parse(r[3]);
            int[] owners = r[4].Length == 0 ? Array.Empty<int>() : r[4].Split(',').Select(int.Parse).ToArray();
            var key = ("bink", id, r[1], length);
            if (!_tracks.TryGetValue(key, out var lines)) lines = new List<Line>();
            foreach (var link in r.Skip(5))
            {
                var fields = link.Split(',');
                var src=gaps?.FindRecording(owners,fields[2]) ?? edges?.FindRecording(owners,fields[2]);
                if (src==null) continue;
                int start = int.Parse(fields[0]), latest = int.Parse(fields[1]), duration = src.Duration;
                if (start < 0 || latest < start || latest - start > 600 || duration <= 0 ||
                    duration > 20000 || latest > length - duration ||
                    lines.Any(x=>start<x.Latest+x.Duration && latest+duration>x.Start) || !_linked.Add(src.Hash))
                {
                    report?.Invoke("film-link",new InvalidDataException("Invalid film link "+id));
                    continue;
                }
                lines.Add(new Line(start,latest,duration,src.Hash,src.Text,src.ReaderText));
            }
            if (lines.Count == 0) continue;
            lines.Sort((a,b) => a.Start.CompareTo(b.Start));
            for (int i = 1; i < lines.Count; ++i)
                if (lines[i-1].Latest + lines[i-1].Duration > lines[i].Start)
                    throw new InvalidDataException("Overlapping film links");
            _tracks[key] = lines;
            _tracks.Add(("media", id, r[2], length), lines);
            _ids.Add(("bink", id));
            _ids.Add(("media", id));
            _parents.Add(id, owners);
        }
        BindFilmEdits();
    }

    // Each Bink edit has its own reviewed list. Never inherit a new or retimed
    // cue just because two cuts have the same running time or movie ID.
    private void BindFilmEdits()
    {
        using var stream = typeof(ChapterDescriptions).Assembly.GetManifestResourceStream("WKAD.FilmEdits");
        if (stream == null) return;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is string row)
        {
            var r = row.Split('\t');
            int id = int.Parse(r[0]), length = int.Parse(r[3]);
            if (!_tracks.TryGetValue(("bink", id, r[1], length), out var source)) continue;
            var approved = new HashSet<string>(r.Skip(4), StringComparer.Ordinal);
            var lines = source.Where(x => approved.Contains(
                FormattableString.Invariant($"{x.Start},{x.Latest},{x.Duration},{x.Hash}"))).ToList();
            var key = ("bink", id, r[2], length);
            if (lines.Count != 0 && !_tracks.ContainsKey(key)) _tracks.Add(key, lines);
        }
    }

    internal Playback? Match(string kind, int id, string asset, int length) =>
        _tracks.TryGetValue((kind, id, asset, length), out var lines) ? new Playback(_folder, lines) : null;

    // The game thread owns the cursor. Workers receive a path and an immutable line only.
    internal sealed class Playback
    {
        readonly string _folder;
        readonly List<Line> _lines;
        readonly Dictionary<int, Task<DescriptionBank.Cue>> _audio = new();
        readonly CancellationTokenSource _stop = new();
        internal void Retire()
        {
            _stop.Cancel();
            _audio.Clear();
            _stop.Dispose();
        }
        internal int Index { get; private set; }
        internal int Buffered => _audio.Count;
        internal bool Finished => Index == _lines.Count;
        internal Line Current => _lines[Index];
        internal int StartAt(int index) => _lines[index].Start;
        internal Playback(string folder, List<Line> lines) { _folder = folder; _lines = lines; }

        internal void Advance()
        {
            if (Finished) return;
            _audio.Remove(Index++);
        }

        internal void Prepare(int position)
        {
            while (!Finished && Current.Latest < position) Advance();
            for (int i = Index; i < _lines.Count && i < Index + 2; i++)
            {
                if (_audio.ContainsKey(i)) continue;
                var line = _lines[i];
                var folder = _folder;
                var task = Task.Run(() => Decode(folder, line), _stop.Token);
                // A seek may discard even a failed read before the next dispatch.
                task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                _audio.Add(i, task);
            }
        }

        static DescriptionBank.Cue Decode(string folder, Line line)
        {
            long bytes = 0;
            var audio = DescriptionBank.ReadAudio(folder, line.Hash, ref bytes);
            if (audio.Duration != line.Duration) throw new InvalidDataException("Chapter duration mismatch");
            return new DescriptionBank.Cue("chapter", line.Start, line.Latest + line.Duration,
                line.Duration, audio.Clip, line.Text, line.Hash);
        }

        internal Task<DescriptionBank.Cue> Pending => _audio[Index];
    }
}
