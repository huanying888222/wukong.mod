using WkAccess.BM.Navigation;
namespace WkAccess.Integration;

internal static class Catalog
{
    private static readonly Lazy<IReadOnlyDictionary<string,string>> Table = new(Read);
    internal static IReadOnlyDictionary<string,string> Labels => Table.Value;
    static IReadOnlyDictionary<string,string> Read()
    {
        using var stream = typeof(Catalog).Assembly.GetManifestResourceStream("WkAccess.zh-CN.json")
            ?? throw new InvalidDataException("缺少中文资源");
        // Game Mono has no dataContractSerializer configuration section.
        using var reader = new StreamReader(stream, new System.Text.UTF8Encoding(false, true));
        return new AreasData.JsonParser(reader.ReadToEnd()).ParseLabels();
    }
}
