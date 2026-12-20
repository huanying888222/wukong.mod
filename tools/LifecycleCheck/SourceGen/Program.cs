using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace WkAccess.LifecycleCheck.SourceGen;

internal static class Program
{
    const string ModMainRel = @"csharp\WkAccess\ModMain.cs";
    const string GameFrameTickRel = @"csharp\WkAccess\A11yMod\GameFrameTick.cs";
    const string BuildInfoRel = @"csharp\WkAccess\BuildInfo.cs";
    const string PatchRel = @"csharp\WkAccess\A11yMod\Patches\GameFrameTickPatch.cs";

    static int Main(string[] args)
    {
        try
        {
            string? repo = null, output = null;
            for (int i = 0; i < args.Length;)
            {
                if (args[i] == "--repo" && i + 1 < args.Length) { repo = args[++i]; i++; }
                else if (args[i] == "--output" && i + 1 < args.Length) { output = args[++i]; i++; }
                else { Fail("无法识别的参数：" + args[i]); return 1; }
            }
            if (string.IsNullOrEmpty(repo) || string.IsNullOrEmpty(output))
            {
                Fail("用法：LifecycleSourceGen --repo <仓库根> --output <生成目录>");
                return 1;
            }
            repo = Path.GetFullPath(repo);
            output = Path.GetFullPath(output);

            string modMainPath = Path.Combine(repo, ModMainRel);
            string tickPath = Path.Combine(repo, GameFrameTickRel);
            string buildInfoPath = Path.Combine(repo, BuildInfoRel);
            string patchPath = Path.Combine(repo, PatchRel);
            Directory.CreateDirectory(output);
            // 失败时不能留下上一次的生成物被编译器继续使用；先删除，再检查源码和提取。
            foreach (string stale in new[]
                     {
                         Path.Combine(output, "ModBridge.g.cs"),
                         Path.Combine(output, "LifecycleSourceInfo.g.cs"),
                         Path.Combine(output, "ExtractionManifest.txt"),
                     })
            {
                if (File.Exists(stale)) File.Delete(stale);
            }
            foreach (string path in new[] { modMainPath, tickPath, buildInfoPath, patchPath })
            {
                if (!File.Exists(path))
                {
                    Fail("找不到正式源码：" + path);
                    return 1;
                }
            }

            string modMain = File.ReadAllText(modMainPath, Encoding.UTF8);
            string tickText = File.ReadAllText(tickPath, Encoding.UTF8);
            string buildInfoText = File.ReadAllText(buildInfoPath, Encoding.UTF8);
            string patchText = File.ReadAllText(patchPath, Encoding.UTF8);

            var parseOptions = CSharpParseOptions.Default
                .WithLanguageVersion(LanguageVersion.Latest)
                .WithPreprocessorSymbols("WKA_STABLE");
            var tree = CSharpSyntaxTree.ParseText(modMain, parseOptions, ModMainRel, Encoding.UTF8);
            var root = tree.GetCompilationUnitRoot();
            if (root.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                Fail("ModMain.cs 语法树存在解析错误，无法可靠提取。");
                return 1;
            }

            var ns = root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>()
                .FirstOrDefault(n => n.Name.ToString() == "WkAccess");
            if (ns == null) { Fail("找不到 namespace WkAccess。"); return 1; }
            var cls = ns.Members.OfType<ClassDeclarationSyntax>()
                .SingleOrDefault(c => c.Identifier.ValueText == "WkAccess");
            if (cls == null) { Fail("在 namespace WkAccess 下找不到唯一的 class WkAccess。"); return 1; }

            var harmonyIdField = RequireField(cls, "HarmonyId", "class WkAccess")!;
            var legacyField = RequireField(cls, "LegacyHarmonyIds", "class WkAccess", required: false);
            var harmonyField = RequireField(cls, "_harmony", "class WkAccess")!;
            if (!IsStatic(harmonyField)) { Fail("字段 _harmony 不是 static，无法作为正式 Harmony 实例执行卸载。"); return 1; }
            if (!IsStatic(harmonyIdField) && !harmonyIdField.Modifiers.Any(SyntaxKind.ConstKeyword))
            {
                Fail("字段 HarmonyId 既不是 static 也不是 const，无法在桥接中取得正式 ID。");
                return 1;
            }
            if (legacyField != null && !IsStatic(legacyField))
            {
                Fail("字段 LegacyHarmonyIds 不是 static，无法在桥接中取得历史 ID。");
                return 1;
            }

            var init = RequireMethod(cls, "Init");
            var deinit = RequireMethod(cls, "DeInit");

            var reset = RequireSchedulerCall(init, "Reset", "Init");
            var start = RequireSchedulerCall(init, "StartDriver", "Init");
            if (reset.Line >= start.Line)
            {
                Fail("Init 中 GameFrameTick.Reset() 不在 StartDriver() 之前，无法按正式入口顺序核对。");
                return 1;
            }
            var stop = RequireSchedulerCall(deinit, "StopPump", "DeInit");
            var unload = RequireUnpatchCall(deinit);

            string bridge = BuildBridge(
                harmonyIdField, legacyField, harmonyField,
                reset, start, stop, unload);
            string readme = BuildSourceInfo(
                modMainPath, tickPath, buildInfoPath, patchPath,
                harmonyIdField, legacyField, harmonyField,
                reset, start, stop, unload);
            string manifest = BuildManifest(
                modMainPath, tickPath, buildInfoPath, patchPath,
                harmonyIdField, legacyField, harmonyField,
                reset, start, stop, unload);

            File.WriteAllText(Path.Combine(output, "ModBridge.g.cs"), bridge, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, "LifecycleSourceInfo.g.cs"), readme, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, "ExtractionManifest.txt"), manifest, new UTF8Encoding(false));
            Console.WriteLine($"LifecycleCheck 源码提取成功：HarmonyId 行 {LineOf(harmonyIdField)}，"
                              + $"卸载语句行 {unload.Line}，重置行 {reset.Line}，启动行 {start.Line}，停止行 {stop.Line}");
            return 0;
        }
        catch (ExtractionException e)
        {
            Fail(e.Message);
            return 1;
        }
        catch (Exception e)
        {
            Fail(e.GetType().Name + ": " + e.Message);
            return 1;
        }
    }

    static void Fail(string message)
    {
        Console.Error.WriteLine("源码提取失败：" + message);
    }

    static bool IsStatic(FieldDeclarationSyntax field)
    {
        return field.Modifiers.Any(SyntaxKind.StaticKeyword);
    }

    static FieldDeclarationSyntax? RequireField(
        ClassDeclarationSyntax cls, string name, string owner, bool required = true)
    {
        var matches = cls.Members.OfType<FieldDeclarationSyntax>()
            .Where(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name))
            .ToList();
        if (matches.Count == 0)
        {
            if (required) throw new ExtractionException($"{owner} 中找不到字段 {name}。");
            return null;
        }
        if (matches.Count != 1)
            throw new ExtractionException($"{owner} 中字段 {name} 出现 {matches.Count} 次，无法确定实际定义。");
        var field = matches[0];
        if (field.Declaration.Variables.Count != 1)
            throw new ExtractionException($"{owner} 中字段 {name} 与其它变量写在同一份声明里，无法安全复制。");
        return field;
    }

    static MethodDeclarationSyntax RequireMethod(ClassDeclarationSyntax cls, string name)
    {
        var matches = cls.Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == name)
            .ToList();
        if (matches.Count == 0) throw new ExtractionException($"class WkAccess 中找不到方法 {name}。");
        if (matches.Count != 1) throw new ExtractionException($"class WkAccess 中存在 {matches.Count} 个 {name}，无法确定实际入口。");
        var method = matches[0];
        if (method.ParameterList.Parameters.Count != 0)
            throw new ExtractionException($"{name} 不是无参方法，无法作为测试使用的正式入口。");
        if (method.TypeParameterList != null)
            throw new ExtractionException($"{name} 是泛型方法，无法作为测试使用的正式入口。");
        if (method.Modifiers.Any(SyntaxKind.StaticKeyword))
            throw new ExtractionException($"{name} 是静态方法，和当前生命周期入口不符。");
        if (!method.Modifiers.Any(SyntaxKind.PublicKeyword) || method.ReturnType is not PredefinedTypeSyntax ret
            || !ret.Keyword.IsKind(SyntaxKind.VoidKeyword))
            throw new ExtractionException($"{name} 必须是 public void 生命周期入口。");
        if (method.Body == null)
            throw new ExtractionException($"{name} 没有块体，无法提取实际语句。");
        return method;
    }

    static ExtractedCall RequireSchedulerCall(
        MethodDeclarationSyntax method, string callName, string methodName)
    {
        var invocations = method.Body!.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(i => InvokedName(i) == callName)
            .ToList();
        if (invocations.Count == 0)
            throw new ExtractionException($"{methodName} 中找不到对 {callName} 的真实调用。");
        if (invocations.Count > 1)
        {
            string lines = string.Join("、", invocations.Select(i => LineOf(i).ToString()));
            throw new ExtractionException($"{methodName} 中存在多个 {callName} 调用（行 {lines}），无法确定要执行的入口。");
        }
        var inv = invocations[0];
        if (!(inv.Expression is MemberAccessExpressionSyntax receiver) || receiver.Name.Identifier.ValueText != callName)
            throw new ExtractionException($"{methodName} 中 {callName} 调用的接收对象无法识别（必须是 GameFrameTick.{callName}）。");
        if (!(receiver.Expression is IdentifierNameSyntax id) || id.Identifier.ValueText != "GameFrameTick")
            throw new ExtractionException($"{methodName} 中 {callName} 调用来自无法识别的接收对象：{receiver.Expression}。");
        if (inv.ArgumentList.Arguments.Count != 0)
            throw new ExtractionException($"{methodName} 中 GameFrameTick.{callName} 带有参数，和预期入口不符。");
        RequireDirectStatement(inv, method, methodName, callName);
        RejectUnsupportedStructure(method, inv, methodName);
        return ToExtractedCall(inv, methodName);
    }

    static ExtractedCall RequireUnpatchCall(MethodDeclarationSyntax deinit)
    {
        var invocations = deinit.Body!.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(i => InvokedName(i) == "UnpatchAll")
            .ToList();
        if (invocations.Count == 0)
            throw new ExtractionException("DeInit 中找不到对 UnpatchAll 的真实调用；不能拿旧提取物或初始化里的调用代替。");
        if (invocations.Count > 1)
        {
            string lines = string.Join("、", invocations.Select(i => LineOf(i).ToString()));
            throw new ExtractionException($"DeInit 中存在多个 UnpatchAll 调用（行 {lines}），无法确定实际卸载动作。");
        }
        var inv = invocations[0];
        if (!(inv.Expression is MemberAccessExpressionSyntax member))
            throw new ExtractionException("DeInit 中 UnpatchAll 调用没有可识别的接收对象。");
        if (member.Name.Identifier.ValueText != "UnpatchAll")
            throw new ExtractionException("DeInit 中找到了 UnpatchAll 调用，但成员名无法识别。");
        bool receiverOk =
            member.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == "_harmony"
            || member.Expression is MemberAccessExpressionSyntax self
               && self.Expression is ThisExpressionSyntax
               && self.Name.Identifier.ValueText == "_harmony";
        if (!receiverOk)
            throw new ExtractionException($"DeInit 中 UnpatchAll 的接收对象无法识别：{member.Expression}。只接受 _harmony 或 this._harmony。");
        if (inv.ArgumentList.Arguments.Count > 1)
            throw new ExtractionException("DeInit 中 UnpatchAll 的参数超过一个，无法原样执行。");
        if (inv.ArgumentList.Arguments.Count == 1)
        {
            var arg = inv.ArgumentList.Arguments[0].Expression;
            if (!(arg is IdentifierNameSyntax argId) || argId.Identifier.ValueText != "HarmonyId")
                throw new ExtractionException($"DeInit 中 UnpatchAll 的参数无法识别：{arg}。只接受无参或 HarmonyId。");
        }
        RequireDirectStatement(inv, deinit, "DeInit", "UnpatchAll");
        RejectUnsupportedStructure(deinit, inv, "DeInit");
        return ToExtractedCall(inv, "DeInit");
    }

    static void RequireDirectStatement(
        InvocationExpressionSyntax inv, MethodDeclarationSyntax method, string methodName, string callName)
    {
        var stmt = inv.Ancestors().OfType<ExpressionStatementSyntax>().FirstOrDefault();
        if (stmt == null || stmt.Expression != inv)
            throw new ExtractionException($"{methodName} 中 {callName} 调用不是独立的表达式语句，无法忠实地只提取该语句。");
        if (stmt.Parent != method.Body)
            throw new ExtractionException($"{methodName} 中 {callName} 调用位于分支、循环、try 或其它块内，不是方法体的直接语句。");
    }

    static void RejectUnsupportedStructure(
        MethodDeclarationSyntax method, InvocationExpressionSyntax inv, string methodName)
    {
        // 桥接代码只复制字段和一条调用，不能把原方法里的局部变量错绑到同名字段或类型。
        var names = inv.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Select(n => n.Identifier.ValueText).ToHashSet(StringComparer.Ordinal);
        foreach (var declaration in method.Body!.DescendantNodes().Where(n => BelongsToMethodBody(n, method)))
        {
            string? name = declaration switch
            {
                VariableDeclaratorSyntax variable => variable.Identifier.ValueText,
                SingleVariableDesignationSyntax designation => designation.Identifier.ValueText,
                _ => null
            };
            if (name is "_harmony" or "HarmonyId" or "GameFrameTick" && names.Contains(name))
                throw new ExtractionException($"{methodName} 中局部变量 {name} 遮蔽正式名称（行 {LineOf(declaration)}），不能单独提取调用。");
        }
        var localFunctions = method.Body!.DescendantNodes().OfType<LocalFunctionStatementSyntax>().ToList();
        if (localFunctions.Count > 0)
            throw new ExtractionException($"{methodName} 含局部函数（行 {string.Join("、", localFunctions.Select(LineOf))}），无法确认待提取语句不会被局部函数包裹或替代。");
        var returns = method.Body.DescendantNodes().OfType<ReturnStatementSyntax>()
            .Where(r => r.SpanStart < inv.SpanStart && BelongsToMethodBody(r, method))
            .ToList();
        if (returns.Count > 0)
            throw new ExtractionException($"{methodName} 在待提取语句之前存在提前返回（行 {string.Join("、", returns.Select(LineOf))}），提取单条语句不能忠实代表正式执行路径。");
        var throws = method.Body.DescendantNodes().OfType<ThrowStatementSyntax>()
            .Where(t => t.SpanStart < inv.SpanStart && BelongsToMethodBody(t, method))
            .ToList();
        if (throws.Count > 0)
            throw new ExtractionException($"{methodName} 在待提取语句之前存在 throw（行 {string.Join("、", throws.Select(LineOf))}），提取单条语句不能忠实代表正式执行路径。");
        var gotos = method.Body.DescendantNodes().OfType<GotoStatementSyntax>()
            .Where(g => g.SpanStart < inv.SpanStart && BelongsToMethodBody(g, method))
            .ToList();
        if (gotos.Count > 0)
            throw new ExtractionException($"{methodName} 在待提取语句之前存在 goto（行 {string.Join("、", gotos.Select(LineOf))}），提取单条语句不能忠实代表正式执行路径。");
    }

    static bool BelongsToMethodBody(SyntaxNode node, MethodDeclarationSyntax method)
    {
        foreach (var ancestor in node.Ancestors())
        {
            if (ancestor is AnonymousFunctionExpressionSyntax || ancestor is LocalFunctionStatementSyntax) return false;
            if (ancestor == method) return true;
        }
        return false;
    }

    static string? InvokedName(InvocationExpressionSyntax inv)
    {
        return inv.Expression switch
        {
            MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
            IdentifierNameSyntax i => i.Identifier.ValueText,
            MemberBindingExpressionSyntax b => b.Name.Identifier.ValueText,
            _ => null,
        };
    }

    static int LineOf(SyntaxNode node)
    {
        return node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    }

    static ExtractedCall ToExtractedCall(InvocationExpressionSyntax inv, string methodName)
    {
        var stmt = inv.Ancestors().OfType<ExpressionStatementSyntax>().First();
        return new ExtractedCall(stmt, stmt.ToString().Trim(), LineOf(inv), methodName);
    }

    static string BuildBridge(
        FieldDeclarationSyntax harmonyIdField,
        FieldDeclarationSyntax? legacyField,
        FieldDeclarationSyntax harmonyField,
        ExtractedCall reset,
        ExtractedCall start,
        ExtractedCall stop,
        ExtractedCall unload)
    {
        var fields = new List<FieldDeclarationSyntax> { harmonyIdField };
        if (legacyField != null) fields.Add(legacyField);
        fields.Add(harmonyField);
        fields = fields.OrderBy(f => f.SpanStart).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("// 由 tools\\LifecycleCheck\\SourceGen 按语法树从 csharp\\WkAccess\\ModMain.cs 提取。");
        sb.AppendLine("// 字段与卸载/停止/启动/复位语句来自正式方法体，请勿手工编辑。");
        sb.AppendLine("using System;");
        sb.AppendLine("using HarmonyLib;");
        sb.AppendLine("using WkAccess.A11yMod;");
        sb.AppendLine("");
        sb.AppendLine("namespace WkAccess;");
        sb.AppendLine("");
        sb.AppendLine("public static class LifecycleBridge");
        sb.AppendLine("{");
        foreach (var field in fields)
        {
            sb.AppendLine("    // 提取自 ModMain.cs 行 " + LineOf(field) + " 的实际字段定义。");
            sb.AppendLine("    " + field.ToString().Trim());
        }
        sb.AppendLine("");
        sb.AppendLine("    public static Harmony TestHarmony => _harmony;");
        sb.AppendLine("    public static string TestHarmonyId => HarmonyId;");
        if (legacyField != null)
            sb.AppendLine("    public static string[] TestLegacyHarmonyIds => LegacyHarmonyIds;");
        sb.AppendLine("");
        sb.AppendLine("    // 提取自 Init/DeInit 的真实入口语句。");
        sb.AppendLine("    public static void RunInitReset()");
        sb.AppendLine("    {");
        sb.AppendLine("        " + reset.Statement);
        sb.AppendLine("    }");
        sb.AppendLine("");
        sb.AppendLine("    public static void RunInitStartDriver()");
        sb.AppendLine("    {");
        sb.AppendLine("        " + start.Statement);
        sb.AppendLine("    }");
        sb.AppendLine("");
        sb.AppendLine("    public static void RunDeInitStopPump()");
        sb.AppendLine("    {");
        sb.AppendLine("        " + stop.Statement);
        sb.AppendLine("    }");
        sb.AppendLine("");
        sb.AppendLine("    public static void RunDeInitUnpatchAll()");
        sb.AppendLine("    {");
        sb.AppendLine("        " + unload.Statement);
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    static string BuildSourceInfo(
        string modMainPath,
        string tickPath,
        string buildInfoPath,
        string patchPath,
        FieldDeclarationSyntax harmonyIdField,
        FieldDeclarationSyntax? legacyField,
        FieldDeclarationSyntax harmonyField,
        ExtractedCall reset,
        ExtractedCall start,
        ExtractedCall stop,
        ExtractedCall unload)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("// 构建时记录实际参与编译/提取的正式源码路径与 SHA256，运行前由 SourceGuard 核对。");
        sb.AppendLine("namespace WkAccess.LifecycleCheck;");
        sb.AppendLine("");
        sb.AppendLine("public static class LifecycleSourceInfo");
        sb.AppendLine("{");
        sb.AppendLine("    public const string ModMainPath = " + Literal(ModMainRel) + ";");
        sb.AppendLine("    public const string GameFrameTickPath = " + Literal(GameFrameTickRel) + ";");
        sb.AppendLine("    public const string BuildInfoPath = " + Literal(BuildInfoRel) + ";");
        sb.AppendLine("    public const string PatchPath = " + Literal(PatchRel) + ";");
        sb.AppendLine("    public const string ModMainSha256 = " + Literal(Sha256(modMainPath)) + ";");
        sb.AppendLine("    public const string GameFrameTickSha256 = " + Literal(Sha256(tickPath)) + ";");
        sb.AppendLine("    public const string BuildInfoSha256 = " + Literal(Sha256(buildInfoPath)) + ";");
        sb.AppendLine("    public const string PatchSha256 = " + Literal(Sha256(patchPath)) + ";");
        sb.AppendLine("    public const int HarmonyIdLine = " + LineOf(harmonyIdField) + ";");
        sb.AppendLine("    public const string HarmonyIdDeclaration = " + Literal(Display(harmonyIdField.ToString().Trim())) + ";");
        if (legacyField != null)
        {
            sb.AppendLine("    public const int LegacyHarmonyIdsLine = " + LineOf(legacyField) + ";");
            sb.AppendLine("    public const string LegacyHarmonyIdsDeclaration = " + Literal(Display(legacyField.ToString().Trim())) + ";");
        }
        else
        {
            sb.AppendLine("    public const int LegacyHarmonyIdsLine = 0;");
            sb.AppendLine("    public const string LegacyHarmonyIdsDeclaration = \"\";");
        }
        sb.AppendLine("    public const int HarmonyFieldLine = " + LineOf(harmonyField) + ";");
        sb.AppendLine("    public const string HarmonyFieldDeclaration = " + Literal(Display(harmonyField.ToString().Trim())) + ";");
        sb.AppendLine("    public const int InitResetLine = " + reset.Line + ";");
        sb.AppendLine("    public const string InitResetStatement = " + Literal(Display(reset.Statement)) + ";");
        sb.AppendLine("    public const int InitStartDriverLine = " + start.Line + ";");
        sb.AppendLine("    public const string InitStartDriverStatement = " + Literal(Display(start.Statement)) + ";");
        sb.AppendLine("    public const int DeInitStopPumpLine = " + stop.Line + ";");
        sb.AppendLine("    public const string DeInitStopPumpStatement = " + Literal(Display(stop.Statement)) + ";");
        sb.AppendLine("    public const int DeInitUnpatchLine = " + unload.Line + ";");
        sb.AppendLine("    public const string DeInitUnpatchStatement = " + Literal(Display(unload.Statement)) + ";");
        sb.AppendLine("}");
        return sb.ToString();
    }

    static string BuildManifest(
        string modMainPath,
        string tickPath,
        string buildInfoPath,
        string patchPath,
        FieldDeclarationSyntax harmonyIdField,
        FieldDeclarationSyntax? legacyField,
        FieldDeclarationSyntax harmonyField,
        ExtractedCall reset,
        ExtractedCall start,
        ExtractedCall stop,
        ExtractedCall unload)
    {
        var sb = new StringBuilder();
        sb.AppendLine("LifecycleCheck 源码提取清单");
        sb.AppendLine("来源：" + ModMainRel + " SHA256=" + Sha256(modMainPath));
        sb.AppendLine("链接编译：" + GameFrameTickRel + " SHA256=" + Sha256(tickPath));
        sb.AppendLine("链接编译：" + BuildInfoRel + " SHA256=" + Sha256(buildInfoPath));
        sb.AppendLine("只核对：" + PatchRel + " SHA256=" + Sha256(patchPath));
        sb.AppendLine("字段 HarmonyId（行 " + LineOf(harmonyIdField) + "）：" + Display(harmonyIdField.ToString().Trim()));
        if (legacyField != null)
            sb.AppendLine("字段 LegacyHarmonyIds（行 " + LineOf(legacyField) + "）：" + Display(legacyField.ToString().Trim()));
        sb.AppendLine("字段 _harmony（行 " + LineOf(harmonyField) + "）：" + Display(harmonyField.ToString().Trim()));
        sb.AppendLine("Init.Reset（行 " + reset.Line + "）：" + Display(reset.Statement));
        sb.AppendLine("Init.StartDriver（行 " + start.Line + "）：" + Display(start.Statement));
        sb.AppendLine("DeInit.StopPump（行 " + stop.Line + "）：" + Display(stop.Statement));
        sb.AppendLine("DeInit.UnpatchAll（行 " + unload.Line + "）：" + Display(unload.Statement));
        sb.AppendLine($"DeInit.UnpatchAll.Span={unload.StatementNode.SpanStart},{unload.StatementNode.Span.Length}");
        sb.AppendLine("校验结果：通过");
        return sb.ToString();
    }

    static string Sha256(string path)
    {
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    }

    static string Literal(string value)
    {
        return "@\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static string Display(string statement)
    {
        return System.Text.RegularExpressions.Regex.Replace(statement.Trim(), @"\s+", " ");
    }

    sealed class ExtractionException : Exception
    {
        public ExtractionException(string message) : base(message) { }
    }

    sealed record ExtractedCall(
        ExpressionStatementSyntax StatementNode, string Statement, int Line, string MethodName);
}
