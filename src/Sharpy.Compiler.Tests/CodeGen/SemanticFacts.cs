using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Sharpy.Compiler.Lowering;
using Sharpy.Compiler.Model;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Semantic.Registry;
using static Sharpy.Compiler.Tests.CodeGen.SemanticFactShapes;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The facts one compilation recorded, as text: every store reachable from the project model, found by reflection
/// (<see cref="SemanticFactShapes"/>). A place in a syntax tree is written as <c>Kind@line:column</c>, with <c>~2</c>
/// after the second object that would read the same; a symbol as its kind, name and declaration, its whole state on a
/// line of its own; a semantic type as a name and a digest, its whole structure in the table at the end. A project's
/// merged <see cref="SemanticInfo"/> is written as its difference from the files' own.
/// </summary>
internal sealed class SemanticFacts
{
    private readonly StringBuilder _text = new();
    private readonly Dictionary<object, (string Label, int Order)> _nodes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, string> _labels = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _labelCounts = new(StringComparer.Ordinal);
    private readonly Dictionary<SemanticType, string> _types = new(ReferenceEqualityComparer.Instance);
    private readonly SortedDictionary<string, string> _typeTable = new(StringComparer.Ordinal);
    private readonly Queue<object> _pending = new();
    private readonly HashSet<object> _writing = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, HashSet<string>> _ownLines = new(StringComparer.Ordinal);
    private readonly Func<string, string> _normalize;
    private readonly SemanticInfo? _merged;
    private string? _halfMerged;
    private bool _naming;

    /// <summary>State of the symbols that came from an assembly, by digest: the record keeps each once.</summary>
    public Dictionary<string, string> ClrSymbols { get; } = new(StringComparer.Ordinal);

    private SemanticFacts(Func<string, string> normalize, SemanticInfo? merged) => (_normalize, _merged) = (normalize, merged);

    /// <summary>
    /// The facts below <paramref name="model"/> and whatever else the caller holds of the same compilation. The merge of
    /// the files' facts goes by identity hash, so a table where it met a conflict and threw holds other entries in every
    /// run: <paramref name="halfMerged"/> names it, and its merged content is left out. The files' own stays.
    /// </summary>
    public static (string Text, IReadOnlyDictionary<string, string> ClrSymbols) Of(
        ProjectModel model, IEnumerable<object> also, Func<string, string> normalize, string? halfMerged = null)
    {
        var facts = new SemanticFacts(normalize, model.SemanticInfo) { _halfMerged = halfMerged };
        foreach (var unit in model.Units.Values)
        {
            if (unit.Ast is { } ast)
                facts.IndexTree(ast, model.Units.Count > 1 ? normalize(unit.FilePath) + "!" : "");
        }

        facts.Label(model, "model");
        foreach (var unit in model.Units.Values)
            facts.Label(unit, "unit " + normalize(unit.FilePath));
        // The symbol table comes first: its scopes meet the symbols in the order of the program, and name them for the
        // stores that a symbol's hash orders. The files' own facts come before the merged ones, which are written as a
        // difference from them.
        foreach (var root in new object?[] { model.GlobalSymbols }.OfType<object>().Concat(model.Units.Values).Append(model).Concat(also))
        {
            facts._pending.Enqueue(root);
            facts.Drain();
        }

        return facts.Finish();
    }

    /// <summary>The builtins every compilation starts with, each in full; a program's own facts only name them.</summary>
    public static (string Text, IReadOnlyDictionary<string, string> ClrSymbols) OfBuiltins(BuiltinRegistry builtins, Func<string, string> normalize)
    {
        var facts = new SemanticFacts(normalize, null);
        facts._text.Append("== BuiltinRegistry\n");
        Write("types", builtins.GetAllTypes().Select(t => (t.Name, (Symbol)t.Type)));
        Write("functions", builtins.GetAllFunctions().Select(f => (f.Name, (Symbol)f.Function)));
        facts.Drain();
        return facts.Finish();

        void Write(string what, IEnumerable<(string Name, Symbol Symbol)> symbols)
        {
            facts._text.Append("# BuiltinRegistry.").Append(what).Append('\n');
            foreach (var (name, symbol) in symbols)
                facts._text.Append(name).Append(" = ").Append(facts.SymbolReference(symbol)).Append(' ').Append(facts.Fields(symbol)).Append('\n');
        }
    }

