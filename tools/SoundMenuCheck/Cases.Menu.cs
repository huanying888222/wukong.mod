using System.Linq;
using NAudio.Wave;

namespace WkAccess.SoundMenuCheck;

internal static partial class Program
{
    static void MenuAndPreview()
    {
        var w = NewWorld();
        SettingsMenu.Toggle();
        Check("M01a", "F3 真实打开，现有首页格式未改，声音入口仍在第3组", SettingsMenu.IsOpen && A11yTolk.Suppressed && LastTolk().StartsWith("设置菜单，战斗辅助") && SettingsRegistry.Groups[2].Name == "无障碍提示音");
        Press("down"); Press("down");
        Check("M01b", "首页到达无障碍提示音仍按3/3读普通组序号", LastTolk() == "无障碍提示音 3/3");
        Press("enter");
        string first = LastTolk();
        Check("M01c", "首次进入声音树先读第一子组“导航”，并只提示一次V/LT与回车/A用途", first.StartsWith("导航") && first.Contains("按 V 或手柄 LT 试听") && first.Contains("在音量项按回车或手柄 A 听用途说明") && A11yTolk.Calls.Count(x => x.Contains("按 V 或手柄 LT")) == 1);
        Press("enter");
        Check("M01d", "导航首项“声呐导航，开启”，子组内不念盲记序号", LastTolk() == "声呐导航，开启");
        Press("enter");
        Check("M01e", "回车切换原开关：声呐导航：关闭，真实 NavigationBeacon 状态关并落盘", LastTolk() == "声呐导航：关闭" && !NavigationBeacon.IsEnabled && WkConfig.TryGetBool("nav.beacon", out bool saved) && !saved);
        SettingsMenu.PreviewCurrentSound();
        var pv = Preview;
        bool stillOffOk = WkConfig.TryGetBool("nav.beacon", out bool stillOff) && !stillOff;
        Check("M01f", "关闭态主动试听仍响当前声呐音色：只开试听轨，不把开关改回开", WaveOutEvent.Instances.Count == InitialDeviceCount + 1 && pv.IsPlaying && Device.PlayCalls == 1 && !NavigationBeacon.IsEnabled && !SettingsRegistry.ReadBool(w.Def("nav.beacon")) && stillOffOk);
        Press("down");
        Check("M01g", "切到下一项立即收掉上一路押注试听；原开关仍关", LastTolk() == "声呐音色：当前低沉" && !pv.IsPlaying && !NavigationBeacon.IsEnabled);
        Press("up");
        Check("M01h", "回到关闭的开关仍正确读关闭值", LastTolk() == "声呐导航，关闭");
        Press("enter");
        Check("M01i", "再次回车恢复开启并落盘，绝不改试听出口", LastTolk() == "声呐导航：开启" && NavigationBeacon.IsEnabled && WkConfig.TryGetBool("nav.beacon", out bool backOn) && backOn);
        Press("back");
        Check("M01j", "退格逐层回导航组，不重念首次操作提示", LastTolk() == "导航" && A11yTolk.Calls.Count(x => x.Contains("按 V 或手柄 LT")) == 1);
        Press("enter");
        Check("M01k", "同次打开内再次进入不重复提示", LastTolk() == "声呐导航，开启" && A11yTolk.Calls.Count(x => x.Contains("按 V 或手柄 LT")) == 1);
        Press("back"); Press("back");
        Check("M01l", "再退一层回首页无障碍提示音仍开着菜单", SettingsMenu.IsOpen && LastTolk() == "无障碍提示音 3/3");
        Press("back");
        Check("M01m", "根层退格走原关闭播报并解除静音闸", !SettingsMenu.IsOpen && !A11yTolk.Suppressed && LastTolk() == "设置菜单关闭");

        // 音量行回车/手柄A只念用途；左右才调值，边界不绕圈。
        w = NewWorld();
        OpenToSoundRoot(w); Press("enter"); Press("down"); Press("down");
        Check("M02a", "音量行照原格式读当前值：声呐导航音量，100%", LastTolk() == "声呐导航音量，100%");
        string navVolDesc = SoundMenuRuntime.DescriptionFor(w.Def("nav.beaconVolume"));
        int saidBefore = A11yTolk.Calls.Count;
        Press("enter");
        Check("M02b", "音量行按回车只念这一路用途说明，不改数值/不误触发试听", LastTolk() == navVolDesc && navVolDesc.Contains("百分之零到百分之一百") && SettingsRegistry.ReadInt(w.Def("nav.beaconVolume")) == 100 && NavigationBeacon.BeaconVolume == 100 && WaveOutEvent.Instances.Count == InitialDeviceCount && A11yTolk.Calls.Count == saidBefore + 1);
        Press("left");
        Check("M02c", "左键减一档到99%，内存/落盘一致且不影响攻击预警音量80", LastTolk() == "声呐导航音量：99%" && NavigationBeacon.BeaconVolume == 99 && WkConfig.TryGetInt("nav.beaconVolume", 100) == 99 && SpatialBeep.DodgeVolume == 80);
        for (int i = 0; i < 102; i++) Press("left");
        Check("M02d", "连续减到0%后继续按不绕到100%", LastTolk() == "声呐导航音量：0%" && NavigationBeacon.BeaconVolume == 0 && SettingsRegistry.ReadInt(w.Def("nav.beaconVolume")) == 0);
        Press("right");
        Check("M02e", "从0%加一档到1%，只改当前声呐导航音量", LastTolk() == "声呐导航音量：1%" && NavigationBeacon.BeaconVolume == 1 && SpatialBeep.ScanVolumeEnemy == 50 && WaypointSonar.Volume == 100);
        for (int i = 0; i < 105; i++) Press("right");
        Check("M02f", "连续加到100%后继续按不绕到0%", LastTolk() == "声呐导航音量：100%" && NavigationBeacon.BeaconVolume == 100 && SettingsRegistry.ReadInt(w.Def("nav.beaconVolume")) == 100);
        Press("down");
        Check("M02g", "下一行是原声呐响铃间隔，保留旧单位/格式", LastTolk() == "声呐响铃间隔，0.5 秒");
        Press("enter");
        Check("M02h", "间隔不是音量项：回车仍旧只读当前值，不改间隔也不念成音量说明", LastTolk() == "声呐响铃间隔：0.5 秒" && NavigationBeacon.BeaconIntervalMs == 500 && LastTolk() != SoundMenuRuntime.DescriptionFor(w.Def("nav.beaconInterval")));
        Press("back"); Press("back"); Press("back");

        // 返回、换项、关闭、静默让位、卸载复位都只清试听；循环切音色仍保留原有“切完即响”。
        w = NewWorld();
        OpenToSoundRoot(w); Press("enter");
        SettingsMenu.PreviewCurrentSound();
        pv = Preview;
        bool restarted = true;
        for (int i = 0; i < 4; i++)
        {
            var previous = pv.SampleProvider;
            SettingsMenu.PreviewCurrentSound();
            restarted &= pv.IsPlaying && !ReferenceEquals(previous, pv.SampleProvider);
        }
        Check("M03a", "V/直接回调快速连按：仍只有一条试听轨，每次重开当前样本，不叠出第二条/不改开关", PlayingCount == 1 && WaveOutEvent.Instances.Count == InitialDeviceCount + 5 && restarted && Device.PlayCalls == 1 && pv.IsPlaying && NavigationBeacon.IsEnabled);
        Press("down");
        Check("M03b", "移动选中即 Stop 预览，下一行正常朗读音色", !pv.IsPlaying && LastTolk() == "声呐音色：当前低沉");
        string toneDesc = SoundMenuRuntime.DescriptionFor(w.Def("nav.beaconTone"));
        Check("M03c", "音色行也有独立用途说明，非空且未覆盖成音量控制", toneDesc.Contains("只换发声样本") && SettingsRegistry.ReadInt(w.Def("nav.beaconTone")) == 0);
        Press("enter");
        Check("M03d", "旧音色回车行为保留：切到高亢并自动响预览", SpatialBeep.BeaconTone == 1 && pv.IsPlaying && LastTolk() == "高亢" && WkConfig.TryGetInt("nav.beaconTone", 0) == 1);
        Press("left");
        Check("M03e", "音色行按左不调音量，只停止试听并重念当前音色", !pv.IsPlaying && LastTolk() == "声呐音色：当前高亢" && NavigationBeacon.BeaconVolume == 100);
        SettingsMenu.PreviewCurrentSound();
        Press("back");
        Check("M03f", "返回上一级导航组先停预览，再读组名", !pv.IsPlaying && LastTolk() == "导航" && SettingsMenu.IsOpen);
        Press("enter"); Press("down"); Press("enter");
        Check("M03g", "音色可切回低沉", SpatialBeep.BeaconTone == 0 && pv.IsPlaying);
        int resumeBeforeClose = AudioDescriptionHandler.Resumes;
        SettingsMenu.Close();
        Check("ResumeClose", "关闭解除静音后恢复一次口述", AudioDescriptionHandler.Resumes == resumeBeforeClose + 1);
        Check("M03h", "F3/ESC 直接 Close：停止试听、清静音闸并正常关闭播报", !pv.IsPlaying && !SettingsMenu.IsOpen && !A11yTolk.Suppressed && LastTolk() == "设置菜单关闭");

        SettingsMenu.Toggle(); Press("down"); Press("down"); Press("enter");
        Check("M03i", "重新打开后首次进入才再提示一次", A11yTolk.Calls.Count(x => x.Contains("按 V 或手柄 LT")) == 2);
        Press("enter"); SettingsMenu.PreviewCurrentSound();
        Check("M03j", "再次试听响，随后 Stop（卸载/重载路径）只收预览并复位门状态", pv.IsPlaying && SettingsMenu.IsOpen);
        int resumeBeforeStop = AudioDescriptionHandler.Resumes;
        SettingsMenu.Stop();
        Check("ResumeStop", "卸载不恢复口述", AudioDescriptionHandler.Resumes == resumeBeforeStop);
        Check("M03k", "SettingsMenu.Stop 停试听、关闭菜单并解除静音闸", !pv.IsPlaying && !SettingsMenu.IsOpen && !A11yTolk.Suppressed);

        SettingsMenu.Toggle(); Press("down"); Press("down"); Press("enter"); Press("enter"); SettingsMenu.PreviewCurrentSound();
        Check("M03l", "HandOff 前又在试听", pv.IsPlaying && SettingsMenu.IsOpen);
        int resumeBeforeHandOff = AudioDescriptionHandler.Resumes;
        SettingsMenu.HandOff();
        Check("ResumeHandOff", "让位解除静音后恢复一次口述", AudioDescriptionHandler.Resumes == resumeBeforeHandOff + 1);
        Check("M03m", "HandOff 静默让位也先停试听并解除静音闸", !pv.IsPlaying && !SettingsMenu.IsOpen && !A11yTolk.Suppressed);
    }
}
