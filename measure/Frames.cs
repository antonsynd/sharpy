using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
// The JIT compiles every method of the compiler (its listing goes to DOTNET_JitStdOutFile), and the call graph of the IL.
public static class Frames
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static readonly Assembly Asm = typeof(Sharpy.Compiler.Compiler).Assembly;
    static IEnumerable<MethodBase> Methods() => Asm.GetTypes().SelectMany(t => t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All))).Where(m => m.GetMethodBody() != null);
    static Type Arg(Type p)
    {
        if ((p.GenericParameterAttributes & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0) return typeof(int);
        var c = p.GetGenericParameterConstraints().FirstOrDefault(x => !x.ContainsGenericParameters);
        if (c != null && !c.IsInterface) return c;
        if (c != null) return Asm.GetTypes().FirstOrDefault(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters && c.IsAssignableFrom(t)) ?? c;
        return typeof(object);
    }
    // with init the static constructors have run, as in a compiler that has compiled something; without it every method is compiled as if it were the first
    public static int Prepare(bool init)
    {
        if (init) foreach (var t in Asm.GetTypes().Where(t => !t.ContainsGenericParameters)) try { RuntimeHelpers.RunClassConstructor(t.TypeHandle); } catch { }
        int done = 0; var failed = new List<string>();
        foreach (var m in Methods())
        {
            try
            {
                var ta = m.DeclaringType!.IsGenericTypeDefinition ? m.DeclaringType.GetGenericArguments().Select(Arg).ToArray() : [];
                var ma = m.IsGenericMethodDefinition ? m.GetGenericArguments().Select(Arg).ToArray() : [];
                if (ta.Length + ma.Length > 0) RuntimeHelpers.PrepareMethod(m.MethodHandle, ta.Concat(ma).Select(t => t.TypeHandle).ToArray());
                else RuntimeHelpers.PrepareMethod(m.MethodHandle);
                done++;
            }
            catch (Exception e) { failed.Add($"{m.DeclaringType}:{m.Name} {e.GetType().Name}"); }
        }
        Console.WriteLine($"prepared {done} failed {failed.Count}"); foreach (var f in failed) Console.WriteLine("FAILED " + f);
        return 0;
    }
    static readonly Dictionary<short, OpCode> Ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value);
    static MethodBase Open(MethodBase m)
    {
        if (m is MethodInfo { IsGenericMethod: true } g) m = g.GetGenericMethodDefinition();
        if (m.DeclaringType is { IsGenericType: true } t && !t.IsGenericTypeDefinition) { var token = m.MetadataToken; m = t.GetGenericTypeDefinition().GetMembers(All).OfType<MethodBase>().FirstOrDefault(x => x.MetadataToken == token) ?? m; }
        return m;
    }
    // Prints "type:method<TAB>size of its component" for every method on a cycle
    public static int Graph()
    {
        var methods = Methods().ToList(); var index = new Dictionary<(Module, int), int>(); for (var i = 0; i < methods.Count; i++) index[(methods[i].Module, methods[i].MetadataToken)] = i;
        int At(MethodBase m) => m == null ? -1 : m.Module.Assembly != Asm ? -1 : index.GetValueOrDefault((m.Module, Open(m).MetadataToken), -1);
        var implementors = new Dictionary<int, HashSet<int>>(); var byName = methods.Select((m, i) => (m, i)).Where(x => x.m.IsVirtual).ToLookup(x => x.m.Name, x => x.i); var overridesOf = new Dictionary<MethodBase, List<int>>();
        List<int> Targets(MethodBase m)
        {
            if (overridesOf.TryGetValue(m, out var l)) return l;
            l = [];
            // by name and number of parameters, among the types derived from the declaring one (an explicit implementation has the name with its interface)
            foreach (var g in byName) if (g.Key == m.Name || g.Key.EndsWith("." + m.Name, StringComparison.Ordinal))
                foreach (var i in g) if (methods[i].GetParameters().Length == m.GetParameters().Length && Derives(methods[i].DeclaringType, m.DeclaringType)) l.Add(i);
            return overridesOf[m] = l;
        }
        static bool Derives(Type t, Type b)
        {
            if (b == null) return false; if (b == typeof(object)) return true;
            var d = b.IsGenericType ? b.GetGenericTypeDefinition() : b;
            for (var x = t; x != null; x = x.BaseType) if ((x.IsGenericType ? x.GetGenericTypeDefinition() : x) == d) return true;
            return t.GetInterfaces().Any(x => (x.IsGenericType ? x.GetGenericTypeDefinition() : x) == d);
        }
        var moveNext = methods.Select((m, i) => (m, i)).Where(x => x.m.Name == "MoveNext").GroupBy(x => x.m.DeclaringType).ToDictionary(g => g.Key, g => g.First().i);
        var objectVirtuals = new[] { "Equals", "GetHashCode", "ToString" }.ToDictionary(n => n, n => byName[n].ToList());
        var edges = new List<int>[methods.Count]; var unresolved = 0;
        for (var i = 0; i < methods.Count; i++)
        {
            var e = new HashSet<int>(); var m = methods[i]; var il = m.GetMethodBody()!.GetILAsByteArray()!;
            var ta = m.DeclaringType!.IsGenericType ? m.DeclaringType.GetGenericArguments() : null; var ma = m.IsGenericMethod ? m.GetGenericArguments() : null;
            for (var p = 0; p < il.Length;)
            {
                short v = il[p++]; if (v == 0xFE) v = (short)(0xFE00 | il[p++]);
                var op = Ops[v];
                if (op.OperandType is OperandType.InlineMethod or OperandType.InlineTok)
                {
                    MethodBase c = null; try { c = m.Module.ResolveMember(BitConverter.ToInt32(il, p), ta, ma) as MethodBase; } catch { unresolved++; }
                    if (c != null)
                    {
                        var own = c.Module.Assembly == Asm;
                        if (own) { var t = At(c); if (t >= 0) e.Add(t); }
                        if (c.IsVirtual && op != OpCodes.Newobj) foreach (var t in Targets(own ? Open(c) : c)) if (own || c.DeclaringType != typeof(object)) e.Add(t);
                        // an iterator runs where its object goes
                        if (op == OpCodes.Newobj && own) { var d = c.DeclaringType!.IsGenericType ? c.DeclaringType.GetGenericTypeDefinition() : c.DeclaringType; if (moveNext.TryGetValue(d, out var t)) e.Add(t); }
                        // equality, hashes and text of the compiler's own types, asked through the framework
                        if (!own)
                        {
                            var types = (c.DeclaringType is { IsGenericType: true } dt ? dt.GetGenericArguments() : []).Concat(c.IsGenericMethod ? c.GetGenericArguments() : []).Where(t => t.Assembly == Asm).ToList();
                            var asked = c.Name is "Equals" or "GetHashCode" or "ToString" ? new[] { c.Name } : c.Name is "AppendFormatted" or "Join" or "Concat" ? new[] { "ToString" }
                                : c.Name is "Contains" or "IndexOf" or "Add" or "TryGetValue" or "ContainsKey" or "TryAdd" or "Distinct" or "SequenceEqual" or "get_Item" or "set_Item" or "Remove" or "GetValueOrDefault" or "ToHashSet" or "Union" or "Except" ? new[] { "Equals", "GetHashCode" } : [];
                            foreach (var n in asked) foreach (var t in objectVirtuals[n]) if (types.Any(x => Derives(methods[t].DeclaringType, x))) e.Add(t);
                        }
                    }
                    p += 4; continue;
                }
                p += op.OperandType switch
                {
                    OperandType.InlineNone => 0, OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1, OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8, OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, p), _ => 4
                };
            }
            edges[i] = [.. e];
        }
        // Tarjan, without recursion
        int n2 = methods.Count, time = 0; int[] num = new int[n2], low = new int[n2], comp = new int[n2]; var on = new bool[n2]; var st = new Stack<int>(); var sizes = new List<int>();
        for (var s = 0; s < n2; s++)
        {
            if (num[s] != 0) continue;
            var work = new Stack<(int V, int K)>(); work.Push((s, 0));
            while (work.Count > 0)
            {
                var (v, k) = work.Pop();
                if (k == 0) { num[v] = low[v] = ++time; st.Push(v); on[v] = true; }
                else { var w = edges[v][k - 1]; if (on[w]) low[v] = Math.Min(low[v], low[w]); }
                var pushed = false;
                for (; k < edges[v].Count; k++) { var w = edges[v][k]; if (num[w] == 0) { work.Push((v, k + 1)); work.Push((w, 0)); pushed = true; break; } if (on[w]) low[v] = Math.Min(low[v], num[w]); }
                if (pushed) continue;
                if (low[v] == num[v]) { var c = 0; int w; do { w = st.Pop(); on[w] = false; comp[w] = sizes.Count; c++; } while (w != v); sizes.Add(c); }
            }
        }
        for (var i = 0; i < n2; i++) if (sizes[comp[i]] > 1 || edges[i].Contains(i)) Console.WriteLine($"{methods[i].DeclaringType!.FullName}:{methods[i].Name}\t{sizes[comp[i]]}");
        Console.Error.WriteLine($"methods {n2} edges {edges.Sum(x => x.Count)} unresolved {unresolved}");
        return 0;
    }
}
