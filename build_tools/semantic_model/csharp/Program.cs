// The semantic model's C# oracle: `CsOracle <in.json> <out.json>`.
// in.json is {key: C# source}; out.json is {key: observation}, where an observation is
// `runs:<stdout>`, `refused:<every error code, sorted, joined by |>` or `raises:<exception type>`
// (with what was printed before it on the following lines), as build_tools/ruling_evidence.py's are.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CsOracle;

public static class Program
{
    public static int Main(string[] args)
    {
        var programs = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(args[0]))!;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal)
                        || Path.GetFileName(p) is "mscorlib.dll" or "netstandard.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList();
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var options = new CSharpCompilationOptions(OutputKind.ConsoleApplication)
            .WithNullableContextOptions(NullableContextOptions.Disable);
        var compiled = new ConcurrentDictionary<string, object>();  // key -> refusal string or image bytes
        Parallel.ForEach(programs, kv =>
        {
            var tree = CSharpSyntaxTree.ParseText(kv.Value, parse);
            var compilation = CSharpCompilation.Create("Twin_" + Guid.NewGuid().ToString("N"), new[] { tree }, references, options);
            using var image = new MemoryStream();
            var result = compilation.Emit(image);
            var errors = result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)
                .Select(d => d.Id).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
            compiled[kv.Key] = errors.Count > 0 ? "refused:" + string.Join("|", errors) : image.ToArray();
        });
        var observations = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var stdout = Console.Out;
        foreach (var (key, outcome) in compiled)
        {
            if (outcome is string refusal)
            {
                observations[key] = refusal;
                continue;
            }
            observations[key] = Run((byte[])outcome);
            Console.SetOut(stdout);
        }
        File.WriteAllText(args[1], JsonSerializer.Serialize(observations));
        return 0;
    }

    private static string Run(byte[] image)
    {
        var context = new AssemblyLoadContext("twin", isCollectible: true);
        var printed = new StringWriter { NewLine = "\n" };
        try
        {
            var entry = context.LoadFromStream(new MemoryStream(image)).EntryPoint!;
            Console.SetOut(printed);
            try
            {
                entry.Invoke(null, entry.GetParameters().Length == 0 ? null : new object[] { Array.Empty<string>() });
                return "runs:" + printed;
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                var text = printed.ToString();
                return "raises:" + ex.InnerException.GetType().Name + (text.Length > 0 ? "\n" + text : "");
            }
        }
        finally
        {
            context.Unload();
        }
    }
}
