using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Sharpy.Compiler;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Shared;

public static unsafe class Program
{
    [DllImport("libc", EntryPoint = "clock_gettime")] static extern int ClockGetTime(int id, long* ts);
    [MethodImpl(MethodImplOptions.NoInlining)] public static long CpuNs() { var t = stackalloc long[2]; ClockGetTime(3, t); return t[0] * 1_000_000_000 + t[1]; }

    static string Opt(string[] a, string name, string dflt) { var i = Array.IndexOf(a, name); return i < 0 ? dflt : a[i + 1]; }
    static bool Has(string[] a, string name) => Array.IndexOf(a, name) >= 0;
    static string[] Refs;
    static CompilerOptions Options(IEnumerable<string> features = null, bool incremental = false) => new()
    {
        References = Refs, Features = FeatureFlags.None.Enable(features ?? []), Incremental = incremental, OutputType = "exe"
    };

    public static int Main(string[] a)
    {
        Refs = [typeof(Program).Assembly.Location.Replace("Sharpy.Compiler.Benchmarks.dll", "Sharpy.Core.dll")];
        var stdlib = Refs[0].Replace("Sharpy.Core.dll", "Sharpy.Stdlib.dll");
        if (File.Exists(stdlib)) Refs = [.. Refs, stdlib];
        switch (a[0])
        {
            case "prepare": return Frames.Prepare(Has(a, "--init"));
            case "graph": return Frames.Graph();
            case "shapes": foreach (var s in Shapes.All(int.Parse(Opt(a, "--k", "600")))) Console.WriteLine(s); return 0;
            case "shape": return WriteShape(a[1], int.Parse(a[2]), a[3]);
            case "depth": return Big(() => Depth(a), int.Parse(Opt(a, "--stack", "64")) << 20);
            case "fixtures": return Big(() => Fixtures(a), 64 << 20);
            case "occ": return Big(() => Occ(a), 64 << 20);
            case "hash": Console.WriteLine($"{"abc".GetHashCode()} {RuntimeHelpers.GetHashCode(new object())}"); return Big(() => { Console.WriteLine(RuntimeHelpers.GetHashCode(new object())); return 0; }, 1 << 20);
        }
        Console.Error.WriteLine("prepare|graph|shapes|shape|depth|fixtures|occ"); return 2;
    }
    static int Big(Func<int> f, int size)
    {
        var r = 0; Exception ex = null;
        var t = new Thread(() => { try { r = f(); } catch (Exception e) { ex = e; } }, size); t.Start(); t.Join();
        if (ex != null) { Console.Error.WriteLine(ex); return 1; }
        return r;
    }
    static int WriteShape(string name, int n, string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var (f, t) in Shapes.Get(name).Make(n)) File.WriteAllText(Path.Combine(dir, f), t);
        return 0;
    }

    // ---- the compiler's own markers ("Phase 4b: ...") split a compile
    sealed class Marks : ICompilerLogger
    {
        public static readonly string[] Names = ["start", "parse", "names", "imports", "inherit", "check", "emit", "assembly"];
        public Action<int> At;
        public void LogInfo(string m)
        {
            if (!m.StartsWith("Phase ", StringComparison.Ordinal)) return;
            var c = m.IndexOf(':'); if (c < 0) return;
            var i = m[6..c] switch { "1" => 1, "3" => 2, "4" => 3, "4b" => 4, "5" => 5, "6" => 6, "7" => 7, _ => -1 };
            if (i > 0) At(i);
        }
        public void LogTokenRead(string tokenType, int line, int column, string value) { }
        public void LogIndentChange(int oldLevel, int newLevel) { }
        public void LogParseEnter(string rule, int tokenPosition) { }
        public void LogParseExit(string rule, bool success) { }
        public void LogError(string message, int line, int column) { }
        public void LogWarning(string message, int line, int column) { }
        public void LogDebug(string message) { }
        public void LogTrace(string message) { }
        public void LogMetrics(string metricsOutput) { }
        public bool IsEnabled(CompilerLogLevel level) => false;
    }

    static string Verdict(bool ok, IEnumerable<Sharpy.Compiler.Diagnostics.CompilerDiagnostic> ds)
    {
        var l = ds.ToList(); return (ok ? "ok" : "refused") + "/" + l.Count + "/" + (l.FirstOrDefault(d => d.IsError)?.Code ?? l.FirstOrDefault()?.Code ?? "-");
    }

    // ---- stack
    const ulong Pattern = 0xA5C35A3C96E17B2DUL;
    static byte* _top, _low;
    static readonly long[] _deep = new long[8]; static int _phase;
    [MethodImpl(MethodImplOptions.NoInlining)] static void Paint(byte* from) { byte x; var to = (ulong*)((ulong)(&x - 2048) & ~7UL); for (var p = (ulong*)from; p < to; p++) *p = Pattern; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Take(int next)
    {
        var p = (ulong*)_low; byte x; var here = (ulong*)&x;
        while (p < here && *p == Pattern) p++;
        var d = _top - (byte*)p; if (d > _deep[_phase]) _deep[_phase] = d;
        Paint((byte*)p); _phase = next;
    }
    static string OneRun(Shape shape, int n, bool painted, string root, int size, long[] into)
    {
        var dir = Path.Combine(root, "p"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        var files = shape.Make(n); foreach (var (f, t) in files) File.WriteAllText(Path.Combine(dir, f), t);
        var main = Path.Combine(dir, "main.spy");
        if (shape.Group == "prompt")
        {
            // the walk by which the prompt finds the names an input stores: ReplSession.CollectPromptStores, on a tree parsed before
            var lx = new Sharpy.Compiler.Lexer.Lexer(files["main.spy"], NullLogger.Instance); var ps = new Sharpy.Compiler.Parser.Parser(lx.TokenizeAll(), NullLogger.Instance); var st = ps.ParseStatements();
            var names = new List<string>(); var walk = typeof(Sharpy.Compiler.Services.ReplSession).GetMethod("CollectPromptStores", BindingFlags.NonPublic | BindingFlags.Static).CreateDelegate<Action<Sharpy.Compiler.Parser.Ast.Node, List<string>, HashSet<string>>>(); var bind = new HashSet<string>();
            if (painted) { byte x; _top = &x; _low = _top - size + (256 << 10); _phase = 0; Array.Clear(_deep); Paint(_low); }
            foreach (var z in st) walk(z, names, bind);
            if (painted) { Take(0); for (var i = 0; i < 8; i++) into[i] = into[i] == 0 ? _deep[i] : Math.Min(into[i], _deep[i]); }
            return (ps.Diagnostics.HasErrors || lx.Diagnostics.HasErrors ? "refused" : "ok") + "/" + names.Count + "/" + bind.Count;
        }
        var warm = shape.Group == "warm";
        string verdict;
        if (warm) { BuildProject(dir, files.Keys, new Marks { At = _ => { } }); File.AppendAllText(main, "\n# edited\n"); }
        var marks = new Marks { At = painted ? Take : _ => { } };
        if (painted) { byte x; _top = &x; _low = _top - size + (256 << 10); _phase = 0; Array.Clear(_deep); Paint(_low); }
        if (warm) verdict = BuildProject(dir, files.Keys, marks);
        // the project holds main.spy only: the other modules are loaded by the import resolver
        else if (shape.Group == "outside") verdict = BuildProject(dir, ["main.spy"], marks, incremental: false);
        else { var r = new Compiler(Options(), marks).Compile(files["main.spy"], main); verdict = Verdict(r.Success, r.Diagnostics.GetAll()); }
        if (painted) { Take(0); for (var i = 0; i < 8; i++) into[i] = into[i] == 0 ? _deep[i] : Math.Min(into[i], _deep[i]); }
        return verdict;
    }
    static string BuildProject(string dir, IEnumerable<string> files, ICompilerLogger log, bool incremental = true)
    {
        var config = new ProjectConfig
        {
            ProjectFilePath = Path.Combine(dir, "p.spyproj"), ProjectDirectory = dir, RootNamespace = "P", OutputType = "exe", AssemblyName = "p", EntryPoint = Path.Combine(dir, "main.spy"),
            SourceFiles = files.Select(f => Path.Combine(dir, f)).Order(StringComparer.Ordinal).ToList(), References = Refs.ToList()
        };
        var r = new Compiler(Options(incremental: incremental), log).CompileProject(config);
        return Verdict(r.Success, r.Diagnostics.GetAll());
    }
    // depth <file with shape names> --root dir [--skip n] [--limit s]; prints one line per shape
    static int Depth(string[] a)
    {
        var size = int.Parse(Opt(a, "--stack", "64")) << 20; var names = File.ReadAllLines(a[1]).Where(l => l != "").ToArray(); var limit = int.Parse(Opt(a, "--limit", "120"));
        var root = Opt(a, "--root", Path.GetTempPath()); var busy = -1; var since = Stopwatch.StartNew();
        new Thread(() => { while (true) { Thread.Sleep(500); if (busy >= 0 && since.Elapsed.TotalSeconds > limit) { Console.WriteLine($"TIMEOUT\t{names[busy]}"); Console.Out.Flush(); Environment.Exit(3); } } }) { IsBackground = true }.Start();
        for (var i = int.Parse(Opt(a, "--skip", "0")); i < names.Length; i++)
        {
            since.Restart(); busy = i;
            try
            {
                var s = Shapes.Get(names[i]); long[] d1 = new long[8], d2 = new long[8];
                Console.WriteLine($"BEGIN\t{names[i]}"); Console.Out.Flush();
                OneRun(s, s.N1, false, root, size, null);
                var v1 = OneRun(s, s.N1, true, root, size, d1); var v2 = OneRun(s, s.N2, true, root, size, d2);
                OneRun(s, s.N1, true, root, size, d1); OneRun(s, s.N2, true, root, size, d2);
                Console.WriteLine($"DEPTH\t{names[i]}\t{v1}\t{v2}\t{s.N1}\t{s.N2}\t" + string.Join('\t', Enumerable.Range(0, 8).Select(p => $"{d1[p]},{d2[p]}")) + $"\t{since.ElapsedMilliseconds}");
            }
            catch (Exception e) { Console.WriteLine($"THROWN\t{names[i]}\t{e.GetType().Name}\t{e.Message.Split('\n')[0]}"); }
            Console.Out.Flush(); busy = -1;
        }
        return 0;
    }

    // ---- allocation and time over fixtures. list: one per line "path<TAB>feature,feature"
    static readonly long[] _bytes = new long[8], _ns = new long[8]; static long _b0, _t0; static int _cur;
    static void Sample(int next)
    {
        var b = GC.GetAllocatedBytesForCurrentThread(); var t = CpuNs();
        _bytes[_cur] += b - _b0; _ns[_cur] += t - _t0; _cur = next; _t0 = CpuNs(); _b0 = GC.GetAllocatedBytesForCurrentThread();
    }
    static string Compile(string path, string[] features)
    {
        // the reflection caches hang on weak handles: collect here, so that no collection falls inside a compile
        GC.Collect(); GC.WaitForPendingFinalizers();
        var text = File.ReadAllText(path); var marks = new Marks { At = Sample };
        Array.Clear(_bytes); Array.Clear(_ns); _cur = 0; _t0 = CpuNs(); _b0 = GC.GetAllocatedBytesForCurrentThread();
        try { var r = new Compiler(Options(features), marks).Compile(text, path); Sample(0); return Verdict(r.Success, r.Diagnostics.GetAll()); }
        catch (Exception e) { Sample(0); return "thrown/" + e.GetType().Name; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static string OnFreshThread(Func<string> f) { string r = null; var t = new Thread(() => r = f(), 64 << 20); t.Start(); t.Join(); return r; }
    // fixtures <list> <out> --passes p [--take i/n] [--warm w]: w unrecorded passes, then p recorded; out: path, verdict, then per phase min bytes, max bytes, min ns
    static int Fixtures(string[] a)
    {
        var part = Opt(a, "--take", "0/1").Split('/').Select(int.Parse).ToArray(); int passes = int.Parse(Opt(a, "--passes", "1")), warm = int.Parse(Opt(a, "--warm", "1"));
        var rows = File.ReadAllLines(a[1]).Where(l => l != "").Where((_, i) => i % part[1] == part[0]).Select(l => l.Split('\t')).ToArray();
        long[][] lo = new long[rows.Length][], hi = new long[rows.Length][], ns = new long[rows.Length][]; var verdict = new string[rows.Length]; var sw = Stopwatch.StartNew();
        for (var p = 0; p < warm + passes; p++)
        {
            for (var i = 0; i < rows.Length; i++)
            {
                var r = rows[i]; verdict[i] = OnFreshThread(() => Compile(r[0], r[1].Split(',', StringSplitOptions.RemoveEmptyEntries)));
                if (p < warm) continue;
                lo[i] ??= [.. _bytes]; hi[i] ??= [.. _bytes]; ns[i] ??= [.. _ns];
                for (var k = 0; k < 8; k++) { lo[i][k] = Math.Min(lo[i][k], _bytes[k]); hi[i][k] = Math.Max(hi[i][k], _bytes[k]); ns[i][k] = Math.Min(ns[i][k], _ns[k]); }
            }
            Console.WriteLine($"pass {p} {sw.Elapsed.TotalSeconds:0.0} s, gen0 {GC.CollectionCount(0)}"); Console.Out.Flush();
        }
        File.WriteAllLines(a[2], rows.Select((r, i) => $"{r[0]}\t{verdict[i]}\t{string.Join(',', lo[i])}\t{string.Join(',', hi[i])}\t{string.Join(',', ns[i])}"));
        return 0;
    }
    // occ <out>: bytes per occurrence of a construct
    static int Occ(string[] a)
    {
        var root = Path.Combine(Path.GetTempPath(), "occ" + Environment.ProcessId); Directory.CreateDirectory(root); var o = new StringBuilder();
        var file = Path.Combine(root, "main.spy"); const int n = 64;
        foreach (var (name, make) in Occurrences.All())
        {
            string[] v = new string[2]; long[][] b = [new long[8], new long[8]];
            for (var round = 0; round < 3; round++) for (var k = 0; k < 2; k++)
                {
                    File.WriteAllText(file, make(n * (k + 1))); v[k] = OnFreshThread(() => Compile(file, []));
                    if (round == 0) continue;
                    for (var p = 0; p < 8; p++) b[k][p] = round == 1 ? _bytes[p] : Math.Min(b[k][p], _bytes[p]);
                }
            o.Append(name).Append('\t').Append(v[0]).Append(' ').Append(v[1]).Append('\t').AppendJoin(',', Enumerable.Range(0, 8).Select(p => ((b[1][p] - b[0][p]) / (double)n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))).Append('\n');
        }
        File.WriteAllText(a[1], o.ToString()); Directory.Delete(root, true); return 0;
    }
}
