using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.Navigation;

namespace WkAccess.BM.UI;

/// <summary>
/// Read-only game facts for page help. The Harmony postfix only remembers rows the game itself
/// issued to its two input-tip pools; it never walks the widget tree. Capture is called only from
/// an explicit query/key edge. There is no timer, thread, queue, automatic announcement or cache of
/// resolved keys. Nothing is kept after Stop.
/// </summary>
internal static class PageHelpFacts
{
    sealed class Tip
    {
        public string Action = "";
        public string Text = "";
    }

    sealed class Hints
    {
        public readonly List<Tip> Items = new();
    }

    sealed class Bindings
    {
        public readonly Dictionary<string, string> Keyboard = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Gamepad = new(StringComparer.Ordinal);
    }

    static readonly Regex Markup = new Regex(@"<[^<>]*>", RegexOptions.Compiled);
    static ConditionalWeakTable<object, Hints> _issued = new();
    static Harmony? _harmony;
    static GSUIPage? _blocked;
    static volatile bool _alive;
    static bool _hooked;

    internal static bool Hooked => _hooked;

    /// <summary>Install once per Init. Failure to patch removes only the hint accelerator; no partial hook is left behind.</summary>
    internal static void Install(Harmony harmony)
    {
        _alive = true;
        _hooked = false;
        _issued = new();
        _blocked = null;
        _harmony = harmony;
        PageHelpAction.Start(Capture);
        PageHelpAction.AcquireIsolation = AcquireIsolation;
        PageHelpAction.ReleaseIsolation = ReleaseIsolation;
        try
        {
            var type = AccessTools.Inner(typeof(GSUIPage), "InputTipsPool");
            var method = type == null ? null : AccessTools.Method(type, "InitInputTips");
            var postfix = typeof(PageHelpFacts).GetMethod(nameof(InputTipsIssued), BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null || postfix == null)
            {
                FailureLog.ReportCode("page-help", PageHelpAction.ActionId, "hook", "MissingTarget", "native prompts unavailable");
                return;
            }
            harmony.Patch(method, postfix: new HarmonyMethod(postfix));
            _hooked = true;
            A11yLog.Info("[页面帮助] 原生提示捕获已挂接（仅游戏实际下发的两处提示池）");
        }
        catch (Exception ex)
        {
            _hooked = false;
            FailureLog.Report("page-help", PageHelpAction.ActionId, "hook", ex, "native prompts unavailable");
        }
    }

    /// <summary>DeInit/hot reload. First discard issued rows, then release only a page input block we set.</summary>
    internal static void Stop()
    {
        _alive = false;
        _hooked = false;
        _issued = new();
        _harmony = null;
        ReleaseOwnedBlock();
    }

