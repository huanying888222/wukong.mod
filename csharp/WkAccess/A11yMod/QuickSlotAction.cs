using b1.Plugins.GSInput;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using UnrealEngine.Runtime;
using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.UI;
using FInputActionValue = b1.FInputActionValue;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第五批第 11 项：用一个独立的键盘动作使用指定随身物品槽。
///
/// <para><b>槽位不是方向键，也不是“当前选中格”。</b>原生槽索引上方起顺时针编号，
/// 列表按左、上、右、下排列：左=3、上=0、右=1、下=2。每次按键只读一次本机当前玩家
/// 的真实槽位和库存，再通过本组补丁所挂工厂输入动作请求原生使用。
/// 不在本类保存角色、槽位、库存或“上次用了什么”。</para>
///
/// <para><b>默认键与分发不在这里。</b>四个稳定动作 ID 由 <see cref="TryUse"/> 接收；
/// 统一动作目录、录入、冲突、配置和输入分发由学生5的绑定核心负责。模块默认不占用任何键。
/// 玩家另绑的键若同时是游戏原生的用物/法术键，绑定适配层可通过
/// <see cref="SetPressedBindingProbe"/> 提供“此刻该动作按下的物理键”，本类只在按键仍按下时
/// 屏蔽同键的原生键盘动作；没有探针或不在模组世界按键上下文时不改变任何原生输入。</para>
///
/// <para><b>零常驻任务。</b>不订阅事件、不登记每帧回调、不起线程、不建计时器。唯一延长到
/// 同步注入返回的状态是本次请求令牌；Started/Triggered/Completed 由 finally 收尾。</para>
/// </summary>
internal static class QuickSlotAction
{
    const string LogPrefix = "[快捷物品] ";

    // 列表顺序是玩家看到的左、上、右、下；最后一项才是游戏原生槽索引。
    internal static readonly (string Id, string Direction, int Position)[] Slots =
    {
        ("kb.item.left",  "左", 3),
        ("kb.item.up",    "上", 0),
        ("kb.item.right", "右", 1),
        ("kb.item.down",  "下", 2),
    };

    /// <summary>
    /// 一次同步注入的专用凭据。只约束这一轮 Started/Triggered/Completed 中第一次进入指定槽
    /// 原生使用流程的请求；不是成功的凭据，也不参与余量播报。
    /// 游戏侧可能每个阶段都进入一次使用入口，重复阶段、错物品或错槽一律不能再次通过。
    /// </summary>
    sealed class Injection
    {
        internal readonly object Round;
        internal readonly object Player;
        internal readonly object? Root;
        internal readonly object? World;
        internal readonly int LevelId;
        internal readonly int Position;
        internal readonly int Item;
        internal bool Dispatched;
        internal bool Aborted;

        internal Injection(object round, object player, object? root, object? world,
            int levelId, int position, int item)
        {
            Round = round;
            Player = player;
            Root = root;
            World = world;
            LevelId = levelId;
            Position = position;
            Item = item;
        }

        /// <summary>只核对本次注入所属轮次、角色、存档根、世界和关卡；不在阶段中间重跑可操作闸。</summary>
        internal bool Valid => !Aborted && QuickSlotAction.IsCurrent(this);
    }

    static readonly HashSet<string> BlockedNative = new HashSet<string>(StringComparer.Ordinal);
    static object? _round;
    static Injection? _injecting;
    static volatile bool _mounted;
    static Func<string, FKey?>? _pressedBindingProbe;
    static bool _probeFailureLogged;

    internal static bool IsMounted => _mounted;

    /// <summary>
    /// 由本次使用专用补丁在两个目标都挂上之后调用。重复调用先换新轮次，不增加补丁或订阅。
    /// </summary>
    internal static void Mount()
    {
        _round = new object();
        BlockedNative.Clear();
        _mounted = true;
        A11yLog.Info(LogPrefix + "动作模块已挂载：左=槽3、上=槽0、右=槽1、下=槽2；默认不分配按键，不新增轮询。");
    }

