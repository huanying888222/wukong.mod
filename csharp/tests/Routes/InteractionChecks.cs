using System.Collections.Generic;
using WkAccess.Core.Exploration;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class InteractionChecks
{
    public static void Run()
    {
        var words = new List<string?>();
        var results = new List<string>();
        var state = new InteractionState(ReaderChecks.Labels, words.Add, results.Add);
        var a = new NearbyId(1, "one", 1);
        var b = new NearbyId(1, "two", 1);
        void Locked() => state.Show(a, "宝箱", "打开", false, "需要钥匙", 0);
        Locked();
        Locked();
        Require(words.Count == 1 && words[0] == "宝箱\n打开\n暂不可交互\n需要钥匙", "stationary hint repeated or incomplete");
        state.Show(a, "宝箱", "打开", true, "", 2);
        Require(words[1] == "宝箱\n打开\n需按住2秒\n可交互", "old conditions stayed after unlock");
        long first = state.Begin(a, true)!.Value;
        Require(state.Begin(a, true) == null && words[^1] == "开始按住", "hold repeated");
        state.Remaining(a, first, 1.2);
        state.Remaining(a, first, 1.1);
        Require(words.Count == 4 && words[^1] == "剩余2秒", "duplicate or rounded-down timing");
        state.End(a, first, true);
        state.Result(a, first, true);
        Require(!state.Holding && results.Count == 0 && words[^1] == "按住中断", "release reported success");
        long second = state.Begin(a, true)!.Value;
        state.End(a, first, false);
        Require(state.Holding, "previous attempt interrupted a new hold");
        state.Show(b, "药材", "采集", true, "", 1);
        Require(words[^2] == null && words[^1] == "药材\n采集\n需按住1秒\n可交互", "adjacent target inherited a condition");
        long third = state.Begin(b, true)!.Value;
        state.End(a, second, false);
        state.Result(a, second, true);
        Require(state.Holding && results.Count == 0, "previous actor resolved the new one");
        state.Remaining(b, third, 0);
        Require(state.Holding && results.Count == 0, "hold timer took the place of a native input-end event");
        state.End(b, third, false);
        Require(words[^1] == "输入结束" && results.Count == 0, "input finish reported a reward");
        state.Result(b, third, true);
        state.Result(b, third, true);
        Require(results.Count == 1 && results[0] == "交互成功", "confirmed result lost or duplicated");
        state.Clear();
        state.Result(b, third, false);
        Require(words[^1] == null && results.Count == 1 && !state.Current.HasValue, "stale result after leaving");

        var timed = new NearbyId(2, "timer", 1);
        state.Show(timed, "请按住交互操作", "", true, "", 0, limited: true);
        long qte = state.Begin(timed, false)!.Value;
        int count = words.Count;
        state.Remaining(timed, qte, double.NaN);
        state.Remaining(timed, qte, -1);
        Require(words.Count == count, "unknown time announced");
        state.Remaining(timed, qte, .5);
        state.Remaining(timed, qte, 0);
        state.Remaining(timed, qte, 2);
        Require(words[^2] == "剩余1秒" && words[^1] == "限时输入结束" && results.Count == 1,
            "countdown invented a result or restarted");
        state.Result(timed, qte, false, "缺少道具");
        Require(results.Count == 2 && results[1] == "交互失败\n缺少道具", "explicit failure missing");
    }
}
