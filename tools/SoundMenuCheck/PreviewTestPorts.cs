namespace WkAccess.BM.UI
{
    internal static class AudioDescriptionHandler
    {
        internal static void StopPreview() { }
        internal static int Resumes;
        internal static void ResumeDescription() { if (!A11yTolk.Suppressed) Resumes++; }
    }
}
namespace WkAccess.A11yMod
{
    internal static class NarrationSettings { internal const string PreviewKey = "audio.description.preview"; }
}
