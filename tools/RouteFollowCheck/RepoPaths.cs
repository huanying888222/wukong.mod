namespace WkAccess.RouteFollowCheck
{
    public static class RepoPaths
    {
        public static string Root { get; private set; } = "";

        public static string FindRoot()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess", "BM", "Navigation", "RouteFollower.cs")))
                    {
                        Root = dir.FullName;
                        return Root;
                    }
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("找不到 E:\\mod 风格的项目根目录（缺少 csharp\\WkAccess\\BM\\Navigation\\RouteFollower.cs）");
        }

        public static string ToolDir => Path.Combine(Root, "tools", "RouteFollowCheck");
        public static string ReportsDir => Path.Combine(ToolDir, "reports");
        public static string ManifestPath => Path.Combine(ToolDir, "Scenarios", "expected-cases.txt");

        public static string Sha256File(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        }

        public static string Sha256Text(string text)
        {
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
    }
}