    // Intentionally exact signature of GSUIPage.InputTipsPool.InitInputTips: only the rows that
    // the game actually delivered to LeftInputTipsPool/RightInputTipsPool reach this postfix.
    static void InputTipsIssued(object __instance, List<FInputTipsOneCfg> __0)
    {
        if (!_alive || __instance == null) return;
        try
        {
            _issued.Remove(__instance);
            if (__0 == null) return;
            var hints = new Hints();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var tip in __0)
            {
                string action = tip.InputAction == null ? "" : (tip.InputAction.GetName() ?? "");
                string title = Clean(tip.TxtDesc == null ? null : tip.TxtDesc.ToString());
                if (action.Length == 0 || title.Length == 0 || !seen.Add(action)) continue;
                hints.Items.Add(new Tip { Action = action, Text = title });
            }
            _issued.Add(__instance, hints);
        }
        catch (Exception ex) { FailureLog.Report("page-help", PageHelpAction.ActionId, "tips", ex, "keep prior rows out of this query"); }
    }

    internal static PageHelpSnapshot Capture()
    {
        if (!_alive) return PageHelpSnapshot.Unavailable;
        try
        {
            if (ReviewMode.IsOpen) return Overlay(PageHelpOverlay.Review, false);
            if (SettingsMenu.IsOpen) return Overlay(PageHelpOverlay.Settings, SettingsMenu.CanPreviewSound);
            if (PlayerAttrMenu.IsOpen) return Overlay(PageHelpOverlay.PlayerAttributes, false);
            if (NavMenu.CurrentMode == NavMenu.Mode.TeleportConfirm) return Overlay(PageHelpOverlay.StoryTeleportConfirm, false);
            if (NavMenu.CurrentMode == NavMenu.Mode.Selecting) return Overlay(PageHelpOverlay.StorySelect, false);

            var page = GSG.UIMgr?.GetStackTopUIPage();
            if (page == null || !page.IsShowing.Value || !page.IsActiveShowing() ||
                !A11yMod.NativeUI.StartupWidgets.Visible(page.GetRootBUIWidget()))
                return PageHelpSnapshot.Unavailable;
            string type = page.GetType().Name;
            if (type is "UIBattleMain" or "UIBattleMainCon" or "UIBattle" or "UIHUD") return PageHelpSnapshot.Unavailable;

            var focus = page.GetFocusWidgetBtn();
            object? store = ReflectCache.FieldValue(page, "DataStore");
            string signature = StateSignature(store);
            string context = type + "|" + SafePageId(page) + "|" + FocusName(focus) + "|" + signature;
            var hints = new List<Tip>();
            AppendIssued(hints, page, "LeftInputTipsPool");
            AppendIssued(hints, page, "RightInputTipsPool");

            var bindings = ReadBindings();
            var kb = NativeOffers(hints, bindings, false, type, page);
            var pad = NativeOffers(hints, bindings, true, type, page);
            return new PageHelpSnapshot
            {
                Eligible = true,
                NeedsIsolation = true,
                Owner = page,
                Focus = focus,
                Context = context,
                Keyboard = kb,
                Gamepad = pad,
            };
        }
        catch (Exception ex)
        {
            FailureLog.Report("page-help", PageHelpAction.ActionId, "facts", ex, "不朗读，保留原输入");
            return PageHelpSnapshot.Unavailable;
        }
    }

    static PageHelpSnapshot Overlay(PageHelpOverlay layer, bool preview)
    {
        string context = layer + "|" + preview;
        bool native = layer != PageHelpOverlay.None;
        return new PageHelpSnapshot
        {
            Eligible = native,
            NeedsIsolation = false,
            Owner = layer, // boxed enum: stable for the same layer, changes on page/modal change
            Focus = null,
            Context = context,
            Keyboard = PageHelpFixed.Build(layer, false, preview),
            Gamepad = PageHelpFixed.Build(layer, true, preview),
        };
    }

    // Only the two exact pools that belong to this live page are consulted. Rows remembered for
    // another page/instance or for an earlier pool generation can never enter this snapshot.
    static void AppendIssued(List<Tip> target, GSUIPage page, string name)
    {
        try
        {
            object? pool = ReflectCache.FieldValue(page, name) ?? ReflectCache.PropValue(page, name);
            if (pool == null || !_issued.TryGetValue(pool, out var hints)) return;
            var seen = new HashSet<string>(target.Select(t => t.Action), StringComparer.Ordinal);
            foreach (var tip in hints.Items) if (seen.Add(tip.Action)) target.Add(tip);
        }
        catch (Exception ex) { FailureLog.Report("page-help", PageHelpAction.ActionId, "issued-pools", ex, "ignore unavailable pool"); }
    }

    static string FocusName(BUI_Button? focus)
    {
        if (focus == null) return "";
        try { return focus.GetType().Name + "#" + focus.GetGSID(); }
        catch { return focus.GetType().Name; }
    }

    static string SafePageId(GSUIPage page)
    {
        try { return page.PageID.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        catch { return ""; }
    }

    static string StateSignature(object? store)
    {
        if (store == null) return "";
        var b = new System.Text.StringBuilder();
        foreach (string name in new[]
        {
            "WorkingTab", "EquipPageType", "EquipItem", "FocusArea", "EnterConfig", "ShowType",
            "WeaponBuildPageType", "IsInRole", "ShopType", "InputTipsType", "CurrentTab", "IsShowing",
        })
        {
            object? v = Value(store, name);
            if (v == null) continue;
            string s;
            try { s = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? ""; } catch { s = v.ToString() ?? ""; }
            if (s.Length > 80) s = s.Substring(0, 80);
            b.Append(name).Append('=').Append(s).Append(';');
        }
        return b.ToString();
    }

    static object? Value(object? target, string name)
    {
        if (target == null) return null;
        try
        {
            object? raw = ReflectCache.FieldValue(target, name) ?? ReflectCache.PropValue(target, name);
            if (raw == null) return null;
            object? inner = ReflectCache.PropValue(raw, "Value");
            return inner ?? raw;
        }
        catch { return null; }
    }

    static Bindings ReadBindings()
    {
        var result = new Bindings();
        try
        {
            var context = GSG.Context;
            var tracker = context == null ? null : BGW_EnhancedInputMgrV2.Get(context)?.InputSettingTracker;
            if (tracker == null) return result;
            foreach (var m in tracker.GetActionKeyMappings())
            {
                string? action = m.InputAction?.GetName();
                if (string.IsNullOrEmpty(action) || !action!.StartsWith("IA_GSUI", StringComparison.Ordinal) || m.IsChord()) continue;
                bool pad = KeyTable.KeyName(m.Key).StartsWith("Gamepad_", StringComparison.Ordinal);
                string label = Label(m.Key, pad);
                if (label.Length == 0) continue;
                var table = pad ? result.Gamepad : result.Keyboard;
                if (!table.ContainsKey(action)) table[action] = label;
            }
            foreach (var pair in tracker.MappableCustomizedKeyConfigs)
            {
                string? action = pair.Key.ToString() switch
                {
                    "TabPre" => "IA_GSUITabPre", "TabNext" => "IA_GSUITabNext",
                    "ChildTabPre" => "IA_GSUITriggerPre", "ChildTabNext" => "IA_GSUITriggerNext",
                    "Canel" => "IA_GSUIReset", _ => null,
                };
                if (action == null) continue;
                string label = Label(tracker.KeyboardSetting.GetCurKey(pair.Key), false);
                if (label.Length > 0) result.Keyboard[action] = label;
            }
        }
        catch (Exception ex) { FailureLog.Report("page-help", PageHelpAction.ActionId, "native-bindings", ex, "other native rows only"); }
        return result;
    }

    static PageHelpOffer[] NativeOffers(List<Tip> tips, Bindings bindings, bool gamepad, string pageType, GSUIPage page)
    {
        var table = gamepad ? bindings.Gamepad : bindings.Keyboard;
        var ordered = new List<Tip>();
        foreach (string preferred in Preferred(pageType))
        {
            foreach (var tip in tips)
                if (tip.Action == preferred && !ordered.Contains(tip)) ordered.Add(tip);
        }
        foreach (var tip in tips) if (!ordered.Contains(tip)) ordered.Add(tip);
        var result = new List<PageHelpOffer>();
        void AddMod(string id, string action, int order) => result.Add(new PageHelpOffer
        {
            Id = id, Key = id, Kind = PageHelpKeyKind.ModAction, Action = action,
            Priority = order, ShowUnbound = true
        });
        var id = (EnPageID)page.PageID;
        if (id == EnPageID.EquipMain) AddMod("kb.ui.playerAttr", "查看人物属性", 10);
        if (page is UIMap)
        {
            AddMod("kb.speak.itemDesc", "重听图幅、区域与标记", 10);
            if (!gamepad) result.Add(new PageHelpOffer
            {
                Id = "atlas:navigate", Key = "回车", Action = "请求导航到选中的土地庙", Priority = 11
            });
        }
        if (id is EnPageID.Setting or EnPageID.InitSetting or EnPageID.CollectionMain
            or EnPageID.Archives or EnPageID.EquipMain or EnPageID.BagMain or EnPageID.TalentMain
            or EnPageID.LearnTalent or EnPageID.LearnLegacyTalent or EnPageID.GuideMain
            or EnPageID.RoleMeditationPointMain or EnPageID.ChapterAward or EnPageID.MusicExport
            or EnPageID.ShrineMain or EnPageID.PastMemory or EnPageID.SoundtrackV2 or EnPageID.TakePhoto
            || page is UIBossReChallengeMain or UIBossIterationsMain or UIBossRushSettlement
            || A11yMod.NativeUI.ServicePages.Handles(page.PageID))
            AddMod("kb.speak.itemDesc", "查看详情", 11);
        int priority = 10;
        foreach (var tip in ordered)
        {
            if (!table.TryGetValue(tip.Action, out string? key) || string.IsNullOrEmpty(key)) continue;
            result.Add(new PageHelpOffer
            {
                Id = "native:" + tip.Action,
                Kind = PageHelpKeyKind.Literal,
                Key = key!,
                Action = tip.Text,
                Priority = priority += 10,
                Available = true,
            });
        }
        return result.ToArray();
    }

    static string[] Preferred(string pageType) => pageType switch
    {
        "UIBagMain" => new[] { "IA_GSUIConfirm", "IA_GSUIButton_Press", "IA_GSUIButton_Release" },
        "UISetting" or "UIInitSetting" or "UIStartGame" or "UILogin" or "UIArchives" or "UIShrineMain" or "UINpcInteract" or "UIInteract"
            => new[] { "IA_GSUIConfirm", "IA_GSUIButton_Press", "IA_GSUIButton_Release" },
        _ => new[] { "IA_GSUIButton_Press", "IA_GSUIConfirm", "IA_GSUIButton_Release" },
    };

    static string Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = Markup.Replace(raw!, "");
        s = Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('。', '，', ',', '；', ';');
        return s;
    }

    static string Label(FKey key, bool gamepad)
    {
        try
        {
            string n = KeyTable.KeyName(key);
            if (n.Length == 0 || n is "Invalid" or "None") return "";
            if (n.StartsWith("Gamepad_", StringComparison.Ordinal) != gamepad) return "";
            if (gamepad)
            {
                return n switch
                {
                    "Gamepad_FaceButton_Bottom" => "A",
                    "Gamepad_FaceButton_Right" => "B",
                    "Gamepad_FaceButton_Left" => "X",
                    "Gamepad_FaceButton_Top" => "Y",
                    "Gamepad_DPad_Up" => "十字键上",
                    "Gamepad_DPad_Down" => "十字键下",
                    "Gamepad_DPad_Left" => "十字键左",
                    "Gamepad_DPad_Right" => "十字键右",
                    "Gamepad_LeftShoulder" => "LB",
                    "Gamepad_RightShoulder" => "RB",
                    "Gamepad_LeftTrigger" => "LT",
                    "Gamepad_RightTrigger" => "RT",
                    "Gamepad_LeftThumbstick" => "L3",
                    "Gamepad_RightThumbstick" => "R3",
                    "Gamepad_Special_Left" => "Back",
                    "Gamepad_Special_Right" => "Start",
                    _ => "",
                };
            }
            return n switch
            {
                "Enter" => "回车", "Escape" => "Esc", "BackSpace" => "退格", "SpaceBar" => "空格",
                "Tab" => "Tab", "PageUp" => "PageUp", "PageDown" => "PageDown",
                "Home" => "Home", "End" => "End", "Insert" => "Insert", "Delete" => "Delete",
                "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
                "LeftShift" => "左Shift", "RightShift" => "右Shift",
                "LeftControl" => "左Ctrl", "RightControl" => "右Ctrl", "LeftAlt" => "左Alt", "RightAlt" => "右Alt",
                "LeftMouseButton" => "鼠标左键", "RightMouseButton" => "鼠标右键", "MiddleMouseButton" => "鼠标中键",
                _ when n.Length == 1 && char.IsLetterOrDigit(n[0]) => n.ToUpperInvariant(),
                _ when n.Length == 2 && n[0] == 'F' && char.IsDigit(n[1]) => n,
                _ => "",
            };
        }
        catch { return ""; }
    }

    internal static bool AcquireIsolation(object? owner)
    {
        if (!_alive || owner is not GSUIPage page) return false;
        try
        {
            if (page.GetIsBlockInput()) return true; // already isolated by someone else; never release theirs
            if (_blocked != null) return ReferenceEquals(_blocked, page);
            page.SetBlockInput(EBlockInputReason.Manual, true);
            if (!page.GetIsBlockInput()) return false;
            _blocked = page;
            return true;
        }
        catch (Exception ex)
        {
            FailureLog.Report("page-help", PageHelpAction.ActionId, "acquire-isolation", ex, "不朗读，保留原输入");
            return false;
        }
    }

    internal static void ReleaseIsolation(object? owner)
    {
        if (_blocked == null || !ReferenceEquals(_blocked, owner)) return;
        ReleaseOwnedBlock();
    }

    static void ReleaseOwnedBlock()
    {
        var page = _blocked;
        _blocked = null;
        if (page == null) return;
        try { page.SetBlockInput(EBlockInputReason.Manual, false); }
        catch (Exception ex) { FailureLog.Report("page-help", PageHelpAction.ActionId, "release-isolation", ex, "page destroyed; reference dropped"); }
    }
}
