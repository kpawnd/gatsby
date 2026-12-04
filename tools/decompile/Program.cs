using System.Collections.Concurrent;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.TypeSystem;

string dll = args.Length > 0 ? args[0] : @"D:\Games\Cuphead\Cuphead_Data\Managed\Assembly-CSharp.dll";
string outDir = args.Length > 1 ? args[1] : Path.Combine(".local", "decompiled");
Directory.CreateDirectory(outDir);
var settings = new DecompilerSettings(LanguageVersion.Latest) { ThrowOnAssemblyResolveErrors = false };
var names = new CSharpDecompiler(dll, settings).TypeSystem.MainModule.TypeDefinitions
    .Where(t => t.DeclaringTypeDefinition == null && !t.Name.StartsWith("<"))
    .Select(t => t.FullTypeName).ToList();
var failed = new ConcurrentBag<string>();
var local = new ThreadLocal<CSharpDecompiler>(() => new CSharpDecompiler(dll, settings));
Parallel.ForEach(names, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, n =>
{
    string file = Path.Combine(outDir, string.Concat(n.ReflectionName.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' ? c : '_')) + ".cs");
    try
    {
        File.WriteAllText(file, local.Value.DecompileTypeAsString(n));
    }
    catch (Exception e)
    {
        failed.Add(n.ReflectionName + ": " + e.Message);
    }
});
Console.WriteLine($"{names.Count - failed.Count} types written to {Path.GetFullPath(outDir)}, {failed.Count} failed");
foreach (string f in failed.Take(10)) Console.WriteLine("  " + f);
