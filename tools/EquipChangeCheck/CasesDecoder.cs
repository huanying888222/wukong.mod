namespace EquipChangeCheck;

internal static partial class Program
{
    internal sealed class FakeHead { public ulong Txnid=123; public CsB1.CSMsgCmd Cmd; public int Ret { get; set; } }
    sealed class FakeWearReq { public ulong EquipUid { get; set; } }
    sealed class FakeUnWearReq { public ulong EquipUid { get; set; } }
    sealed class FakeRes { }
    internal sealed class FakeBox { public object? Req { get; set; } public object? Res { get; set; } }
    internal sealed class FakeMsg
    {
        public FakeBox? ActorWearEquip { get; set; }
        public FakeBox? ActorUnWearEquip { get; set; }
        public FakeHead? Head { get; set; }
    }

    static (FakeMsg Req, FakeMsg Res) WearMsg(ulong uid, int ret = 0, bool withRes = true, bool withHead = true)
    {
        var req = new FakeMsg
        {
            ActorWearEquip = new FakeBox { Req = new FakeWearReq { EquipUid = uid } },
            Head = withHead ? new FakeHead { Ret = ret } : null,
        };
        var res = new FakeMsg
        {
            ActorWearEquip = new FakeBox { Res = withRes ? new FakeRes() : null },
            Head = withHead ? new FakeHead { Ret = ret } : null,
        };
        return (req, res);
    }

    static void RegisterDecoderCases()
    {
        Add("D01", "解码：Wear 成功 ret=0 取到 EquipUid", "生成回调实参形状：未超时、Ret=0、Req/Res 在、EquipUid=777", p =>
        {
            var (req, res) = WearMsg(777);
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, false, req, res, out ulong uid);
            p.Eq("接受", "true", ok ? "true" : "false");
            p.Eq("UID", "777", uid.ToString());
        });

        Add("D02", "解码：非零 Ret 拒绝", "Ret=5 的 Wear 响应", p =>
        {
            var (req, res) = WearMsg(777, ret: 5);
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, false, req, res, out _);
            p.Eq("拒绝", "false", ok ? "true" : "false");
        });

        Add("D03", "解码：timeout 拒绝，即使 ret=0", "timedOut=true、其余形状正常", p =>
        {
            var (req, res) = WearMsg(777);
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, true, req, res, out _);
            p.Eq("拒绝", "false", ok ? "true" : "false");
        });

        Add("D04", "解码：Res 缺失拒绝", "Ret=0 但 ActorWearEquip.Res=null", p =>
        {
            var (req, res) = WearMsg(777, withRes: false);
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, false, req, res, out _);
            p.Eq("拒绝", "false", ok ? "true" : "false");
        });

        Add("D05", "解码：UnWear 成功", "UnWear 响应 Ret=0、EquipUid=888", p =>
        {
            var req = new FakeMsg { ActorUnWearEquip = new FakeBox { Req = new FakeUnWearReq { EquipUid = 888 } } };
            var res = new FakeMsg { ActorUnWearEquip = new FakeBox { Res = new FakeRes() }, Head = new FakeHead { Ret = 0 } };
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.UnWear, false, req, res, out ulong uid);
            p.Eq("接受", "true", ok ? "true" : "false");
            p.Eq("UID", "888", uid.ToString());
        });

        Add("D06", "解码：只认识对应操作消息", "实际响应只有 UnWear 盒，按 Wear 解码", p =>
        {
            var req = new FakeMsg { ActorUnWearEquip = new FakeBox { Req = new FakeUnWearReq { EquipUid = 888 } } };
            var res = new FakeMsg { ActorUnWearEquip = new FakeBox { Res = new FakeRes() }, Head = new FakeHead { Ret = 0 } };
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, false, req, res, out _);
            p.Eq("拒绝", "false", ok ? "true" : "false");
        });

        Add("D07", "解码：零 EquipUid 拒绝", "Wear 成功但 EquipUid=0", p =>
        {
            var (req, res) = WearMsg(0);
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, false, req, res, out _);
            p.Eq("拒绝", "false", ok ? "true" : "false");
        });

        Add("D08", "解码：缺 Head 拒绝", "Wear 成功形状但 Head=null", p =>
        {
            var (req, res) = WearMsg(777, withHead: false);
            bool ok = EquipChangeResultDecoder.TryDecodeSuccess(EquipChangeOperation.Wear, false, req, res, out _);
            p.Eq("拒绝", "false", ok ? "true" : "false");
        });
    }
}