    /// <summary>
    /// 卸载先闭闸并作废本轮。不清 <see cref="_injecting"/>：若恰在一次注入的回调内卸载，
    /// 其余阶段的 <see cref="BeforeCast"/> 还必须能看见旧请求并拒绝它；该次调用的 finally 收尾。
    /// </summary>
    internal static void Stop()
    {
        _mounted = false;
        _round = null;
        BlockedNative.Clear();
    }

    /// <summary>
    /// 由统一绑定层提供可选的原生冲突查询：返回该动作当前按下的物理键，没按或未绑定返回 null。
    /// 只用于临时屏蔽同键的原生用物/法术，不用于取槽、取库存、调度或保存绑定；不设置时完全放行原生输入。
    /// </summary>
    internal static void SetPressedBindingProbe(Func<string, FKey?>? probe)
    {
        _pressedBindingProbe = probe;
        _probeFailureLogged = false;
    }

    /// <summary>
    /// 统一动作接口（交接约定）：四个 ID 分别返回“本次输入已由本动作处理”。
    /// 未知 ID 或模块未挂载返回 false，不抢输入；模块在岗时，合法 ID 即使因界面闸、空槽、
    /// 库存为零、读取失败、冷却或游戏拒绝而未使用物品，也返回 true，绝不透传给另一个动作。
    /// true 只表示输入已消费，不表示原生使用成功。
    /// </summary>
    internal static bool TryUse(string actionId)
    {
        int position = -1;
        for (int i = 0; i < Slots.Length; i++)
        {
            if (string.Equals(actionId, Slots[i].Id, StringComparison.Ordinal))
            {
                position = Slots[i].Position;
                break;
            }
        }
        if (position < 0 || !_mounted) return false;
        try
        {
            Use(position);
        }
        catch (Exception ex)
        {
            A11yLog.Warning(LogPrefix + "快捷动作异常，已隔离，不影响后续输入：" + ex.GetType().Name);
        }
        return true;
    }

