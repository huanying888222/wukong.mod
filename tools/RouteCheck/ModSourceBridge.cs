using System;
using System.Collections.Generic;
using System.Reflection;
using WkAccess.BM;
using WkAccess.BM.Navigation;

namespace RouteCheck;

/// <summary>
/// 用反射调用“从正式源码提取、参与编译”的 RouteFollower / AreasData 成员。
/// 方法名、参数类型与返回值都按正式源码的签名核对；缺任何一个都直接报工具执行失败，
/// 不会退回自己重写的简化算法。
/// </summary>
internal static class ModSourceBridge
{
    const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

    static readonly Type RouteFollowerType = typeof(RouteFollower);

    static readonly FieldInfo BundledPathsField = RequireField("_bundledPaths");
    static readonly FieldInfo BundledLoadedField = RequireField("_bundledLoaded");
    static readonly FieldInfo TestBundledPathFileField = RequirePublicField("TestBundledPathFile");
    static readonly FieldInfo TestBundledNarrowFileField = RequirePublicField("TestBundledNarrowFile");
    static readonly FieldInfo TestLastMatchedRouteField = RequirePublicField("TestLastMatchedRoute");
    static readonly FieldInfo TestLastMatchedReversedField = RequirePublicField("TestLastMatchedReversed");
    static readonly MethodInfo LoadBundledPathsMethod = RequirePublicMethod(
        "LoadBundledPaths",
        Type.EmptyTypes,
        typeof(void),
        "public static void LoadBundledPaths()");
    static readonly MethodInfo ParsePathFileMethod = RequireMethod(
        "ParsePathFile",
        new[] { typeof(string) },
        typeof(List<RouteFollower.CachedPath>),
        "static List<CachedPath> ParsePathFile(string filePath)");
    static readonly MethodInfo TryCacheRouteMethod = RequireMethod(
        "TryCacheRoute",
        new[] { typeof(FVector), typeof(FVector), typeof(List<FVector>).MakeByRefType() },
        typeof(bool),
        "static bool TryCacheRoute(FVector origin, FVector goal, out List<FVector> path)");
    static readonly MethodInfo EndpointHitMethod = RequireMethod(
        "EndpointHit",
        new[] { typeof(FVector), typeof(FVector), typeof(float) },
        typeof(bool),
        "static bool EndpointHit(FVector a, FVector b, float gateCm)");
    static readonly MethodInfo EndpointHitFixedMethod = RequireMethod(
        "EndpointHit",
        new[] { typeof(FVector), typeof(FVector) },
        typeof(bool),
        "static bool EndpointHit(FVector a, FVector b)");
    static readonly MethodInfo EndpointGateCmMethod = RequireMethod(
        "EndpointGateCm",
        new[] { typeof(float) },
        typeof(float),
        "static float EndpointGateCm(float lenCm)");
    static readonly MethodInfo DistanceCmMethod = RequireMethod(
        "DistanceCm",
        new[] { typeof(FVector), typeof(FVector) },
        typeof(float),
        "static float DistanceCm(FVector a, FVector b)");

    static readonly FieldInfo CacheMatchZCmField = RequireConstField("CacheMatchZCm");
    static readonly FieldInfo CacheMatchCmField = RequireConstField("CacheMatchCm");
    static readonly FieldInfo CacheGateRatioField = RequireConstField("CacheGateRatio");
    static readonly FieldInfo CacheMinGateCmField = RequireConstField("CacheMinGateCm");

    public static float CacheMatchCm => (float)CacheMatchCmField.GetValue(null)!;
    public static float CacheMatchZCm => (float)CacheMatchZCmField.GetValue(null)!;
    public static float CacheGateRatio => (float)CacheGateRatioField.GetValue(null)!;
    public static float CacheMinGateCm => (float)CacheMinGateCmField.GetValue(null)!;
    public static RouteFollower.CachedPath? LastMatchedRoute { get; private set; }
    public static bool LastMatchedReversed { get; private set; }

