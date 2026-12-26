global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using CSharpModBase;
global using b1;
global using UnrealEngine.Engine;
global using WkAccess.A11y;
global using WkAccess.A11yMod;
global using WkAccess.BM;
global using WkAccess.BM.Battle;
global using WkAccess.BM.Navigation;
global using WkAccess.BM.UI;
global using static WkAccess.BuildInfo;

namespace WkAccess
{
    internal static class BuildInfo
    {
        internal const string ModName = "WkAccess";
    }
}

namespace CSharpModBase
{
    public static class Common
    {
        // 测试 WkConfig 落盘只会在工具自己的 bin/.../KillCueCheckSandbox/WkAccess 下。
        public const string ModDir = "KillCueCheckSandbox";
    }
}