    static void Use(int position)
    {
        if (_injecting != null)
        {
            A11yLog.Info(LogPrefix + "已在同步注入中，忽略重入，不派发第二次。");
            return;
        }
        if (!CanUseInWorld(out string why))
        {
            A11yLog.Info(LogPrefix + "此刻不响应（" + why + "）。");
            return;
        }

        var player = GSG.GamePlayer;
        if (player == null)
        {
            A11yLog.Info(LogPrefix + "本机玩家读不到，保持静默，不调用原生使用。");
            return;
        }

        int? itemId = QuickItemResultReader.ReadSlotItemId(position);
        if (!itemId.HasValue)
        {
            A11yLog.Info(LogPrefix + "槽位读取失败，保持静默；不当作空槽或库存为零。");
            return;
        }
        if (itemId.Value == 0)
        {
            A11yLog.Info(LogPrefix + "槽" + position + "为空。");
            A11yTolk.Speak("无物品", interrupt: true);
            return;
        }

        if (!QuickItemResultReader.TryReadRemaining(itemId.Value, out int remaining))
        {
            A11yLog.Info(LogPrefix + "库存读取失败，保持静默；不预报扣减，不调用原生使用。");
            return;
        }
        if (remaining < 0)
        {
            A11yLog.Info(LogPrefix + "库存读数非法，保持静默，不调用原生使用。");
            return;
        }
        if (remaining == 0)
        {
            var zeroName = QuickItemResultReader.ResolveItemName(itemId.Value);
            if (string.IsNullOrWhiteSpace(zeroName))
            {
                A11yLog.Warning(LogPrefix + "库存确为零但名称读不到，保持静默。");
                return;
            }
            A11yLog.Info(LogPrefix + "槽" + position + "库存为零：" + zeroName!.Trim() + "0。");
            A11yTolk.Speak(zeroName.Trim() + "0", interrupt: true);
            return;
        }

        // 从取槽到发起请求只有同步读取；若期间本机玩家已被替换，不把旧读数拿去请求新角色。
        if (!ReferenceEquals(GSG.GamePlayer, player))
        {
            A11yLog.Info(LogPrefix + "读取期间本机玩家已更换，放弃旧请求。");
            return;
        }
        var manager = GSG.Context == null ? null : BGW_EnhancedInputMgrV2.Get(GSG.Context);
        var processor = manager?.InputActionProcessor;
        string action = "IA_B1UseItem_" + (position + 1);
        if (processor == null || processor.TryGetInputAction(action) == null)
        {
            A11yLog.Info(LogPrefix + action + " 当前不存在，不使用当前选中格兜底。");
            return;
        }

        object round = _round!;
        var request = new Injection(round, player, QuickItemResultReader.ReadSessionRoot(),
            QuickItemResultReader.ReadSessionWorld(), GameState.CurrentLevelId, position, itemId.Value);
        var pressed = new FInputActionValue(EInputActionValueType.Boolean, new FVector(1, 0, 0));
        _injecting = request;
        A11yLog.Info(LogPrefix + "请求 " + SlotsFor(position).Id + " → 槽" + position
            + "，物品" + itemId.Value + "，库存" + remaining + "；只发一次 Started/Triggered/Completed。");
        try
        {
            try
            {
                try
                {
                    processor.InjectInputTriggerEvent(action, ETriggerEvent.Started, pressed);
                    processor.InjectInputTriggerEvent(action, ETriggerEvent.Triggered, pressed);
                }
                catch
                {
                    // 前面阶段已经异常就不允许 finally 里的 Completed 再被当成一次新使用。
                    request.Aborted = true;
                    throw;
                }
            }
            finally
            {
                processor.InjectInputTriggerEvent(action, ETriggerEvent.Completed, FInputActionValue.CompletedValue);
            }
        }
        finally
        {
            if (ReferenceEquals(_injecting, request)) _injecting = null;
        }

        if (!request.Dispatched)
        {
            // 冷却、禁用、读取期间换人或原生流程没有进入指定格：没有实际扣减就不预报成功。
            A11yLog.Info(LogPrefix + action + " 未进入指定格的原生使用流程；不报成功、不预报扣减。");
        }
    }

    static (string Id, string Direction, int Position) SlotsFor(int position)
    {
        for (int i = 0; i < Slots.Length; i++) if (Slots[i].Position == position) return Slots[i];
        return ("", "", position);
    }

    static bool CanUseInWorld(out string why)
    {
        if (!_mounted) { why = "模块未挂载"; return false; }
        if (!GameWindow.IsForeground()) { why = "游戏窗口不在前台"; return false; }
        if (!GameState.IsInGame) { why = "不在游戏内"; return false; }
        if (GameState.IsTutorialMap) { why = "教学序章地图"; return false; }
        if (!GameState.IsBattleMainShowing) { why = "战斗主界面不在台上"; return false; }
        if (KeyCapture.IsActive) { why = "正在录入按键"; return false; }
        if (MenuGate.OffBattleMain(out string off)) { why = off; return false; }
        why = "";
        return true;
    }

    static bool IsCurrent(Injection request)
    {
        if (!_mounted || !ReferenceEquals(_round, request.Round)) return false;
        if (!ReferenceEquals(GSG.GamePlayer, request.Player)) return false;
        if (!ReferenceEquals(QuickItemResultReader.ReadSessionRoot(), request.Root)) return false;
        if (!ReferenceEquals(QuickItemResultReader.ReadSessionWorld(), request.World)) return false;
        return GameState.CurrentLevelId == request.LevelId;
    }