    static FieldInfo RequireField(string name)
    {
        var f = RouteFollowerType.GetField(name, PrivateStatic)
            ?? throw new ToolException($"提取的正式源码缺少字段 RouteFollower.{name}，工具停止运行。");
        return f;
    }

    static FieldInfo RequirePublicField(string name)
    {
        var f = RouteFollowerType.GetField(name, PublicStatic)
            ?? throw new ToolException($"提取的正式源码/离线替身缺少字段 RouteFollower.{name}，工具停止运行。");
        return f;
    }

    static FieldInfo RequireConstField(string name)
    {
        var f = RouteFollowerType.GetField(name, PrivateStatic)
            ?? throw new ToolException($"提取的正式源码缺少常量 RouteFollower.{name}，工具停止运行。");
        if (!f.IsLiteral)
            throw new ToolException($"提取的正式源码里 RouteFollower.{name} 不再是 const，工具停止运行。");
        return f;
    }

    static MethodInfo RequireMethod(string name, Type[] parameterTypes, Type returnType, string signature)
    {
        var m = RouteFollowerType.GetMethod(name, PrivateStatic, null, parameterTypes, null)
            ?? throw new ToolException($"提取的正式源码缺少方法 {signature}，工具停止运行。");
        if (m.ReturnType != returnType)
            throw new ToolException($"提取的正式源码里 {signature} 的返回类型与预期不一致，工具停止运行。");
        return m;
    }

    static MethodInfo RequirePublicMethod(string name, Type[] parameterTypes, Type returnType, string signature)
    {
        var m = RouteFollowerType.GetMethod(name, PublicStatic, null, parameterTypes, null)
            ?? throw new ToolException($"提取的正式源码缺少方法 {signature}，工具停止运行。");
        if (m.ReturnType != returnType)
            throw new ToolException($"提取的正式源码里 {signature} 的返回类型与预期不一致，工具停止运行。");
        return m;
    }

    public static void Verify()
    {
        // 访问静态字段会触发提取类型初始化；同时把关键成员再核对一遍，缺成员直接抛 ToolException。
        _ = GetRoutes();
        if (BundledLoadedField.GetValue(null) is not bool) throw new ToolException("提取的 RouteFollower._bundledLoaded 字段类型异常。");
        _ = TestBundledPathFileField;
        _ = TestBundledNarrowFileField;
        _ = TestLastMatchedRouteField;
        _ = TestLastMatchedReversedField;
        _ = LoadBundledPathsMethod;
        _ = CacheMatchCm;
        _ = CacheMatchZCm;
        _ = CacheGateRatio;
        _ = CacheMinGateCm;
    }

    public static List<RouteFollower.CachedPath> ParseRouteFile(string filePath)
    {
        try
        {
            var result = ParsePathFileMethod.Invoke(null, new object?[] { filePath });
            if (result is not List<RouteFollower.CachedPath> list)
                throw new ToolException("提取的 RouteFollower.ParsePathFile 返回值类型异常。");
            return list;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new ToolException($"调用提取的 RouteFollower.ParsePathFile 失败：{ex.InnerException.Message}", ex.InnerException);
        }
    }

