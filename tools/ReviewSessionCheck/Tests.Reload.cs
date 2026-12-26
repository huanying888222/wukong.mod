using System.Reflection;
using WkAccess.A11y;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static object? StaticCall(Type type, string method, params object?[] args)
    {
        try
        {
            return type.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, args);
        }
        catch (TargetInvocationException ex)
        {
            throw new CheckFailed($"{type.Assembly.GetName().Name}.{method} 抛出 {ex.InnerException}");
        }
    }

    static T StaticGet<T>(Type type, string property)
    {
        try { return (T)type.GetProperty(property, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!; }
        catch (TargetInvocationException ex)
        {
            throw new CheckFailed($"{type.Assembly.GetName().Name}.{property} 抛出 {ex.InnerException}");
        }
    }

    static void RunReloadCases()
    {
        Case("H06-SameAppDomain-NewAssembly-Reload", () =>
        {
            string? pathA = Environment.GetEnvironmentVariable("REVIEW_SESSION_VARIANT_A");
            string? pathB = Environment.GetEnvironmentVariable("REVIEW_SESSION_VARIANT_B");
            Check.True(!string.IsNullOrEmpty(pathA) && File.Exists(pathA), "缺同域旧程序集变体 A: " + pathA);
            Check.True(!string.IsNullOrEmpty(pathB) && File.Exists(pathB), "缺同域新程序集变体 B: " + pathB);
            var asmA = Assembly.LoadFrom(pathA!);
            var asmB = Assembly.LoadFrom(pathB!);
            Check.True(!ReferenceEquals(asmA, asmB), "两变体必须是不同 Assembly 身份");
            Type a = asmA.GetType("WkAccess.A11y.SpeechHistory", true)!;
            Type b = asmB.GetType("WkAccess.A11y.SpeechHistory", true)!;
            Check.True(a != b, "同域新实例的 Type 不同");
            string dir = TestEnv.Dir("same-domain-assemblies");
            MonotonicClock.Set(600_000);

            StaticCall(a, "Init", dir);
            StaticCall(a, "Add", "旧实例甲");
            StaticCall(a, "Add", "旧实例乙");
            StaticCall(a, "Add", "旧实例丙");
            Check.Equal(3, StaticGet<int>(a, "Count"), "旧程序集写入3");

            // 关键是“新 Assembly 身份接管”：B 只能按 BCL 会话结构读取 A 写入的列表。
            StaticCall(b, "Init", dir);
            Check.Equal(3, StaticGet<int>(b, "Count"), "同域新实例 Init 后看到旧实例3条");
            Check.Sequence(new[] { "旧实例甲", "旧实例乙", "旧实例丙" },
                Enumerable.Range(0, 3).Select(i => (string?)StaticCall(b, "GetAt", i)), "新实例按旧到新读回内容");

            StaticCall(a, "Add", "旧回调晚到必须丢弃");
            Check.Equal(3, StaticGet<int>(b, "Count"), "新实例接管后旧 Add 不得改写");
            Check.Equal(0, StaticGet<int>(a, "Count"), "旧实例已非所有者，Count 自守为0");
            Check.Equal<object?>(null, StaticCall(a, "GetAt", 3), "旧实例 GetAt 不读新会话");

            StaticCall(b, "Add", "新实例丁");
            Check.Equal(4, StaticGet<int>(b, "Count"), "新实例可继续写");
            Check.Equal("新实例丁", StaticCall(b, "GetAt", 3), "新实例最新原文");
            Check.Equal<object?>(null, StaticCall(a, "GetAt", 3), "旧实例仍不能读");

            StaticCall(a, "Stop");
            Check.Equal(4, StaticGet<int>(b, "Count"), "旧程序集 Stop 不得清掉新所有者数据");
            StaticCall(b, "Add", "新实例戊");
            Check.Equal(5, StaticGet<int>(b, "Count"), "旧 Stop 后新实例仍可写");
            Check.Equal("新实例戊", StaticCall(b, "GetAt", 4), "新实例第五条");

            StaticCall(b, "Stop");
            Check.Equal(0, StaticGet<int>(b, "Count"), "新实例 Stop 后自身关闭");
            StaticCall(b, "Init", dir);
            Check.Equal(5, StaticGet<int>(b, "Count"), "同进程重新启用仍保住本次5条");
            Check.Equal("旧实例甲", StaticCall(b, "GetAt", 0), "最早原文保留");
            Check.Equal("新实例戊", StaticCall(b, "GetAt", 4), "最新原文保留");
            return $"A/B distinct assemblies in same process: A wrote3→B Init sees3→A stale Add/Count suppressed→B+2=5→A.Stop cannot clear→B still5";
        });

        Case("H07-RealCrossAppDomain-Empty", () =>
        {
            string? path = Environment.GetEnvironmentVariable("REVIEW_SESSION_DOMAIN_REPORT");
            Check.True(!string.IsNullOrEmpty(path) && File.Exists(path), "缺真实 AppDomain 探针报告: " + path);
            string text = File.ReadAllText(path!);
            Check.True(text.Contains("PASS H07-RealCrossAppDomain-Empty", StringComparison.Ordinal),
                "独立 AppDomain 探针未通过: " + text.Trim());
            string first = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return first.Trim();
        });
    }
}