    /// <summary>One object outside a compilation, with its symbols in full.</summary>
    public static (string Text, IReadOnlyDictionary<string, string> ClrSymbols) OfObject(object root, Func<string, string> normalize)
    {
        var facts = new SemanticFacts(normalize, null);
        facts._pending.Enqueue(root);
        facts.Drain();
        return facts.Finish();
    }

    private (string, IReadOnlyDictionary<string, string>) Finish()
    {
        _text.Append("== types\n");
        foreach (var (digest, structure) in _typeTable)
            _text.Append(digest).Append(" = ").Append(structure).Append('\n');
        return (_text.ToString(), ClrSymbols);
    }

    /// <summary>Gives every object of a tree its place. The walk reads fields, so that no child is one the tree forgot to list.</summary>
    private void IndexTree(object root, string file)
    {
        var stack = new Stack<object>([root]);
        while (stack.TryPop(out var next))
        {
            if (_nodes.ContainsKey(next))
                continue;
            _nodes.Add(next, (Unique($"{file}{PlaceOf(next)}"), _nodes.Count));
            var children = new List<object>();
            foreach (var slot in SlotsOf(next.GetType()))
                CollectNodes(slot.Read(next), children);
            for (var i = children.Count - 1; i >= 0; i--)
                stack.Push(children[i]);
        }
    }

    private static void CollectNodes(object? value, List<object> into)
    {
        if (value is null or string || value.GetType().IsPrimitive)
            return;
        if (ShapeOf(value.GetType()) == Shape.Ast)
            into.Add(value);
        else if (value is IEnumerable and not string && !IsUnset(value))
        {
            foreach (var element in Enumerate(value))
                CollectNodes(element, into);
        }
        else if (value is ITuple tuple)
        {
            for (var i = 0; i < tuple.Length; i++)
                CollectNodes(tuple[i], into);
        }
    }

    private static string PlaceOf(object node)
    {
        var (line, column) = node switch
        {
            Node n => (n.LineStart, n.ColumnStart),
            _ => (Number(node, "LineStart"), Number(node, "ColumnStart")),
        };
        return $"{node.GetType().Name}@{line}:{column}";
    }

    private static int Number(object node, string field) =>
        SlotsOf(node.GetType()).FirstOrDefault(s => s.Name == field)?.Read(node) is int value ? value : 0;

    private string Unique(string label)
    {
        var count = _labelCounts[label] = _labelCounts.GetValueOrDefault(label) + 1;
        return count == 1 ? label : $"{label}~{count}";
    }

    private string Label(object value, string label)
    {
        if (!_labels.TryGetValue(value, out var given))
            _labels.Add(value, given = Unique(label));
        return given;
    }

    private void Drain()
    {
        while (_pending.TryDequeue(out var next))
        {
            if (next is Symbol symbol)
                WriteSymbol(symbol);
            else if (next is IrNode ir)
                _text.Append("ir ").Append(_labels[ir]).Append(" = ").Append(Fields(ir)).Append('\n');
            else
                WriteSection(next);
        }
    }

