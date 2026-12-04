using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

var dll = args.Length > 0 && File.Exists(args[0]) ? args[0] : @"D:\Games\Cuphead\Cuphead_Data\Managed\Assembly-CSharp.dll";
var rest = args.Length > 0 && File.Exists(args[0]) ? args.Skip(1).ToArray() : args;
if (rest.Length == 0) { Console.WriteLine("ildump [dll] TypeRegex [MethodRegex] [--il] [--find text]"); return; }
var res = new DefaultAssemblyResolver();
res.AddSearchDirectory(Path.GetDirectoryName(dll));
var asm = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters { AssemblyResolver = res });
bool il = rest.Contains("--il");
int fi = Array.IndexOf(rest, "--find");
string find = fi >= 0 ? rest[fi + 1] : null;
var pos = rest.Where((a, i) => !a.StartsWith("--") && (fi < 0 || i != fi + 1)).ToArray();
var tr = new Regex("^(" + pos[0] + ")$");
var mr = pos.Length > 1 ? new Regex(pos[1]) : null;
IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> ts) => ts.SelectMany(t => new[] { t }.Concat(All(t.NestedTypes)));
foreach (var t in All(asm.MainModule.Types).Where(t => tr.IsMatch(t.Name) || tr.IsMatch(t.FullName)))
{
    if (find != null)
    {
        foreach (var m in t.Methods.Where(m => m.HasBody))
            foreach (var ins in m.Body.Instructions)
                if (ins.Operand?.ToString()?.Contains(find) == true) Console.WriteLine($"{t.FullName}::{m.Name}  {ins}");
        continue;
    }
    Console.WriteLine($"== {t.FullName} : {t.BaseType?.FullName}");
    if (mr == null)
    {
        foreach (var f in t.Fields) Console.WriteLine($"  field {(f.IsStatic ? "static " : "")}{(f.IsPublic ? "public " : "")}{f.FieldType.Name} {f.Name}{(f.HasConstant ? " = " + f.Constant : "")}");
        foreach (var p in t.Properties) Console.WriteLine($"  prop {p.PropertyType.Name} {p.Name}");
    }
    foreach (var m in t.Methods.Where(m => mr == null || mr.IsMatch(m.Name)))
    {
        Console.WriteLine($"  method {m.ReturnType.Name} {m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name + " " + p.Name))})");
        if (il && m.HasBody)
            foreach (var ins in m.Body.Instructions) Console.WriteLine($"      {ins.Offset:x4} {ins.OpCode} {Fmt(ins.Operand)}");
    }
}
static string Fmt(object o) => o switch
{
    null => "",
    Instruction i => $"-> {i.Offset:x4}",
    Instruction[] a => string.Join(",", a.Select(i => i.Offset.ToString("x4"))),
    MethodReference m => $"{m.DeclaringType.Name}::{m.Name}",
    FieldReference f => $"{f.DeclaringType.Name}::{f.Name}",
    _ => o.ToString()
};
