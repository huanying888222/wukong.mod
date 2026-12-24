namespace WkAccess.RouteFollowCheck
{
    public sealed class PreparedCaseData
    {
        public string DataRoot { get; set; } = "";
        public string PathsJson { get; set; } = "";
        public string NarrowJson { get; set; } = "";
        public string PathsSha256 { get; set; } = "";
        public string NarrowSha256 { get; set; } = "";
        public string Description { get; set; } = "";
    }

    public static class CaseData
    {
        public static PreparedCaseData Write(string caseRoot, CaseDefinition definition)
        {
            var fixture = definition.BuildFixture()
                ?? throw new InvalidOperationException($"场景 {definition.Id} 没有返回输入");
            string dataRoot = Path.Combine(caseRoot, "data");
            string modDir = Path.Combine(dataRoot, "WkAccess");
            Directory.CreateDirectory(modDir);
            string pathsPath = Path.Combine(modDir, "bundled-paths.json");
            string narrowPath = Path.Combine(modDir, "bundled-narrow.json");
            File.WriteAllBytes(pathsPath, fixture.PathsJson);
            File.WriteAllBytes(narrowPath, fixture.NarrowJson);
            var meta = new InputMeta
            {
                CaseId = definition.Id,
                PathsSha256 = RepoPaths.Sha256File(pathsPath),
                NarrowSha256 = RepoPaths.Sha256File(narrowPath),
                OfficialData = definition.UsesOfficialData,
                Description = fixture.Description,
            };
            File.WriteAllText(Path.Combine(dataRoot, "case-input.json"),
                JsonSerializer.Serialize(meta, JsonDefaults.Options), new UTF8Encoding(false));
            return new PreparedCaseData
            {
                DataRoot = dataRoot,
                PathsJson = pathsPath,
                NarrowJson = narrowPath,
                PathsSha256 = meta.PathsSha256,
                NarrowSha256 = meta.NarrowSha256,
                Description = fixture.Description,
            };
        }
    }
}
