using System;
using System.Collections.Generic;
using WkAccess.BM.Navigation;

namespace RouteCheck;

internal sealed class ToolException : Exception
{
    public ToolException(string message) : base(message) { }
    public ToolException(string message, Exception inner) : base(message, inner) { }
}

internal enum CheckStatus
{
    Pass,
    Fail,
    Warn,
    NotCovered,
}

internal sealed class CheckRecord
{
    public CheckStatus Status;
    public string Name = "";
    public string Detail = "";
    public bool Known;
}

internal sealed class CheckLog
{
    public readonly List<CheckRecord> Records = new();

    public void Pass(string name, string detail = "")
        => Records.Add(new CheckRecord { Status = CheckStatus.Pass, Name = name, Detail = detail });

    public void Fail(string name, string detail = "", bool known = false)
        => Records.Add(new CheckRecord { Status = CheckStatus.Fail, Name = name, Detail = detail, Known = known });

    public void Warn(string name, string detail = "")
        => Records.Add(new CheckRecord { Status = CheckStatus.Warn, Name = name, Detail = detail });

    public void NotCovered(string name, string detail = "")
        => Records.Add(new CheckRecord { Status = CheckStatus.NotCovered, Name = name, Detail = detail });

    public int PassCount => Count(CheckStatus.Pass);
    public int FailCount => Count(CheckStatus.Fail);
    public int WarnCount => Count(CheckStatus.Warn);
    public int NotCoveredCount => Count(CheckStatus.NotCovered);

    public int KnownFailCount
    {
        get
        {
            int n = 0;
            foreach (var r in Records) if (r.Status == CheckStatus.Fail && r.Known) n++;
            return n;
        }
    }

    public int NewFailCount
    {
        get
        {
            int n = 0;
            foreach (var r in Records) if (r.Status == CheckStatus.Fail && !r.Known) n++;
            return n;
        }
    }

    int Count(CheckStatus status)
    {
        int n = 0;
        foreach (var r in Records) if (r.Status == status) n++;
        return n;
    }
}

internal sealed class RawPoint
{
    public bool HasX, HasY, HasZ;
    public bool XNumber, YNumber, ZNumber;
    public double X, Y, Z;

    // 与正式源码 ParsePathFile 一致：数值经 Num() 取整为 long，再转 float。
    public float ParserX, ParserY, ParserZ;

    public bool AllValid => HasX && HasY && HasZ && XNumber && YNumber && ZNumber;

    public WkAccess.BM.Navigation.FVector ParserVector => new(ParserX, ParserY, ParserZ);

    public override string ToString()
    {
        string F(bool has, bool num, double v)
            => !has ? "缺失" : (!num ? "非数字" : v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        return $"({F(HasX, XNumber, X)}, {F(HasY, YNumber, Y)}, {F(HasZ, ZNumber, Z)})";
    }
}

internal sealed class RawRoute
{
    public int Index;                        // 原始编号，从 1 开始
    public bool IsObject;
    public string Map = "";
    public string Note = "";
    public bool OneWay;
    public RawPoint From = new();
    public RawPoint To = new();
    public bool FromPresent, ToPresent, FromIsObject, ToIsObject;
    public bool MapPresent, MapIsString, MapEmpty;
    public bool NotePresent, NoteIsString;
    public bool OneWayPresent, OneWayIsBool;
    public List<RawPoint>? Points;            // 仅包含正式解析器会收下的对象元素
    public List<RawPoint>? Relays;
    public bool PointsPresent, PointsIsArray, RelaysPresent, RelaysIsArray;

    public bool Loaded;
    public bool LoadableByRule;
    public RouteFollower.CachedPath? LoadedPath;
    public bool KnownSkip;
    public string? KnownSkipId;
    public string SkipReason = "";
    public string DisplayName = "";

    public readonly List<RouteIssue> HardIssues = new();
    public readonly List<string> Warnings = new();
}

internal sealed class RouteIssue
{
    public string Message = "";
    public bool Known;
    public string? KnownId;
}

internal sealed class KnownIssue
{
    public string Id = "";
    public string Type = "";
    public string Map = "";
    public double FromX, FromY, FromZ;
    public double ToX, ToY, ToZ;
    public int PointCount;
    public List<string> NoteContains = new();
}

internal sealed class Analysis
{
    public string DataPath = "";
    public string DataSha256 = "";
    public DateTimeOffset CheckTime;
    public string CheckTimeText = "";
    public string RepoRoot = "";
    public string GitVersion = "";
    public string GitDirty = "";
    public string RouteFollowerPath = "";
    public string MatchingPath = "";
    public string AreasDataPath = "";
    public string BundledPathReaderPath = "";
    public string RouteFollowerSha256 = "";
    public string MatchingSha256 = "";
    public string AreasDataSha256 = "";
    public string BundledPathReaderSha256 = "";
    public string ExtractionManifest = "";

    public readonly List<RawRoute> RawRoutes = new();
    public readonly List<RouteFollower.CachedPath> Loaded = new();
    public readonly Dictionary<RouteFollower.CachedPath, int> LoadedRawIndex = new();
    public readonly List<KnownIssue> KnownIssues = new();
    public readonly CheckLog Log = new();
    public readonly List<string> LegalReturnLines = new();

    public int ForwardTested, ForwardSuccess, ForwardFail, ForwardOther;
    public int ReverseTested, ReverseSuccess, ReverseFail, ReverseOther;
    public int OneWayTotal, OneWayIsolatedForwardOk, OneWayIsolatedReverseBlocked, OneWayFullReverseSafe;
    public int LegalReturnCount;
    public int BoundaryTotal, BoundaryPass;

    public int LoadedPolylineCount => Loaded.FindAll(cp => cp.Points.Count >= 2).Count;
    public int LoadedRelayCount => Loaded.FindAll(cp => cp.Points.Count < 2 && cp.Relays.Count >= 2).Count;
    public int LoadedMixedCount => Loaded.FindAll(cp => cp.Points.Count >= 2 && cp.Relays.Count >= 2).Count;
    public int LoadedOneWayCount => Loaded.FindAll(cp => cp.OneWay).Count;
    public int LoadedBidirectionalCount => Loaded.Count - LoadedOneWayCount;
}

internal sealed class ReportResult
{
    public string Text = "";
    public int ExitCode;
    public string ConsoleSummary = "";
    public int PassCount, FailCount, WarnCount, KnownFailCount, NewFailCount;
}