    /// <summary>真实调用从正式源码提取的 LoadBundledPaths()，返回它实际填入 _bundledPaths 的路线。</summary>
    public static List<RouteFollower.CachedPath> LoadBundledPathsFromFile(string filePath)
    {
        var list = GetRoutes();
        list.Clear();
        BundledLoadedField.SetValue(null, false);
        TestBundledPathFileField.SetValue(null, filePath);
        try
        {
            LoadBundledPathsMethod.Invoke(null, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new ToolException($"调用提取的 RouteFollower.LoadBundledPaths 失败：{ex.InnerException.Message}", ex.InnerException);
        }
        return new List<RouteFollower.CachedPath>(list);
    }

    /// <summary>为读取行为用例隔离初始化路线列表、已加载标记和观察数据；组内重复加载不再调用它。</summary>
    public static void PrepareReaderLoad(string filePath, string narrowFilePath)
    {
        GetRoutes().Clear();
        BundledLoadedField.SetValue(null, false);
        TestBundledPathFileField.SetValue(null, filePath);
        TestBundledNarrowFileField.SetValue(null, narrowFilePath);
        TestObservations.Reset();
    }

    /// <summary>直接调用正式的 LoadBundledPaths()，不清空缓存，不重置已加载标记，也不重置观察数据。</summary>
    public static List<RouteFollower.CachedPath> InvokeLoadBundledPathsDirect()
    {
        try
        {
            LoadBundledPathsMethod.Invoke(null, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new ToolException($"调用提取的 RouteFollower.LoadBundledPaths 失败：{ex.InnerException.Message}", ex.InnerException);
        }
        return new List<RouteFollower.CachedPath>(GetRoutes());
    }

    public static void ResetReaderObservations() => TestObservations.Reset();

    public static IReadOnlyList<string> ReaderLogs => TestObservations.Logs;
    public static IReadOnlyList<string> ReaderSequence => TestObservations.Sequence;
    public static int NarrowParseCount => TestObservations.NarrowParseCount;
    public static int NarrowSetLinesCount => TestObservations.NarrowSetLinesCount;
    public static int NarrowSawRouteCount => TestObservations.NarrowSawRouteCount;

    public static bool NarrowThrow
    {
        get => TestObservations.NarrowThrow;
        set => TestObservations.NarrowThrow = value;
    }

    public static bool BundledLoaded
    {
        get => BundledLoadedField.GetValue(null) is bool value && value;
        set => BundledLoadedField.SetValue(null, value);
    }

    public static List<RouteFollower.CachedPath> GetRoutes()
    {
        if (BundledPathsField.GetValue(null) is not List<RouteFollower.CachedPath> list)
            throw new ToolException("提取的 RouteFollower._bundledPaths 字段类型异常。");
        return list;
    }

    public static void SetRoutes(IEnumerable<RouteFollower.CachedPath> routes)
    {
        var list = GetRoutes();
        list.Clear();
        list.AddRange(routes);
    }

    public static void SetCurrentMap(string mapName)
    {
        // 正式模组的 CurrentMapName 是只读属性；离线检查用同名的可写模拟属性代替游戏场景状态。
        GameState.CurrentMapName = mapName;
    }

    public static bool TryCacheRoute(FVector origin, FVector goal, out List<FVector> path)
    {
        TestLastMatchedRouteField.SetValue(null, null);
        TestLastMatchedReversedField.SetValue(null, false);
        var args = new object?[] { origin, goal, null };
        bool ok;
        try
        {
            ok = (bool)TryCacheRouteMethod.Invoke(null, args)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new ToolException($"调用提取的 RouteFollower.TryCacheRoute 失败：{ex.InnerException.Message}", ex.InnerException);
        }
        path = args[2] as List<FVector> ?? new List<FVector>();
        LastMatchedRoute = TestLastMatchedRouteField.GetValue(null) as RouteFollower.CachedPath;
        LastMatchedReversed = TestLastMatchedReversedField.GetValue(null) is bool reversed && reversed;
        return ok;
    }

    public static bool EndpointHit(FVector a, FVector b, float gateCm)
    {
        return (bool)EndpointHitMethod.Invoke(null, new object?[] { a, b, gateCm })!;
    }

    public static bool EndpointHitFixed(FVector a, FVector b)
    {
        return (bool)EndpointHitFixedMethod.Invoke(null, new object?[] { a, b })!;
    }

    public static float EndpointGateCm(float lenCm)
    {
        return (float)EndpointGateCmMethod.Invoke(null, new object?[] { lenCm })!;
    }

    public static float DistanceCm(FVector a, FVector b)
    {
        return (float)DistanceCmMethod.Invoke(null, new object?[] { a, b })!;
    }
}
