// 最小化的游戏环境模拟对象。
// 说明：
//   · FVector 只保留正式源码实际用到的 X/Y/Z 字段与三参数构造函数；
//   · GameState.CurrentMapName 在正式模组里是只读属性，离线检查时需要一个可写入的当前地图名。
// 不引入游戏 DLL，也不加载任何 Unreal/游戏宿主类型。

namespace WkAccess.BM.Navigation
{
    public struct FVector
    {
        public float X;
        public float Y;
        public float Z;

        public FVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
}

namespace WkAccess.BM
{
    internal static class GameState
    {
        public static string CurrentMapName { get; set; } = "";
    }
}
