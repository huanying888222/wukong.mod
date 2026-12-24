namespace WkAccess.RouteFollowCheck
{
    public sealed class RunOptions
    {
        public List<string> Cases { get; } = new();
        public List<string> Groups { get; } = new();
        public bool ListOnly { get; set; }
        public bool Help { get; set; }
        public bool KeepTemp { get; set; }
        public string? Timestamp { get; set; }
        public string? OutDir { get; set; }
        public int TimeoutMs { get; set; } = 120000;
        public string? ChildCase { get; set; }
        public string? DataRoot { get; set; }
        public string? ResultPath { get; set; }
    }
}
