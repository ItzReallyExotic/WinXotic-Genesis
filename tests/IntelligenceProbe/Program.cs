using System.Reflection;
using LLama;
using LLama.Common;
using LLama.Abstractions;
var asm = typeof(LLamaWeights).Assembly;
foreach (var name in new[]{"LLama.Abstractions.IHistoryTransform","LLama.LLamaTemplate","LLama.Common.ChatHistory+Message","LLama.LLamaTransforms+DefaultHistoryTransform","LLama.InstructExecutor"})
{
    var t = asm.GetType(name);
    if (t == null) { Console.WriteLine("missing " + name); continue; }
    Console.WriteLine("TYPE " + t.FullName);
    foreach (var c in t.GetConstructors()) Console.WriteLine("  ctor " + c);
    foreach (var m in t.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly)) Console.WriteLine("  method " + m);
    foreach (var p in t.GetProperties(BindingFlags.Public|BindingFlags.Instance)) Console.WriteLine("  prop " + p.Name + " : " + p.PropertyType.Name);
}
