using System.Reflection;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// 第 33、35 项的 Harmony 挂点。这里只转发原生回调，不输出、不读进度、不碰输入。
/// 所有目标均在引用程序集元数据逐条核对；任何一条挂不上只记日志，游戏照常运行。
///
/// <para>标题页没有状态通知属性，但元数据给出了全部进入 AnyKeyShow 的写入点：
/// <c>OnUIAniSequenceImpl(string)</c> 和 <c>PlayAnimtionOnConstruct</c> 的两枚动画完成回调。
/// 只挂这些原生回调，绝不挂 <c>UIStartGame.OnUIPageTickImpl</c>，也不挂/调用
/// <c>OnUIActionAnyKey</c>。Shader 的 Tick 是页面自己的既有回调，不是本模组新增轮询。</para>
/// </summary>
internal static class StartupAccessPatch
{
    internal static int MountedCount { get; private set; }
    internal static int TargetCount { get; private set; }

    internal static void Apply(Harmony harmony)
    {
        int mounted = 0, targets = 0;
        try
        {
            StartupAccessAnnouncer.Start();

            // 先登记本轮父页。只有它当前选中的子画面才有播报资格。
            Add(ref mounted, ref targets, Hook(harmony,
                AccessTools.DeclaredMethod(typeof(UILoginNotice), "OnUIPageConstructImpl", Type.EmptyTypes),
                nameof(H_NoticeConstructed), "UILoginNotice.OnUIPageConstructImpl"));
            Add(ref mounted, ref targets, Hook(harmony,
                AccessTools.DeclaredMethod(typeof(VILoginNotice), "ShowNotice", new[] { typeof(Action) }),
                nameof(H_NoticeShown), "VILoginNotice.ShowNotice"));

            // 标题页是 internal：只按全名找，不把该类型写进编译期依赖。
            var titleType = typeof(UIShaderCompiling).Assembly.GetType("B1UI.GSUI.UIStartGame", throwOnError: false);
            if (titleType == null)
            {
                targets++;
                A11yLog.Warning("[开场] 未找到 B1UI.GSUI.UIStartGame，标题播报钩子未挂（玩家操作不受影响）");
            }
            else
            {
                Add(ref mounted, ref targets, Hook(harmony,
                    AccessTools.DeclaredMethod(titleType, "OnUIPageConstructImpl", Type.EmptyTypes),
                    nameof(H_TitleConstructed), "UIStartGame.OnUIPageConstructImpl"));
                Add(ref mounted, ref targets, Hook(harmony,
                    AccessTools.DeclaredMethod(titleType, "OnUIAniSequenceImpl", new[] { typeof(string) }),
                    nameof(H_TitleStateSignal), "UIStartGame.OnUIAniSequenceImpl"));

                MethodInfo[] animationCallbacks;
                try
                {
                    animationCallbacks = titleType.GetMethods(
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(m => m.Name.StartsWith("<PlayAnimtionOnConstruct>b__", StringComparison.Ordinal)
                                    && m.ReturnType == typeof(void) && m.GetParameters().Length == 0)
                        .ToArray();
                }
                catch (Exception ex)
                {
                    animationCallbacks = Array.Empty<MethodInfo>();
                    A11yLog.Warning($"[开场] 枚举标题动画完成回调异常: {ex.GetType().Name}");
                }
                if (animationCallbacks.Length == 0)
                {
                    targets++;
                    A11yLog.Warning("[开场] 未找到 UIStartGame 的首次动画完成回调（OnUIAniSequenceImpl 仍保留）");
                }
                foreach (var callback in animationCallbacks)
                {
                    Add(ref mounted, ref targets,
                        Hook(harmony, callback, nameof(H_TitleStateSignal), "UIStartGame." + callback.Name));
                }
                Add(ref mounted, ref targets, Hook(harmony,
                    AccessTools.DeclaredMethod(titleType, "OnUIPageDestructImpl", Type.EmptyTypes),
                    nameof(H_TitleDestroyed), "UIStartGame.OnUIPageDestructImpl"));
            }

            // 编译页：只转发页面自身的构造/ Tick / 状态变化 / 销毁，不建第二处检查。
            Add(ref mounted, ref targets, Hook(harmony,
                AccessTools.DeclaredMethod(typeof(UIShaderCompiling), "OnUIPageConstructImpl", Type.EmptyTypes),
                nameof(H_ShaderConstructed), "UIShaderCompiling.OnUIPageConstructImpl"));
            Add(ref mounted, ref targets, Hook(harmony,
                AccessTools.DeclaredMethod(typeof(UIShaderCompiling), "OnUIPageTickImpl", new[] { typeof(float) }),
                nameof(H_ShaderTicked), "UIShaderCompiling.OnUIPageTickImpl"));
            Add(ref mounted, ref targets, Hook(harmony,
                AccessTools.DeclaredMethod(typeof(UIShaderCompiling), "OnStateChanged",
                    new[] { typeof(EFullCompilationState), typeof(EFullCompilationState) }),
                nameof(H_ShaderStateChanged), "UIShaderCompiling.OnStateChanged"));
            Add(ref mounted, ref targets, Hook(harmony,
                AccessTools.DeclaredMethod(typeof(UIShaderCompiling), "OnUIPageDestructImpl", Type.EmptyTypes),
                nameof(H_ShaderDestroyed), "UIShaderCompiling.OnUIPageDestructImpl"));
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[开场] 挂起过程异常: {ex.GetType().Name}");
        }
        MountedCount = mounted;
        TargetCount = targets;
        A11yLog.Info($"[开场] ✅ 只读钩子已挂 {mounted}/{targets}（公告子画面/标题状态/着色器页；不接自动按键、标题零轮询）");
    }

    static void Add(ref int mounted, ref int targets, bool ok)
    {
        targets++;
        if (ok) mounted++;
    }

    static bool Hook(Harmony harmony, MethodBase? target, string callbackName, string label)
    {
        if (target == null)
        {
            A11yLog.Warning($"[开场] 找不到原生方法 {label}，该只读钩子未挂");
            return false;
        }
        try
        {
            var postfix = AccessTools.Method(typeof(StartupAccessPatch), callbackName)
                          ?? throw new MissingMethodException(typeof(StartupAccessPatch).Name, callbackName);
            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[开场] 挂 {label} 失败（游戏照常运行）: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    static void Guard(string callback, Action action)
    {
        try { action(); }
        catch (Exception ex) { A11yLog.Warning($"[开场] 原生回调 {callback} 转发异常: {ex.GetType().Name}"); }
    }

    static void H_NoticeConstructed(UILoginNotice __instance)
        => Guard(nameof(H_NoticeConstructed), () => StartupAccess.ObserveNoticeConstructed(__instance));
    static void H_NoticeShown(VILoginNotice __instance)
        => Guard(nameof(H_NoticeShown), () => StartupAccess.ObserveNoticeShown(__instance));

    static void H_TitleConstructed(GSUIPage __instance)
        => Guard(nameof(H_TitleConstructed), () => StartupAccess.ObserveTitleConstructed(__instance));
    static void H_TitleStateSignal(GSUIPage __instance)
        => Guard(nameof(H_TitleStateSignal), () => StartupAccess.ObserveTitleStateSignal(__instance));
    static void H_TitleDestroyed(GSUIPage __instance)
        => Guard(nameof(H_TitleDestroyed), () => StartupAccess.ObserveTitleDestroyed(__instance));

    static void H_ShaderConstructed(UIShaderCompiling __instance)
        => Guard(nameof(H_ShaderConstructed), () => StartupAccess.ObserveShaderConstructed(__instance));
    static void H_ShaderTicked(UIShaderCompiling __instance)
    {
        // 不在编译页每帧创建捕获实例的委托。
        try { StartupAccess.ObserveShaderTicked(__instance); }
        catch (Exception ex) { A11yLog.Warning($"[开场] 编译页回调转发异常: {ex.GetType().Name}"); }
    }
    static void H_ShaderStateChanged(
        UIShaderCompiling __instance, EFullCompilationState __0, EFullCompilationState __1)
        => Guard(nameof(H_ShaderStateChanged), () => StartupAccess.ObserveShaderStateChanged(__instance, __0, __1));
    static void H_ShaderDestroyed(UIShaderCompiling __instance)
        => Guard(nameof(H_ShaderDestroyed), () => StartupAccess.ObserveShaderDestroyed(__instance));
}
