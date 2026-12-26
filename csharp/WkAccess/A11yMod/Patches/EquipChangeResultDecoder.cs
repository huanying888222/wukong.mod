using System.Reflection;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// AD659 05：从生成的换装 RPC 结果回调实参里只取标量结果。成功必须是未超时、对应消息/Req/Res/Head
/// 都在、Head.Ret==0 且请求带非零 EquipUid；其余（失败、超时、缺项、非本操作）一律不接。
/// 回调参数会被回收，所以这里在原生回调体内立即解码，不保留 req/rsp 引用。
/// </summary>
internal static class EquipChangeResultDecoder
{
    static readonly BindingFlags InstanceMember = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    internal static string OperationName(EquipChangeOperation operation)
        => operation == EquipChangeOperation.Wear ? "ActorWearEquip" : "ActorUnWearEquip";

    internal static bool TryDecodeSuccess(EquipChangeOperation operation, bool timedOut,
        object? requestMessage, object? responseMessage, out ulong equipUid)
    {
        equipUid = 0;
        try
        {
            if (timedOut || requestMessage == null || responseMessage == null) return false;
            string op = OperationName(operation);
            object? requestBox = ReadMember(requestMessage, op);
            object? responseBox = ReadMember(responseMessage, op);
            if (requestBox == null || responseBox == null) return false;
            object? request = ReadMember(requestBox, "Req");
            object? response = ReadMember(responseBox, "Res");
            object? head = ReadMember(responseMessage, "Head");
            if (request == null || response == null || head == null) return false;
            object? code = ReadMember(head, "Ret");
            if (code == null || Convert.ToInt32(code) != 0) return false;
            object? rawUid = ReadMember(request, "EquipUid") ?? ReadMember(request, "Uid");
            if (rawUid == null) return false;
            equipUid = Convert.ToUInt64(rawUid);
            return equipUid != 0;
        }
        catch
        {
            equipUid = 0;
            return false;
        }
    }

    static object? ReadMember(object? target, string name)
    {
        if (target == null) return null;
        try
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var property = type.GetProperty(name, InstanceMember);
                if (property != null && property.GetIndexParameters().Length == 0)
                {
                    try { return property.GetValue(target); } catch { return null; }
                }
                var field = type.GetField(name, InstanceMember);
                if (field != null)
                {
                    try { return field.GetValue(target); } catch { return null; }
                }
            }
        }
        catch { }
        return null;
    }
}
