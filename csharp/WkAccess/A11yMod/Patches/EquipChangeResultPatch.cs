using System.Reflection;
using CsB1;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// AD659 05：仅处理穿卸两种结算，覆盖披挂页面的原生分发及旧版生成闭包，不抄 MenuResults 的全事件表、Tick 或其它菜单结果。
/// CSRpc 的生成回调在完成时回收消息，因此前缀在回调体内立即解码标量交策略层投游戏线程；
/// 不发送请求、不改返回、不碰随身物品/法术/天赋等其他结果。
/// </summary>
internal static class EquipChangeResultPatch
{
    internal readonly struct Receipt
    {
        internal readonly int Session;
        internal readonly EquipChangeOperation Operation;
        internal readonly ulong Uid;
        internal Receipt(int session, EquipChangeOperation operation, ulong uid)
            => (Session, Operation, Uid) = (session, operation, uid);
    }

    internal static void Apply(Harmony harmony)
    {
        // UIEquipMain → SwitchWearEquip → RequestActorWearEquip 使用原生异步请求，
        // 与下方生成闭包不同。两条路径共用穿戴基线，不允许同一变化读两次。
        try
        {
            var target = AccessTools.Method(typeof(CSRpc), nameof(CSRpc.InvokeRpcCallBack),
                new[] { typeof(CSRpcAsyncRequest), typeof(bool) });
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(EquipChangeResultPatch), nameof(UiPrefix)),
                postfix: new HarmonyMethod(typeof(EquipChangeResultPatch), nameof(Postfix)));
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 披挂结算入口挂载失败: " + ex.GetType().Name);
        }
        int ok = 0;
        try
        {
            var nested = typeof(CsB1.CSRpc).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            foreach (var type in nested)
            {
                foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public
                                                            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    EquipChangeOperation? operation = OperationFromGeneratedName(method.Name);
                    if (!operation.HasValue) continue;
                    var parameters = method.GetParameters();
                    if (parameters.Length != 3 || parameters[0].ParameterType != typeof(bool)) continue;
                    try
                    {
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(EquipChangeResultPatch), nameof(Prefix)),
                            postfix: new HarmonyMethod(typeof(EquipChangeResultPatch), nameof(Postfix)));
                        ok++;
                    }
                    catch (Exception ex)
                    {
                        A11yLog.Warning("[EquipChange] 挂 " + operation.Value + " 原生结算回调失败: " + ex.GetType().Name);
                    }
                }
            }
            A11yLog.Info("[EquipChange] 原生结算入口 " + ok + "/2");
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 枚举原生结算入口异常: " + ex.GetType().Name);
        }
    }

    static EquipChangeOperation? OperationFromGeneratedName(string name)
    {
        if (name.StartsWith("<CreateOnActorWearEquipCallBack>", StringComparison.Ordinal))
            return EquipChangeOperation.Wear;
        if (name.StartsWith("<CreateOnActorUnWearEquipCallBack>", StringComparison.Ordinal))
            return EquipChangeOperation.UnWear;
        return null;
    }

    // 原生体会调用 future 并回收请求。前缀只保存值，后缀才读取已更新的角色。
    static void Prefix(MethodBase __originalMethod, bool __0, object? __1, object? __2, out Receipt __state)
    {
        __state = default;
        try
        {
            int session = EquipChangeAnnouncer.Session;
            var operation = OperationFromGeneratedName(__originalMethod.Name);
            if (operation.HasValue && EquipChangeResultDecoder.TryDecodeSuccess(operation.Value, __0, __1, __2, out ulong uid))
                __state = new Receipt(session, operation.Value, uid);
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 原生结果前缀异常: " + ex.GetType().Name);
        }
    }

    static void UiPrefix(CSRpc __instance, CSRpcAsyncRequest __0, bool __1, out Receipt __state)
    {
        __state = default;
        try
        {
            if (!BM.GameState.IsInGame || __1 || __0 == null) return;
            var req = __0.CSMsgReq;
            if (req?.Head == null) return;
            bool wear = req.Head.Cmd == CSMsgCmd.CsCmdActorWearEquipReq;
            if (!wear && req.Head.Cmd != CSMsgCmd.CsCmdActorUnWearEquipReq) return;
            int session = EquipChangeAnnouncer.Session;
            var res = __0.CSMsgRes;
            if (res?.Head == null || req.Head.Txnid == 0 || req.Head.Txnid != res.Head.Txnid) return;
            if (res.Head.Cmd != (wear ? CSMsgCmd.CsCmdActorWearEquipRes : CSMsgCmd.CsCmdActorUnWearEquipRes)) return;
            var player = GSG.GamePlayer;
            if (player == null || !ReferenceEquals(__instance.GamePlayer, player)) return;
            var operation = wear ? EquipChangeOperation.Wear : EquipChangeOperation.UnWear;
            if (EquipChangeResultDecoder.TryDecodeSuccess(operation, false, req, res, out ulong uid))
                __state = new Receipt(session, operation, uid);
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 披挂结算读取失败: " + ex.GetType().Name);
        }
    }

    static void Postfix(Receipt __state)
    {
        if (__state.Uid != 0)
            EquipChangeAnnouncer.SubmitNativeResult(false, true, __state.Operation, __state.Uid, __state.Session);
    }
}
