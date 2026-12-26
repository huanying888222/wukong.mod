using System.Security.Cryptography;
using System.Text.RegularExpressions;
using NAudio.Wave;

namespace WkAccess.A11y;

/// <summary>Preloaded clips. The private opening trial is isolated from the reviewed bank.</summary>
internal sealed class DescriptionBank
{
    internal const int TrialSequence = 1101011;
    internal const int NextSequence = 1102011;
    internal const int TrialLimit = 90000;
    // P1's next spoken line at 318700 ms minus the last observed first-shot position (83489).
    internal const int NextLimit = 235211;
    internal const string TrialDirectory = "/Game/00Main/Maps/MGD/Sequence/InGameCinematic/";
    internal const string TrialAsset = "/Game/00Main/Maps/MGD/Sequence/InGameCinematic/LS_mgd_start_cpt010_seq010.LS_mgd_start_cpt010_seq010";
    internal const string NextAsset = TrialDirectory + "LS_mgd_start_cpt020_seq010.LS_mgd_start_cpt020_seq010";
    internal const int Clash = 1102021, Shoulder = 1102031, Flight = 1103011;
    internal const int FinaleLength = 677667 - 364033;

    internal sealed class Part
    {
        internal readonly string Key;
        internal readonly int FirstLine, Limit;
        internal readonly List<Cue> Lines = new();
        internal Part(string key, int firstLine, int limit)
        {
            Key = key;
            FirstLine = firstLine;
            Limit = limit;
        }
    }

    internal readonly Part Intro = new("1101011", 1, TrialLimit);
    internal readonly Part Ranks = new("1102011", 19, NextLimit);
    internal readonly Part FirstClash = new("1102021", 31, 27367);
    internal readonly Part SecondClash = new("1102031", 33, 28333);
    // The post-battle edit has no more gameplay gaps. Split players use the same time base.
    internal readonly Part Finale = new("MGD-end", 36, FinaleLength);
    internal List<Cue> Opening => Intro.Lines;
    internal List<Cue> Continuation => Ranks.Lines;
    internal bool FullPrologue => Finale.Lines.Count != 0;
    internal sealed class Cue
    {
        internal readonly string Event, Digest;
        internal readonly int Start, End, Duration;
        internal readonly NarrationAudio.Clip Clip;
        internal readonly string? Text;

        internal Cue(string kind, int start, int end, int duration, NarrationAudio.Clip clip, string? text, string digest)
        {
            Event = kind;
            Digest = digest;
            Start = start;
            End = end;
            Duration = duration;
            Clip = clip;
            Text = text;
        }
    }

    readonly Dictionary<(int, string), List<Cue>> _tracks = new();
    internal bool Available => _tracks.Count != 0;
    internal bool VoiceOnly { get; private set; }
    internal bool Contains(int sequence) => _tracks.Keys.Any(k => k.Item1 == sequence);

    internal Cue? Match(int sequence, string asset, string kind, int position)
    {
        if (!_tracks.TryGetValue((sequence, asset), out var track)) return null;
        return track.Find(c => c.Event == kind && position >= c.Start && position <= c.End - c.Duration);
    }

    internal static void CheckText(string text)
    {
        if (text.Length > 60 || text.Trim() != text || text == "跳过" ||
            !Regex.IsMatch(text, @"[\u3400-\u9fff]") || Regex.IsMatch(text, @"[<>\p{C}\p{Zl}\p{Zp}]"))
            throw new InvalidDataException("Invalid description text");
    }

    internal static (NarrationAudio.Clip Clip, int Duration) ReadAudio(string folder, string hash, ref long bytes)
    {
        if (!Regex.IsMatch(hash, @"^[a-f0-9]{64}\z"))
            throw new InvalidDataException("Invalid description digest");
        string path = Path.Combine(folder, hash + ".wav");
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        bytes += stream.Length;
        if (bytes > 12 * 1024 * 1024 || stream.Length > 20 * 48000 + 4096 ||
            !string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                           hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Description size or digest mismatch");
        stream.Position = 0;
        using var wav = new WaveFileReader(stream);
        var format = wav.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.Channels != 1 ||
            format.BitsPerSample != 16 || format.SampleRate != 24000 || format.BlockAlign != 2 ||
            wav.Length <= 0 || wav.Length % 2 != 0 || wav.Length > 20 * 48000)
            throw new InvalidDataException("Expected short mono PCM16 at 24 kHz");
        return (NarrationAudio.Clip.LoadNarration(path), (int)((wav.Length + 47) / 48));
    }

