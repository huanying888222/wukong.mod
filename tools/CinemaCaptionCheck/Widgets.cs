// Test-only stand-ins for the native subtitle widgets. The real SubtitleSpeaker is
// linked unchanged and Harmony patches these methods in the offline process.

namespace b1
{
    public readonly record struct Srt(int IDX, string Speaker, string Content, int StartTime = 0, int EndTime = 1000);
}

namespace B1UI.GSUI
{
    class GSUIPage
    {
        private readonly UWidget root = new();
        public UWidget GetRootUserWidget() => root;
        public bool Active = true;
        public bool IsActiveShowing() => Active;
    }

    class UIStory : GSUIPage
    {
        private readonly VISubfixItem SubfixItem;
        public UIStory() => SubfixItem = new VISubfixItem(this);
        public VISubfixItem Current => SubfixItem;
        public void Show(Caption line) => ShowOneSubfix(line);
        public void DestroyPage() => OnUIPageDestructImpl();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnUIPageDestructImpl() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ShowOneSubfix(Caption line) => SubfixItem.Show(line.Name, line.Body);
    }

    class Speaker
    {
        private readonly UWidget NameCon = new();
        private readonly UTextBlock TxtName = new();
        public void Update(string name)
        {
            NameCon.Visible = BGW_SettingMgrV2.Names;
            if (NameCon.Visible) TxtName.Value = name.Length == 0 ? "" : name + ":";
        }
    }

    class VISubfixItem : GSUIPage
    {
        private readonly GSUIPage owner;
        private readonly Speaker ExItem = new();
        private readonly UWidget SubfixSizeBox = new();
        private readonly URichTextBlock SubfixTxt = new();
        public Srt PlayingSrt;
        public VISubfixItem(GSUIPage owner) => this.owner = owner;
        public GSUIPage GetOwnerPage() => owner;
        public bool IsSubfixInShowing() => SubfixSizeBox.Visible;
        public void SubfixHiddenForTests() => SubfixSizeBox.Visible = false;
        public void Show(string name, string body)
        {
            SubfixSizeBox.Visible = true;
            SubfixTxt.Value = body;
            ExItem.Update(name);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ShowSubfixSrt(Srt srt, float duration = 0)
        {
            PlayingSrt = srt;
            Show(srt.Speaker, srt.Content);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void CompleteSubfix() => SubfixSizeBox.Visible = false;
    }
}
