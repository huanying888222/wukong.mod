using System.Linq;
using System.Reflection;
using NAudio.Wave;
using UnrealEngine.InputCore;

namespace WkAccess.SoundMenuCheck;

internal static partial class Program
{
    static void ClearMenuGuards()
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        foreach (var name in new[] { "_lastUpAt", "_lastDownAt", "_lastLeftAt", "_lastRightAt", "_lastEnterAt", "_lastBackAt" })
            typeof(SettingsMenu).GetField(name, flags)!.SetValue(null, 0);
    }
    static bool PadDown(FKey key)
    {
        ClearMenuGuards();
        return SoundMenuGamepadInput.OnKeyDown(key);
    }

    static void GamepadInput()
    {
        var w = NewWorld();
        int previews = 0;
        var group = new SettingGroup { Name = "字幕与口述" };
        group.Items.Add(new SettingDef { Name="试听口述影像", Key="audio.description.preview", Kind=SettingKind.Action, RunAction=()=>previews++ });
        group.Items.Add(new SettingDef { Name="导出", Key="audio.description.export", Kind=SettingKind.Action, RunAction=()=>previews+=100 });
        SettingsRegistry.TestInstall(group);
        SettingsMenu.Toggle(); Press("enter");
        var a = EKeys.Gamepad_FaceButton_Bottom;
        Check("J03", "旧口述试听行也不接管 A", !PadDown(a) && !PadDown(a) && previews==0 && !SoundMenuGamepadInput.OnKeyUp(a));
        Press("down");
        Check("J04", "非试听行不接管 A，不触发导出", !PadDown(a) && previews==0 && !SoundMenuGamepadInput.OnKeyUp(a));
        SettingsMenu.Stop();
        w = NewWorld();
        bool outsideKey = SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_DPad_Down)
            || SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_DPad_Up)
            || SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_FaceButton_Bottom)
            || SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_FaceButton_Right);
        bool ltDownOutside = SoundMenuGamepadInput.ObserveLeftTrigger(true, false, SettingsMenu.CanPreviewSound);
        bool ltUpOutside = SoundMenuGamepadInput.ObserveLeftTrigger(false, true, SettingsMenu.CanPreviewSound);
        Check("K01a", "门外十字/A/B/LT 全不被提示音接线消费；LT 的按下/松开返回 false 继续原路", !outsideKey && !ltDownOutside && !ltUpOutside && WaveOutEvent.Instances.Count == InitialDeviceCount && !SettingsMenu.IsOpen && KillCueSettings.Enabled && SoundCueState.IsScanEnabled(ScanKind.Enemy) && A11yTolk.Calls.Count == 0);
        Check("K01b", "未进入相关菜单时松键/非手柄参数也不误触，预览设备从未创建", !SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_FaceButton_Right) && WaveOutEvent.Instances.Count == InitialDeviceCount);

        w = NewWorld();
        OpenToSoundRoot(w);
        Check("K02a", "键盘进入声音根后，手柄路由才激活（导航子组当前）", SettingsMenu.IsSoundMenuActive && LastTolk().StartsWith("导航") && !SettingsMenu.CanPreviewSound);
        int beforeCalls = A11yTolk.Calls.Count;
        bool down1 = PadDown(EKeys.Gamepad_DPad_Down);
        bool downHeld = SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_DPad_Down);
        Check("K02b", "手柄下首次切到战斗；按住重复按下不连翻、不重复念", down1 && downHeld && LastTolk() == "战斗" && A11yTolk.Calls.Count == beforeCalls + 1);
        Check("K02c", "松键只消费自己记录的沿", SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_DPad_Down) && !SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_DPad_Down));
        bool down2 = PadDown(EKeys.Gamepad_DPad_Down);
        SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_DPad_Down);
        Check("K02d", "再按一次到剧情，A 进入第1层：剧情开始提示音，开启", down2 && LastTolk() == "剧情" && PadDown(EKeys.Gamepad_FaceButton_Bottom) && LastTolk() == "剧情开始提示音，开启");
        bool aHeldRepeat = SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_FaceButton_Bottom);
        Check("K02e", "A 按住重复只消费不连切", aHeldRepeat && Story.Enabled[0] && LastTolk() == "剧情开始提示音，开启" && SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_FaceButton_Bottom));
        bool aToggle = PadDown(EKeys.Gamepad_FaceButton_Bottom);
        bool aReleased = SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_FaceButton_Bottom);
        bool storySavedOk = WkConfig.TryGetBool("audio.story.start", out bool storySaved) && !storySaved;
        Check("K02f", "手柄 A 走真实 OnEnter 切换剧情开始开关：接收器关闭、菜单读关闭、落盘", aToggle && aReleased && !Story.Enabled[0] && LastTolk() == "剧情开始提示音：关闭" && storySavedOk);
        PadDown(EKeys.Gamepad_DPad_Down); SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_DPad_Down);
        Check("K02g", "十字下切到剧情开始音量，原值100%", LastTolk() == "剧情开始提示音音量，100%");
        string desc = SoundMenuRuntime.DescriptionFor(w.Def("audio.story.startVolume"));
        bool aDesc = PadDown(EKeys.Gamepad_FaceButton_Bottom); SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_FaceButton_Bottom);
        Check("K02h", "音量行按手柄 A 只听用途说明：文字正确、数值与剧情开关都不变", aDesc && LastTolk() == desc && desc.Contains("百分之零到百分之一百") && Story.Volumes[0] == 100 && !Story.Enabled[0] && !Story.IsEnabled(StoryMenuCue.Start));
        bool left = PadDown(EKeys.Gamepad_DPad_Left); SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_DPad_Left);
        Check("K02i", "音量行十字左减一档：99%同步到真实剧情端口，不碰剧情结束音量", left && LastTolk() == "剧情开始提示音音量：99%" && Story.Volumes[0] == 99 && Story.Volumes[1] == 100 && Story.Enabled[1]);
        int stopsBeforeLt = Story.StopPreviewCalls;
        bool ltConsume = SoundMenuGamepadInput.ObserveLeftTrigger(true, false, SettingsMenu.CanPreviewSound);
        Check("K02j", "手柄 LT 在音量行按下沿只触发一次实际试听，走同一剧情端口；关闭态仍可试听且开关不变", ltConsume && WaveOutEvent.Instances.Count == InitialDeviceCount && Story.PreviewCalls.SequenceEqual(new[] { StoryMenuCue.Start }) && Story.StopPreviewCalls == stopsBeforeLt && !Story.Enabled[0] && !SettingsRegistry.ReadBool(w.Def("audio.story.start")) && SettingsMenu.CanPreviewSound);
        bool heldAgain = SoundMenuGamepadInput.ObserveLeftTrigger(true, true, SettingsMenu.CanPreviewSound);
        Check("K02k", "LT 持续按住/同帧重复不反复起播", heldAgain && Story.PreviewCalls.Count == 1);
        bool consumeUp = SoundMenuGamepadInput.ObserveLeftTrigger(false, true, SettingsMenu.CanPreviewSound);
        bool nextUp = SoundMenuGamepadInput.ObserveLeftTrigger(false, false, SettingsMenu.CanPreviewSound);
        Check("K02l", "被试听消费的 LT 松开沿返回 true 不交给路标声呐；下一拍普通松开返回 false恢复原路", consumeUp && !nextUp && Story.PreviewCalls.Count == 1);
        Check("K02m", "试听在按 LT 时立即交给接收器，松开本身不收声；等下一操作/退出才收", Story.PreviewCalls.Count == 1 && Story.StopPreviewCalls == stopsBeforeLt);

        bool b1 = PadDown(EKeys.Gamepad_FaceButton_Right); SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_FaceButton_Right);
        Check("K02n", "手柄 B 走真实退格逐层退：从音量项回剧情组，先停试听再读组名", b1 && LastTolk() == "剧情" && Story.StopPreviewCalls == stopsBeforeLt + 1 && SettingsMenu.IsOpen && SettingsMenu.IsSoundMenuActive);
        bool b2 = PadDown(EKeys.Gamepad_FaceButton_Right); SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_FaceButton_Right);
        Check("K02o", "在子组层再按 B 退到声音根（顶层菜单仍开），此时不再是提示音试听上下文", b2 && LastTolk() == "无障碍提示音 3/3" && SettingsMenu.IsOpen && !SettingsMenu.IsSoundMenuActive && !SettingsMenu.CanPreviewSound);
        bool bOutside = SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_FaceButton_Right);
        Check("K02p", "离开提示音子组后 B 立即不再被消费，原手柄/菜单逻辑接回", !bOutside && SettingsMenu.IsOpen && LastTolk() == "无障碍提示音 3/3" && !SoundMenuGamepadInput.OnKeyUp(EKeys.Gamepad_FaceButton_Right));
        SettingsMenu.Stop();

        // LT 在非条目层（导航/战斗/剧情组选择层）不能凭空试听，也不能把下一按误记成消费。
        w = NewWorld(); OpenToSoundRoot(w);
        bool rootPreview = SettingsMenu.CanPreviewSound;
        bool rootConsume = SoundMenuGamepadInput.ObserveLeftTrigger(true, false, rootPreview);
        bool rootRelease = SoundMenuGamepadInput.ObserveLeftTrigger(false, true, rootPreview);
        Check("K03", "LT 在组选择层没有可试听条目：不创建设备、不消费按下/松开（不会吃掉门外路标操作）", !rootPreview && !rootConsume && !rootRelease && WaveOutEvent.Instances.Count == InitialDeviceCount && Story.PreviewCalls.Count == 0);
        SettingsMenu.Stop();

        // 仅重载助手状态下按旧/新沿组合也不得留消费标记。
        SoundMenuGamepadInput.Reset();
        bool afterResetDown = SoundMenuGamepadInput.ObserveLeftTrigger(true, false, false);
        SoundMenuGamepadInput.ResetTrigger();
        bool afterResetUp = SoundMenuGamepadInput.ObserveLeftTrigger(false, true, false);
        Check("K04", "卸载/丢手柄复位清掉按键和扳机账，迟到松开不会误消费下一轮或世界操作", !afterResetDown && !afterResetUp && !SoundMenuGamepadInput.OnKeyDown(EKeys.Gamepad_FaceButton_Bottom));
    }
}
