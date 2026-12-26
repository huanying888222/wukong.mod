namespace WkAccess.TerrainHintCheck;

internal static class TestCatalog
{
    public static IReadOnlyList<TestCase> All()
    {
        var list = new List<TestCase>();
        list.AddRange(LoaderCases.All());
        list.AddRange(PolicyCases.All());
        list.AddRange(IntegrationCases.All());
        return list;
    }
}