    /// <summary>
    /// 本次注入专用补丁的 Cast 前缀。没有注入令牌时完全放行正常游戏请求。
    /// 令牌存在时只放行一次、且必须同时是这次按下读到的物品编号和指定的原生槽索引。
    /// 即使是同一个真实游戏输入入口，其余阶段的重入、错物品、退回当前格或旧角色请求都不通过。
    /// </summary>
    internal static bool BeforeCast(int item, int position)
    {
        var request = _injecting;
        if (request == null) return true;
        if (request.Dispatched || request.Item != item || request.Position != position || !request.Valid) return false;
        request.Dispatched = true;
        return true;
    }

    /// <summary>
    /// 输入实例前缀：正常原生输入默认全部放行。只有统一绑定层报告某快捷动作的物理键仍按着，
    /// 且同一键在游戏原生映射里确实绑定到“用当前物品/法术”时，才临时拦住那条键盘原生动作。
    /// 手柄输入、注入的 Started/Triggered/Completed、其他键及其他动作均不受影响。
    /// 被拦过的原生动作若迟到松开，只吞该动作的一次结束事件；下一次 Started 自动解锁。
    /// </summary>
    internal static bool AllowNative(string? action, ETriggerEvent trigger, EInputActionTriggerReason reason)
    {
        if (!_mounted || (reason != EInputActionTriggerReason.EnhancedInput
            && reason != EInputActionTriggerReason.ConflictSingle)) return true;
        if (action == null || action.Length == 0) return true;
        if (action != "IA_B1UseItem" && !action.StartsWith("IA_B1Spell_", StringComparison.Ordinal)) return true;

        bool ending = trigger == ETriggerEvent.Completed || trigger == ETriggerEvent.Canceled;
        bool wasBlocked = ending && BlockedNative.Remove(action!);
        if (trigger == ETriggerEvent.Started) BlockedNative.Remove(action!);
        if (!CanUseInWorld(out _) || !IsKeyboardMouse()) return true;
        if (ending && wasBlocked) return false;

        for (int i = 0; i < Slots.Length; i++)
        {
            if (!ReadPressedKey(Slots[i].Id, out FKey key)) continue;
            var tracker = CurrentTracker();
            if (tracker == null) return true;
            bool configured = false, matches = false;
            foreach (var config in tracker.MappableCustomizedKeyConfigs)
            {
                if (config.Value.ActionName != action) continue;
                configured = true;
                if (tracker.KeyboardSetting.GetCurKey(config.Key).Equals(key)) { matches = true; break; }
            }
            // 原生自定义列表缺项时才查生效映射；已改键或清空的项不能回退到默认数字键。
            if (!configured)
            {
                var mappings = tracker.GetActionKeyMappings();
                if (mappings != null)
                {
                    foreach (var mapping in mappings)
                    {
                        if (mapping.Key.Equals(key) && mapping.InputAction != null
                            && mapping.InputAction.GetName() == action)
                        {
                            matches = true;
                            break;
                        }
                    }
                }
            }
            if (!matches) continue;
            if (!ending) BlockedNative.Add(action!);
            return false;
        }
        return true;
    }

    static bool ReadPressedKey(string actionId, out FKey key)
    {
        key = default;
        var probe = _pressedBindingProbe;
        if (probe == null) return false;
        try
        {
            FKey? pressed = probe(actionId);
            if (!pressed.HasValue) return false;
            key = pressed.Value;
            return true;
        }
        catch (Exception ex)
        {
            if (!_probeFailureLogged)
            {
                _probeFailureLogged = true;
                A11yLog.Warning(LogPrefix + "按键状态探针异常，原生输入保持放行：" + ex.GetType().Name);
            }
            return false;
        }
    }

    static bool IsKeyboardMouse()
    {
        try { return BGW_EnhancedInputMgrV2.GetCurrentInputType() == EGSInputType.KeyboardMouse; }
        catch { return false; }
    }

    static b1.FInputSettingTracker? CurrentTracker()
    {
        try { return GSG.Context == null ? null : BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputSettingTracker; }
        catch { return null; }
    }
}
