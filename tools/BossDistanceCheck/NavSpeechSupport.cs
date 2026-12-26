// 仅测试宿主：为真实截取的 NavMenu.SpeakTarget 提供它原本同类里的方位/近距提示/出口方法。
// 不包含被替换的 SpeakTarget 逻辑；方位、血量、距离拼句都由生成文件里的生产原文完成。
using System;
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace WkAccess.BM.Navigation
{
    public static class NavProbeState
    {
        public static double AzimuthDegrees;
        public static int BeepCalls;
        public static double LastBeepAzimuth, LastBeepDistance;
        public static string LastBeepTarget = "";
        public static void Reset()
        {
            AzimuthDegrees = 0;
            BeepCalls = 0;
            LastBeepAzimuth = LastBeepDistance = 0;
            LastBeepTarget = "";
        }
    }

    public static partial class NavMenu
    {
        static double CalcAzimuth(FVector playerPos, float tx, float ty) => NavProbeState.AzimuthDegrees;

        static void PlayNearBeep(FVector targetPos, double az, double dist)
        {
            NavProbeState.BeepCalls++;
            NavProbeState.LastBeepAzimuth = az;
            NavProbeState.LastBeepDistance = dist;
            NavProbeState.LastBeepTarget = targetPos.ToString();
            // 真实 NavMenu.PlayNearBeep 同时投 SpatialBeep.PlayRadar 并登记跟随窗口；这里只记录入口参数，不产生音频。
            SpatialBeep.PlayRadar(az, dist);
        }

        static void Speak(string text, bool interrupt = true)
        {
            try { A11yTolk.Speak(text, interrupt: interrupt); }
            catch (Exception ex) { A11yLog.Error("[NavProbe] " + ex.Message); }
        }

        internal static void ProbeSpeak(NavPoint? target) => SpeakTarget(target);
    }
}
