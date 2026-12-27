namespace WkAccess.A11y;

// 记录真正送往声道的文件与增益。真实 WAV 解码和混音由 SoundMenuCheck 测试。
internal enum AudioLane { EnemyHealth, Preview }
internal static class NarrationAudio
{
    internal sealed class Clip(string file)
    {
        internal sealed record Cursor(string File, float Gain);
        internal static Clip Load(string path) => new Clip(System.IO.Path.GetFileName(path));
        internal Clip ForMix() => this;
        internal Cursor Player(float gain) => new Cursor(file, gain);
    }
}
internal static class ResidentAudio
{
    internal static readonly List<NarrationAudio.Clip.Cursor> Clips = new();
    internal static void Clear(AudioLane lane) { }
    internal static void ClearIf(AudioLane lane, NarrationAudio.Clip.Cursor? voice) { }
    internal static bool Submit(AudioLane lane, NarrationAudio.Clip.Cursor voice)
    {
        if (lane == AudioLane.EnemyHealth) Clips.Add(voice);
        return true;
    }
}
