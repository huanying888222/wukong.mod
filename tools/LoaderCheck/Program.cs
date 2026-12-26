using System;
using System.IO;
using Mono.Cecil;

// Develop=1 rewrites the assembly before the mod constructor can run.
// Do not let desktop .NET resolve files that are absent in the game.
internal sealed class LoaderCheck : IAssemblyResolver
{
    public AssemblyDefinition Resolve(AssemblyNameReference name)
    {
        throw new FileNotFoundException("External assembly requested: " + name.Name + ".dll");
    }

    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        return Resolve(name);
    }

    public void Dispose() { }

    private static bool IsExternalValueType(TypeReference type)
    {
        return type.MetadataType == MetadataType.ValueType && !type.IsDefinition;
    }

    private static void ReportCandidates(ModuleDefinition module)
    {
        foreach (TypeDefinition type in module.GetTypes())
        {
            foreach (FieldDefinition field in type.Fields)
                if (field.HasConstant && IsExternalValueType(field.FieldType))
                    Console.WriteLine("[LoaderCheck] Check field " + field.FullName);

            foreach (MethodDefinition method in type.Methods)
                foreach (ParameterDefinition parameter in method.Parameters)
                    if (parameter.HasConstant && IsExternalValueType(parameter.ParameterType))
                        Console.WriteLine("[LoaderCheck] Check parameter " + method.FullName + " " + parameter.Name);
        }
    }

    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Usage: LoaderCheck.exe WkAccess.dll");
            return 2;
        }

        try
        {
            var options = new ReaderParameters { AssemblyResolver = new LoaderCheck() };
            using (var assembly = AssemblyDefinition.ReadAssembly(args[0], options))
            using (var buffer = new MemoryStream())
            {
                Console.WriteLine("[LoaderCheck] " + assembly.Name.FullName);
                ReportCandidates(assembly.MainModule);
                assembly.Name.Name += DateTime.Now.ToString("_yyyyMMdd_HHmmssffff");
                assembly.Write(buffer);
                Console.WriteLine("[LoaderCheck] PASS rewrite, bytes=" + buffer.Length);
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("[LoaderCheck] FAIL " + error);
            return 1;
        }
    }
}
