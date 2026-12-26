namespace WkAccess.A11y;

public static partial class Program
{
    static List<CaseDef> AllCases() => CoreCases().Concat(WiredCases()).ToList();
}