    // A user-initiated sample never joins the automatic scene lookup.
    internal static Cue? LoadPreview(string folder)
    {
        var file = new FileInfo(Path.Combine(folder, "preview.tsv"));
        if (!file.Exists) return null;
        if (file.Length > 1024) throw new InvalidDataException("Oversized preview");
        var lines = File.ReadAllLines(file.FullName);
        if (lines.Length != 2 || lines[0] != "WKAD-PREVIEW1\t21393610\tzh-Hans")
            throw new InvalidDataException("Unsupported preview");
        var row = lines[1].Split('\t');
        if (row.Length != 2) throw new InvalidDataException("Invalid preview");
        CheckText(row[1]);
        long bytes = 0;
        var audio = ReadAudio(folder, row[0], ref bytes);
        return new Cue("preview", 0, audio.Duration, audio.Duration, audio.Clip, row[1], row[0]);
    }

    internal static DescriptionBank Load(string folder)
    {
        var bank = new DescriptionBank();
        var index = new FileInfo(Path.Combine(folder, "index.tsv"));
        bank.LoadOpening(folder);
        if (!index.Exists) return bank;
        if (index.Length > 256 * 1024) throw new InvalidDataException("Oversized description index");
        var lines = File.ReadAllLines(index.FullName);
        bank.VoiceOnly = lines.Length > 0 && lines[0] == "WKAD1\t21393610\tzh-Hans";
        if (lines.Length < 2 || lines.Length > 513 || (!bank.VoiceOnly && lines[0] != "WKAD2\t21393610\tzh-Hans"))
            throw new InvalidDataException("Unsupported description index");

        var clips = new Dictionary<string, (NarrationAudio.Clip Clip, int Duration)>();
        long bytes = 0;
        foreach (string line in lines.Skip(1))
        {
            var row = line.Split('\t');
            if (row.Length != (bank.VoiceOnly ? 6 : 7) || !int.TryParse(row[0], out int seq) || seq <= 0 ||
                !Regex.IsMatch(row[1], @"^/[\w/.-]+\z") || (row[2] != "start" && row[2] != "gap") ||
                !int.TryParse(row[3], out int start) || !int.TryParse(row[4], out int end) ||
                start < 0 || end <= start)
                throw new InvalidDataException("Invalid description cue");
            if (!bank.VoiceOnly) CheckText(row[6]);

            var key = (seq, row[1]);
            if (!bank._tracks.TryGetValue(key, out var track))
                bank._tracks.Add(key, track = new List<Cue>());
            if (track.Any(c => start < c.End && end > c.Start))
                throw new InvalidDataException("Overlapping description cues");

            if (!clips.TryGetValue(row[5], out var audio))
            {
                audio = ReadAudio(folder, row[5], ref bytes);
                clips.Add(row[5], audio);
            }
            if (audio.Duration > end - start) throw new InvalidDataException("Description exceeds gap");
            var cue = new Cue(row[2], start, end, audio.Duration, audio.Clip, bank.VoiceOnly ? null : row[6], row[5]);
            track.Add(cue);
        }
        return bank;
    }

    // WKAD2 has no timed trigger. The private trial versions have fixed scopes and row counts.
    private void LoadOpening(string folder)
    {
        var file = new FileInfo(Path.Combine(folder, "prologue-trial.tsv"));
        if (!file.Exists) return;
        if (file.Length > 16384) throw new InvalidDataException("Oversized opening trial");
        var lines = File.ReadAllLines(file.FullName);
        var header = $"21393610\tzh-Hans\t{TrialSequence}\t0\t{TrialAsset}";
        bool two = lines.Length == 33 && lines[0] == $"WKAD-TRIAL2\t{header}\t{NextSequence}\t1";
        bool full = lines.Length == 77 &&
            lines[0] == $"WKAD-TRIAL3\t{header}\t{NextSequence}\t1\t{Clash}\t{Shoulder}\tMGD-end";
        if (!full && !two && (lines.Length < 2 || lines.Length > 21 || lines[0] != $"WKAD-TRIAL1\t{header}"))
            throw new InvalidDataException("Unexpected opening trial");
        int column = two || full ? 1 : 0;
        long bytes = 0;
        for (int i = 1; i < lines.Length; i++)
        {
            var row = lines[i].Split('\t');
            var part = full && i >= Finale.FirstLine ? Finale :
                       full && i >= SecondClash.FirstLine ? SecondClash :
                       full && i >= FirstClash.FirstLine ? FirstClash :
                       column == 1 && i >= Ranks.FirstLine ? Ranks : Intro;
            var track = part.Lines;
            int limit = part.Limit;
            if (row.Length != column + 3 ||
                (column == 1 && row[0] != part.Key) ||
                !int.TryParse(row[column], out int start) || start < 0 || start >= limit ||
                (track.Count != 0 && start < track[track.Count - 1].End))
                throw new InvalidDataException("Invalid opening trial position");
            CheckText(row[column + 2]);
            var audio = ReadAudio(folder, row[column + 1], ref bytes);
            if (start + audio.Duration > limit) throw new InvalidDataException("Trial exceeds its shot");
            track.Add(new Cue("trial", start, start + audio.Duration, audio.Duration, audio.Clip, row[column + 2], row[column + 1]));
        }
    }
}