    private void WriteSection(object section)
    {
        _text.Append("== ").Append(SectionLabel(section)).Append('\n');
        var own = section is SemanticInfo ? _ownLines : null;
        var questions = QuestionsOf(section.GetType()).Select(q => (q.Name, Answers: AnswersTo(q, section))).ToList();
        var stores = SlotsOf(section.GetType())
            .Select(slot => (Slot: slot, Value: slot.Omitted is null ? slot.Read(section) : null))
            .Where(s => s.Value is not null && !questions.Any(q => IsAnswered(s.Value, q.Answers))).ToList();
        // The stores that a symbol's hash orders are read last: two copies of one import read alike, and only a store
        // that goes by the program tells which of them is which. They are written in their place.
        var linesOf = stores.OrderBy(s => IsOrderedBySymbolHash(s.Value!.GetType()))
            .ToDictionary(s => s.Slot, s => LinesOf(s.Value!).ToList());
        foreach (var (slot, _) in stores)
        {
            var lines = linesOf[slot];
            if (lines.Count == 0)
                continue;

            var name = $"{slot.Owner}.{slot.Name}";
            if (own is not null && ReferenceEquals(section, _merged) && slot.Name == _halfMerged)
            {
                _text.Append("# ").Append(name).Append(" (merged as far as a conflict)\n");
                continue;
            }

            if (own is not null && ReferenceEquals(section, _merged))
            {
                var files = own.GetValueOrDefault(name) ?? [];
                var both = lines.Count;
                var lost = files.Except(lines, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(l => "lost " + l).ToList();
                lines = lines.Except(files, StringComparer.Ordinal).Select(l => "gained " + l).Concat(lost).ToList();
                if (lines.Count == 0)
                    continue;
                _text.Append("# ").Append(name).Append(" (").Append(both).Append(", as merged)\n");
            }
            else
            {
                own?.TryAdd(name, new HashSet<string>(StringComparer.Ordinal));
                own?[name].UnionWith(lines);
                _text.Append("# ").Append(name).Append(" (").Append(lines.Count).Append(")\n");
            }

            foreach (var line in lines)
                _text.Append(line).Append('\n');
        }

        foreach (var (name, answers) in questions.Where(q => q.Answers.Count > 0))
        {
            _text.Append("# ").Append(section.GetType().Name).Append('.').Append(name).Append(" (").Append(answers.Count).Append(")\n");
            foreach (var (node, answer) in answers)
                _text.Append(Value(node)).Append(" = ").Append(Value(answer)).Append('\n');
        }
    }

    private static bool IsOrderedBySymbolHash(Type type) =>
        IsHashOrdered(type) && typeof(Symbol).IsAssignableFrom(type.GetGenericArguments().FirstOrDefault());

    /// <summary>What a method of <paramref name="section"/> says of every node of the trees, except null and false.</summary>
    private Dictionary<object, object> AnswersTo(MethodInfo question, object section)
    {
        var about = question.GetParameters()[0].ParameterType;
        var answers = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        foreach (var node in _nodes.Where(n => about.IsInstanceOfType(n.Key)).OrderBy(n => n.Value.Order))
        {
            if (question.Invoke(section, [node.Key]) is { } answer && !IsDefault(answer))
                answers.Add(node.Key, answer);
        }

        return answers;
    }

    /// <summary>
    /// True for a set or a map that holds exactly what a question answers: the answers are written in its place, so that
    /// it does not matter which table they come from. One that holds an entry more, fewer or other than the answers is
    /// written like any store.
    /// </summary>
    internal static bool IsAnswered(object store, IReadOnlyDictionary<object, object> answers)
    {
        if (ShapeOf(store.GetType()) is not (Shape.Map or Shape.Sequence) || IsUnset(store))
            return false;
        var entries = Enumerate(store).Select(e => ShapeOf(store.GetType()) == Shape.Map ? EntryOf(e!) : (Key: e, Value: true)).ToList();
        return entries.Count == answers.Count && entries.All(e => e.Key is not null && answers.TryGetValue(e.Key, out var answer) && answer.Equals(e.Value));
    }

    private string SectionLabel(object section) => Label(section, section switch
    {
        Scope scope => $"scope {scope.Name}#{scope.Id}",
        _ => section.GetType().Name,
    });

    /// <summary>A field of a section: a line for each entry of a collection, one line for anything else, none for a default.</summary>
    private IEnumerable<string> LinesOf(object value)
    {
        var type = value.GetType();
        if (IsUnset(value))
            return ["unset"];
        switch (ShapeOf(type))
        {
            case Shape.Map:
                var entries = Enumerate(value).Select(e => EntryOf(e!)).ToList();
                if (IsHashOrdered(type))
                    entries = InKeyOrder(entries);
                if (entries.Count > 0 && entries[0].Key is string && entries.All(e => e.Value is Symbol { IsFrozen: true }))
                    return [Condensed(entries.Select(e => $"{e.Key} = {Value(e.Value)}"))];
                return WithoutBuiltins(entries).Select(e => $"{Value(e.Key)} = {Value(e.Value)}");
            case Shape.Sequence:
                var elements = Enumerate(value);
                return IsHashOrdered(type) ? InKeyOrder(elements.Select(e => (Key: e, Value: (object?)null)).ToList()).Select(e => Value(e.Key))
                    : elements.Select(Value);
            default:
                return IsDefault(value) ? [] : [Value(value)];
        }
    }

    /// <summary>The builtins a scope starts with are the same for every program: their names are one line.</summary>
    private IEnumerable<(object? Key, object? Value)> WithoutBuiltins(List<(object? Key, object? Value)> entries)
    {
        var builtins = entries.Where(e => e.Key is string && e.Value is Symbol { IsFrozen: true }).ToList();
        return builtins.Count < 50 ? entries
            : entries.Except(builtins).Prepend(("builtins", Condensed(builtins.Select(e => $"{e.Key} = {Value(e.Value)}"))));
    }

    private static string Condensed(IEnumerable<string> lines)
    {
        var all = lines.ToList();
        return $"{all.Count} entries {DigestOf(string.Join('\n', all))}";
    }

    private static (object? Key, object? Value) EntryOf(object entry)
    {
        var slots = SlotsOf(entry.GetType());
        return (slots[0].Read(entry), slots[1].Read(entry));
    }

    /// <summary>
    /// The one place an order is replaced: a hash-ordered collection goes by its keys. Places in a tree go by the tree;
    /// a symbol without a label yet goes by its state, so that two that would read alike are told apart the same way in
    /// every process. Where even that reads alike, the keys that do not, and what waits to be written, name their symbols
    /// first.
    /// </summary>
    private List<(object? Key, object? Value)> InKeyOrder(List<(object? Key, object? Value)> entries)
    {
        var ordered = Ordered();
        var alike = ordered.GroupBy(e => e.Text, StringComparer.Ordinal).ToLookup(g => g.Count() > 1, g => g.First().Entry.Key as Symbol);
        if (alike[true].Any(s => s is not null))
        {
            foreach (var symbol in alike[false].OfType<Symbol>())
                SymbolReference(symbol);
            NameWhatIsPending();
            ordered = Ordered();
        }

        return ordered.Select(e => e.Entry).ToList();

        List<((object? Key, object? Value) Entry, int Order, string Text)> Ordered() =>
            entries.Select(e => (Entry: e, Order: OrderOf(e.Key), Text: SortText(e.Key))).OrderBy(e => e.Order).ThenBy(e => e.Text, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Goes through what waits to be written, and all it leads to, for the labels alone: its text follows in its place.
    /// A store that a symbol's hash orders is left out here, since it cannot tell which symbol is which.
    /// </summary>
    private void NameWhatIsPending()
    {
        if (_naming)
            return;
        _naming = true;
        var named = new HashSet<object>(ReferenceEqualityComparer.Instance);
        while (_pending.Where(named.Add).ToList() is { Count: > 0 } waiting)
        {
            foreach (var next in waiting)
            {
                if (next is Symbol symbol && !IsDeclaredInSource(symbol))
                    continue;
                if (next is Symbol or IrNode)
                    Fields(next);
                else
                    SlotsOf(next.GetType()).Where(s => s.Omitted is null && s.Name != _halfMerged).Select(s => s.Read(next))
                        .Where(v => v is not null && !IsOrderedBySymbolHash(v.GetType())).ToList().ForEach(v => LinesOf(v!).ToList());
            }
        }

        _naming = false;
    }

    private int OrderOf(object? key) => key is not null && _nodes.TryGetValue(key, out var node) ? node.Order : int.MaxValue;

    private string SortText(object? key) => key switch
    {
        null => "",
        Symbol symbol when _labels.TryGetValue(symbol, out var label) => "0" + label,
        Symbol symbol => $"1{SymbolLabel(symbol)} {string.Join(' ', SlotsOf(symbol.GetType()).Select(s => s.Read(symbol) is { } v && ShapeOf(v.GetType()) is Shape.Scalar or Shape.Clr ? $"{s.Name}={Value(v)}" : ""))}",
        _ when _nodes.ContainsKey(key) => "",
        _ => Value(key),
    };

    // ---- values ----

    private string Value(object? value)
    {
        if (value is null)
            return "null";
        var type = value.GetType();
        switch (ShapeOf(type))
        {
            case Shape.Omitted:
                return $"<{type.Name}>";
            case Shape.Scalar:
                return Scalar(value);
            case Shape.Clr:
                return "clr:" + ClrName(value);
            case Shape.Ast:
                // A module that an import loaded a second time has a tree of its own.
                if (value is Sharpy.Compiler.Parser.Ast.Module && !_nodes.ContainsKey(value))
                    IndexTree(value, Unique("loaded") + "!");
                return _nodes.TryGetValue(value, out var node) ? node.Label : $"made {PlaceOf(value)}{Guarded(value)}";
            case Shape.Symbol:
                return SymbolReference((Symbol)value);
            case Shape.SemanticType:
                return TypeReference((SemanticType)value);
            case Shape.IrNode:
                if (!_labels.ContainsKey(value))
                {
                    Label(value, $"{type.Name}@{((IrNode)value).Span}");
                    _pending.Enqueue(value);
                }

                return _labels[value];
            case Shape.Section:
                if (!_labels.ContainsKey(value))
                    _pending.Enqueue(value);
                return "-> " + SectionLabel(value);
            case Shape.Map or Shape.Sequence:
                return IsUnset(value) ? "unset" : $"[{string.Join(", ", LinesOf(value))}]";
            case Shape.Composite:
                return type.Name.Split('`')[0] + Guarded(value);
            case Shape.Open when type == typeof(object):
                return "lock";
            default:
                throw new InvalidOperationException($"no rule writes a {type}: add one to {nameof(SemanticFactShapes)}");
        }
    }

    private string Guarded(object value)
    {
        if (!value.GetType().IsValueType && !_writing.Add(value))
            return "{itself}";
        try
        {
            return Fields(value);
        }
        finally
        {
            _writing.Remove(value);
        }
    }

    /// <summary>Every slot in the order of <see cref="SlotsOf"/>, except one that is null, false or zero.</summary>
    private string Fields(object value)
    {
        var text = new StringBuilder("{");
        foreach (var slot in SlotsOf(value.GetType()))
        {
            if (slot.Omitted is not null || slot.Read(value) is not { } held || ShapeOf(held.GetType()) == Shape.Omitted
                || (IsDefault(held) && Nullable.GetUnderlyingType(slot.Type) is null))
                continue;
            if (text.Length > 1)
                text.Append(", ");
            text.Append(slot.Name).Append('=').Append(Value(held));
        }

        return text.Append('}').ToString();
    }

    private static bool IsDefault(object value) => value switch
    {
        bool b => !b,
        int i => i == 0,
        Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture) == 0,
        _ => false,
    };

    /// <summary>An immutable array that nobody gave a value: it throws when read.</summary>
    private static bool IsUnset(object value) =>
        value.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(System.Collections.Immutable.ImmutableArray<>)
        && SlotsOf(type)[0].Read(value) is null;

    private string Scalar(object value) => value switch
    {
        string text => '"' + _normalize(text).Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\"", "\\\"") + '"',
        IFormattable number => number.ToString(value is double or float ? "R" : null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };

    private static string ClrName(object value) => value switch
    {
        Type type => type.ToString(),
        MethodBase method => $"{method.DeclaringType}.{method}",
        MemberInfo member => $"{member.DeclaringType}.{member}",
        ParameterInfo parameter => $"{parameter.Member.DeclaringType}.{parameter.Member}/{parameter}",
        Assembly assembly => assembly.GetName().Name!,
        _ => throw new InvalidOperationException($"no name for a {value.GetType()}"),
    };

    // ---- symbols and types ----

    private string SymbolReference(Symbol symbol)
    {
        if (_labels.TryGetValue(symbol, out var label))
            return label;
        label = Label(symbol, SymbolLabel(symbol));
        if (!symbol.IsFrozen)
            _pending.Enqueue(symbol);
        return label;
    }

    /// <summary>A symbol of an assembly has no place in a source; its parameters tell it from its overloads.</summary>
    private string SymbolLabel(Symbol symbol)
    {
        var kind = symbol.GetType().Name.Replace("Symbol", "", StringComparison.Ordinal);
        if (!IsDeclaredInSource(symbol))
        {
            var parameters = symbol is FunctionSymbol function ? $"({string.Join(", ", (function.Parameters ?? []).Select(p => TypeReference(p.Type)))})" : "";
            return $"{(symbol.IsFrozen ? "builtin" : "clr")} {kind} {symbol.Name}{parameters}";
        }

        var file = symbol.DeclaringFilePath is { } path ? _normalize(path) : "";
        return $"{kind} {symbol.Name}@{file}:{symbol.DeclarationLine}:{symbol.DeclarationColumn}";
    }

    private static bool IsDeclaredInSource(Symbol symbol) =>
        !symbol.IsFrozen && (symbol.DeclarationLine is not null || symbol.DeclaringFilePath is not null
            || symbol is not FunctionSymbol { ClrMethod: not null } and not TypeSymbol { ClrType: not null } and not ModuleSymbol { IsNetModule: true });

    private void WriteSymbol(Symbol symbol)
    {
        _text.Append("symbol ").Append(_labels[symbol]).Append(" = ");
        if (IsDeclaredInSource(symbol))
        {
            _text.Append(Fields(symbol)).Append('\n');
            return;
        }

        // Its members are of the assembly too: they are named here and not followed.
        var waiting = _pending.ToList();
        var state = Fields(symbol);
        _pending.Clear();
        waiting.ForEach(_pending.Enqueue);
        state = $"{SymbolLabel(symbol)} {state}";
        var digest = DigestOf(state);
        ClrSymbols[digest] = state;
        _text.Append('#').Append(digest).Append('\n');
    }

    private string TypeReference(SemanticType type)
    {
        if (_types.TryGetValue(type, out var reference))
            return reference;
        if (!_writing.Add(type))
            return type.GetType().Name + "{itself}";
        var structure = type.GetType().Name + Fields(type);
        _writing.Remove(type);
        var name = SlotsOf(type.GetType()).Select(s => (s.Name, Value: s.Read(type))).FirstOrDefault(s => s.Name is "Name" or "Symbol").Value;
        var shown = name is Symbol symbol ? symbol.Name : name as string;
        var digest = $"{type.GetType().Name.Replace("Type", "", StringComparison.Ordinal)}{(shown is null ? "" : ":" + shown)}#{DigestOf(structure)}";
        _typeTable[digest] = structure;
        return _types[type] = digest;
    }

    private static string DigestOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8];
}
