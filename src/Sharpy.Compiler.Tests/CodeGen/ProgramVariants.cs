using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// Broken variants of a program, each one edit away from it. They are made from the source and its syntax tree alone,
/// so that no change to a semantic phase changes the set. A <i>cell</i> is what an edit does and where: the text put in
/// or the statement moved, and the kind of the construct around it. The recorder takes a few variants of every cell
/// from different programs, chosen by a hash of the program's name, not all variants of a few programs.
/// </summary>
internal sealed class ProgramVariants
{
    /// <summary>One variant: the edits in ascending order, none overlapping another.</summary>
    internal sealed record Variant(string Cell, uint Rank, ImmutableArray<(int Start, int Length, string Text)> Edits)
    {
        public string Apply(string source)
        {
            var text = new StringBuilder();
            var at = 0;
            foreach (var (start, length, put) in Edits)
            {
                text.Append(source, at, start - at).Append(put);
                at = start + length;
            }

            return text.Append(source, at, source.Length - at).ToString();
        }

        /// <summary>What was done, for a person: the line, what stood there and what stands there now.</summary>
        public string Describe(string source) => string.Join("; ", Edits.Select(e =>
            $"line {source.AsSpan(0, e.Start).Count('\n') + 1}: '{source.Substring(e.Start, e.Length)}' -> '{e.Text}'"));
    }

    private const string New = "v_";
    private static readonly string Salt = System.Environment.GetEnvironmentVariable("SLV_SALT") ?? "";

    /// <summary>Statements put before another one, whatever stands around.</summary>
    private static readonly string[] Strays =
    [
        "break", "continue", "return", "return 1", "return None", "yield 1", "yield from [1]", "raise", "raise ValueError(\"v\")", "raise 1",
        "await v_", "global v_", "nonlocal v_", "v_: int = 1", "v_: int", "v_ = 1", "V_BAD: int = 1", "badName: int = 1", "v_ += 1", "import math",
        "import missing_", "from math import sqrt", "from math import *", "...", "pass", "1 + 1", "\"text\"", "assert True", "assert (1, \"m\")", "self.v_ = 1", "super().__init__()",
        "print((v_ := 1))", "print(v_)", "len([1])", "const V_BAD: int = 1", "const v_ = 1", "let v_ = 1", "def v_() -> int:\n    return 1", "def v_():\n    yield 1", "def badName():\n    pass", "class V_:\n    pass",
        "class bad_name:\n    x: int = 1", "struct V_:\n    x: int", "enum V_:\n    A = 1", "interface IV_:\n    def m(self) -> int: ...", "while True:\n    pass", "for v_ in [1]:\n    pass",
        "for v_ in [1]:\n    break\nelse:\n    pass", "try:\n    return\nfinally:\n    pass", "try:\n    pass\nfinally:\n    return", "while True:\n    try:\n        pass\n    finally:\n        break",
        "try:\n    pass\nexcept Exception:\n    pass\nexcept ValueError:\n    pass", "with open(\"x\") as v_:\n    pass", "property v_: int = 1", "event v_: () -> None", "type V_ = int",
        "delegate V_(x: int) -> int", "union V_:\n    case A(x: int)\n    case B", "match 1:\n    case _:\n        pass\n    case 1:\n        pass", "match True:\n    case True:\n        pass",
        "def __eq__(self, other: object) -> bool:\n    return True", "def __hash__(self) -> int:\n    return 1", "def __init__(self):\n    pass", "if True:\n    v_: int = 1\nelse:\n    v_: str = \"s\"",
    ];

    private static readonly string[] Decorators =
    [
        DecoratorNames.Abstract, DecoratorNames.Virtual, DecoratorNames.Override, DecoratorNames.Final, DecoratorNames.Static, DecoratorNames.StaticMethod,
        DecoratorNames.ClassMethod, DecoratorNames.Dataclass, "dataclass(frozen=True)", "dataclass(order=True)", "dataclass(missing_=1)", "dataclass(eq=False, order=True)", "dataclass(1)",
        "deprecated", "deprecated(\"m\")", "deprecated(1)", DecoratorNames.Readonly, DecoratorNames.LruCache, "lru_cache()", "lru_cache(maxsize=1)", "lru_cache(maxsize=\"s\")", "lru_cache(1, 2, 3)",
        DecoratorNames.Cache, "cache()", DecoratorNames.Test, "test()", "test(\"n\", 1)", DecoratorNames.Suppress, "suppress(\"SPY0452\")", "suppress(\"SPY9999\")", "suppress(1)",
        DecoratorNames.MustUse, "must_use(\"m\")", "must_use(1)", "test.parametrize", "test.parametrize([1])", "test.parametrize(1)", "test.parametrize(\"a\", [(1, 2)])", "test.skip", "test.skip(1)", "test.skip_if",
        "test.skip_if(True, \"r\")", "test.fixture", "test.fixture(scope=\"s\")", "test.mark", "test.mark(\"m\")", "test.collection", "test.collection(\"c\")", "test.missing_", "missing_", "missing_.x", "property", "public", "private", "protected", "internal",
        "abstract\n@final", "abstract\n@virtual", "virtual\n@override", "static\n@virtual", "private\n@public", "test\n@test.skip", "test.fixture\n@test", "System.Obsolete", "print", "flags", "extern", "partial",
    ];

    private static readonly string[] Dunders =
    [
        "__init__", "__new__", "__del__", "__eq__", "__ne__", "__lt__", "__le__", "__hash__", "__str__", "__repr__", "__bool__", "__len__", "__iter__", "__next__", "__contains__", "__getitem__", "__setitem__",
        "__delitem__", "__enter__", "__exit__", "__aenter__", "__aexit__", "__aiter__", "__anext__", "__add__", "__radd__", "__iadd__", "__neg__", "__invert__", "__call__", "__getattr__", "__setattr__", "__reversed__",
        "__implicit__", "__explicit__", "__int__", "__float__", "__index__", "__format__", "__missing__", "__matmul__", "__divmod__", "__class_getitem__", "__init_subclass__", "__post_init__", "__copy__", "__match_args__", "main", "badName", "BAD_NAME", "print",
    ];

    private static readonly string[] Types =
    [
        "int", "str", "bool", "float", "object", "None", "missing_", "list[int]", "dict[str, int]", "Iterator[int]", "Iterable[str]", "AsyncIterator[int]", "Task[int]", "@?", "list[@]", "tuple[@, int]", "@[int]", "auto", "Exception", "Self", "() -> int", "(int) -> str",
    ];

    /// <summary>What an expression becomes; <c>@</c> stands for what it was.</summary>
    private static readonly string[] Expressions =
    [
        "missing_", "None", "1", "\"s\"", "True", "1.5", "self", "super()", "(v_ := @)", "await @", "not @", "@.missing_", "@()", "@[0]", "[@]", "(@, 1)", "lambda: @", "@ if True else None", "[@ for v_ in [1]]", "@ is None", "@ == @",
        "@ + 1", "-@", "*@", "try @", "maybe @", "@?.missing_", "(yield @)", "print", "int", "...", "@ as str", "@.__len__()", "@.__init__()", "@._private", "@.__eq__(@)", "1 / 0", "{@: @}", "f\"{@}\"",
    ];

    private static readonly string[] Bases = ["object", "int", "str", "list[int]", "Exception", "missing_", "Exception, ValueError", "Iterable[int]", "Hashable", "Sized", "@", "Enum", "print"];

    private static readonly string[] TypeParameters = ["[T]", "[out T]", "[in T]", "[T: int]", "[T, T]", "[T: class, struct]", "[T: missing_]"];

    private readonly string _source;
    private readonly int[] _lineStarts;
    private readonly Dictionary<string, (uint Rank, ImmutableArray<(int, int, string)> Edits)> _best = new(StringComparer.Ordinal);
    private readonly Func<string, uint> _rank;

    private ProgramVariants(string source, Func<string, uint> rank)
    {
        (_source, _rank) = (source, rank);
        _lineStarts = [0, .. source.Select((c, i) => (c, i)).Where(c => c.c == '\n').Select(c => c.i + 1)];
    }

    /// <summary>At most one variant per cell; none of a program that does not parse.</summary>
    internal static IEnumerable<Variant> Of(string source, string name)
    {
        if (source.Contains('\r') || new CompilerApi().Parse(source) is not { Success: true, Ast: { } module })
            return [];
        var made = new ProgramVariants(source, place => Fnv(Salt + name + "|" + place));
        made.Visit(module, "", null, null);
        made.WholeProgram(module);
        return made._best.Select(b => new Variant(b.Key, b.Value.Rank, b.Value.Edits));
    }

    /// <summary>A hash of its own: that of the runtime changes from process to process.</summary>
    internal static uint Fnv(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
            hash = (hash ^ c) * 16777619u;
        hash ^= hash >> 15;
        hash *= 0x2c1b3c6du;
        return hash ^ (hash >> 12);
    }

    private void Offer(string cell, params (int Start, int Length, string Text)[] edits)
    {
        if (edits.Length == 0 || edits.Any(e => e.Start < 0 || e.Start + e.Length > _source.Length || e.Length < 0))
            return;
        var rank = _rank($"{cell}|{edits[0].Start}");
        if (!_best.TryGetValue(cell, out var best) || rank < best.Rank)
            _best[cell] = (rank, [.. edits.OrderBy(e => e.Start)]);
    }

    private void Visit(object node, string place, FunctionDef? function, Statement? type)
    {
        switch (node)
        {
            case Expression expression when place.Length > 0:
                InPlaceOf(expression, place);
                break;
            case TypeAnnotation { Span: { } span }:
                foreach (var put in Types)
                    Offer($"type {put} in {place}", (span.Start, span.Length, put.Replace("@", Text(span), StringComparison.Ordinal)));
                break;
            case FunctionDef def:
                Header(def, type);
                function = def;
                break;
            case ClassDef or StructDef or InterfaceDef or EnumDef or UnionDef:
                TypeHeader((Statement)node);
                type = (Statement)node;
                break;
            case MatchStatement match:
                Arms(match.Cases.Select(c => (c.LineStart, c.ColumnStart)).ToList(), match, "case", ["case _:", "case 1:", "case v_:", "case None:"]);
                break;
            case TryStatement attempt:
                Arms(attempt.Handlers.Select(h => (h.LineStart, h.ColumnStart)).ToList(), attempt, "except",
                    ["except:", "except Exception:", "except ValueError:", "except missing_:", "except int:", "except Exception as v_:"]);
                break;
            case Assignment { Value.Span: { } value, Span: { } whole }:
                Offer("assignment without its target", (whole.Start, value.Start - whole.Start, ""));
                break;
            case VariableDeclaration { InitialValue.Span: { } value, Type.Span: { } annotation, Span: { } whole } declaration:
                Offer("declaration without its target", (whole.Start, value.Start - whole.Start, ""));
                Offer("declaration without its value", (annotation.End, value.End - annotation.End, ""));
                Offer("declaration without its annotation", (whole.Start + declaration.Name.Length, annotation.End - whole.Start - declaration.Name.Length, ""));
                break;
        }

        foreach (var slot in SemanticFactShapes.SlotsOf(node.GetType()))
        {
            if (slot.Read(node) is not { } value)
                continue;
            var at = $"{node.GetType().Name}.{slot.Name}";
            if (value is ImmutableArray<Statement> { IsDefaultOrEmpty: false } suite)
                Suite(suite, at, function, type);
            foreach (var child in ChildrenIn(value))
                Visit(child, at, function, type);
        }
    }

    private static IEnumerable<object> ChildrenIn(object value)
    {
        if (value is string || value.GetType().IsPrimitive || value.GetType().IsEnum)
            return [];
        if (SemanticFactShapes.ShapeOf(value.GetType()) == SemanticFactShapes.Shape.Ast)
            return [value];
        if (SemanticFactShapes.ShapeOf(value.GetType()) != SemanticFactShapes.Shape.Sequence
            || (bool?)value.GetType().GetProperty("IsDefault")?.GetValue(value) == true)
            return [];
        return SemanticFactShapes.Enumerate(value).OfType<object>().SelectMany(ChildrenIn);
    }

    private void InPlaceOf(Expression expression, string place)
    {
        if (expression.Span is not { Length: > 0 } span)
            return;
        foreach (var put in Expressions)
            Offer($"{put} in {place}", (span.Start, span.Length, put.Replace("@", Text(span), StringComparison.Ordinal)));
        if (expression is Identifier name)
        {
            foreach (var other in new[] { "badName", "BAD_NAME", "_", "print", "list" })
                Offer($"renamed to {other} in {place}", (span.Start, span.Length, other));
            Offer($"renamed for good in {place}", Everywhere(name.Name, New));
        }
    }

    // ---- statements ----

    private void Suite(ImmutableArray<Statement> suite, string place, FunctionDef? function, Statement? type)
    {
        // Statements that share a line with a header or with each other have no lines of their own.
        var starts = suite.Select(FirstLine).ToList();
        var ends = suite.Select(s => LastLine(s)).ToList();
        if (starts.Zip(ends).Any(s => s.First > s.Second) || ends.Zip(starts.Skip(1)).Any(s => s.First >= s.Second)
            || suite.Any(s => IndentOf(s.LineStart) != s.ColumnStart - 1))
            return;
        var indent = suite[0].ColumnStart - 1;
        for (var i = 0; i < suite.Length; i++)
        {
            var kind = suite[i].GetType().Name;
            var (from, to) = (LineStart(starts[i]), LineStart(LastLine(suite[i]) + 1));
            var block = _source[from..to];
            Offer($"dropped {kind} of {place}", (from, to - from, suite.Length == 1 ? Indented("pass", indent) : ""));
            Offer($"doubled {kind} of {place}", (to, 0, EndsLine(block) + block));
            if (i + 1 < suite.Length)
            {
                var (next, end) = (LineStart(starts[i + 1]), LineStart(LastLine(suite[i + 1]) + 1));
                Offer($"{kind} of {place} after the {suite[i + 1].GetType().Name} behind it",
                    (from, end - from, EndLine(_source[next..end]) + _source[to..next] + block));
            }

            if (suite[i] is not (FunctionDef or ClassDef or StructDef or InterfaceDef or EnumDef or UnionDef))
                DecoratorsOf(suite[i], [], $"{kind} in {place}");
            foreach (var stray in Strays)
                Offer($"{stray} in {place}", (from, 0, Indented(stray, indent)));
            foreach (var wrap in new[] { "while True:", "if True:", "try:\n    pass\nfinally:", "try:\n    pass\nexcept Exception:", "def v_():", "async def v_():", "class V_:", "with open(\"x\"):", "defer:", "for v_ in [1]:" })
                Offer($"{kind} under {wrap}", (from, to - from, Indented(wrap, indent) + Shift(block, 4)));

            Offer($"{kind} at the end of the module", (_source.Length, 0, EndsLine(_source) + Shift(block, -indent)));
            if (type is not null && suite != BodyOf(type) && BodyOf(type) is { Length: > 0 } members)
                Offer($"{kind} in the {type.GetType().Name} around it", (LineStart(FirstLine(members[0])), 0, EndLine(Shift(block, members[0].ColumnStart - 1 - indent))));
            Offer($"{kind} in a class", (_source.Length, 0, EndsLine(_source) + "class V_:\n" + Shift(block, 4 - indent)));
            Offer($"{kind} in a function", (_source.Length, 0, EndsLine(_source) + "def v_():\n" + Shift(block, 4 - indent)));
        }

        var last = LineStart(LastLine(suite[^1]) + 1);
        foreach (var stray in Strays)
            Offer($"{stray} at the end of {place}", (last, 0, EndsLine(_source[..last]) + Indented(stray, indent)));
        Offer($"nothing in {place}", (LineStart(starts[0]), last - LineStart(starts[0]), Indented("pass", indent)));
        Offer($"an ellipsis in {place}", (LineStart(starts[0]), last - LineStart(starts[0]), Indented("...", indent)));
    }

    private static ImmutableArray<Statement> BodyOf(Statement type) => type switch
    {
        ClassDef c => c.Body,
        StructDef s => s.Body,
        InterfaceDef i => i.Body,
        _ => [],
    };

    /// <summary>The clauses of a match or a try: turned around, doubled, dropped, and new ones in front and behind.</summary>
    private void Arms(List<(int Line, int Column)> arms, Statement owner, string keyword, string[] added)
    {
        if (arms.Count == 0 || arms.Any(a => a.Line < 1 || IndentOf(a.Line) != a.Column - 1) || arms.Select(a => a.Line).Distinct().Count() != arms.Count)
            return;
        var indent = arms[0].Column - 1;
        var ends = LineStart(LastLine(owner) + 1);
        // The last clause of a try may be followed by an else or a finally of the same depth.
        for (var line = arms[^1].Line + 1; line <= LastLine(owner); line++)
        {
            if (IndentOf(line) == indent && Regex.IsMatch(LineText(line), @"^\s*(else|finally)\b"))
            {
                ends = LineStart(line);
                break;
            }
        }

        var bounds = arms.Select(a => LineStart(a.Line)).Append(ends).ToList();
        var blocks = arms.Select((_, i) => EndLine(_source[bounds[i]..bounds[i + 1]])).ToList();
        foreach (var header in added)
        {
            Offer($"{header} first in {owner.GetType().Name}", (bounds[0], 0, Indented(header + "\n    pass", indent)));
            Offer($"{header} last in {owner.GetType().Name}", (ends, 0, EndsLine(_source[..ends]) + Indented(header + "\n    pass", indent)));
        }

        Offer($"doubled {keyword}", (ends, 0, EndsLine(_source[..ends]) + blocks[0]));
        for (var i = 0; i < blocks.Count; i++)
        {
            Offer($"dropped {keyword} {(i == 0 ? "first" : i == blocks.Count - 1 ? "last" : "inner")}", (bounds[i], bounds[i + 1] - bounds[i], ""));
            if (LineText(arms[i].Line).IndexOf(':') is > 0 and var colon)
                Offer($"{keyword} with a guard", (LineStart(arms[i].Line) + LineText(arms[i].Line).LastIndexOf(':'), 0, " if True"));
        }

        if (blocks.Count > 1)
            Offer($"reversed {keyword}", (bounds[0], ends - bounds[0], string.Concat(Enumerable.Reverse(blocks))));
    }

    // ---- headers ----

    private void Header(FunctionDef def, Statement? type)
    {
        var owner = type?.GetType().Name ?? "Module";
        DecoratorsOf(def, def.Decorators, $"FunctionDef in {owner}");
        if (NameOf(def.NameLineStart, def.NameColumnStart, def.Name) is not { } name)
            return;
        foreach (var other in Dunders)
            Offer($"function named {other} in {owner}", (name.Start, name.Length, other));

        var open = _source.IndexOf('(', name.End);
        var keyword = _source.LastIndexOf("def", name.Start, StringComparison.Ordinal);
        if (open < 0 || keyword < 0)
            return;
        Offer(def.IsAsync ? $"function no longer async in {owner}" : $"async function in {owner}",
            def.IsAsync ? (_source.LastIndexOf("async", name.Start, StringComparison.Ordinal), keyword - _source.LastIndexOf("async", name.Start, StringComparison.Ordinal), "") : (keyword, 0, "async "));
        foreach (var put in TypeParameters.Where(_ => def.TypeParameters.IsDefaultOrEmpty))
            Offer($"function with {put} in {owner}", (name.End, 0, put));

        var parameters = def.Parameters.Where(p => p.Span is not null).ToList();
        for (var i = 0; i < parameters.Count; i++)
        {
            var span = parameters[i].Span!.Value;
            var end = i + 1 < parameters.Count ? parameters[i + 1].Span!.Value.Start : span.End;
            var which = $"{(parameters[i].Name == "self" ? "self" : i == parameters.Count - 1 ? "last" : "inner")} parameter in {owner}";
            Offer($"dropped {which}", (span.Start, end - span.Start, ""));
            Offer($"doubled {which}", (span.Start, 0, Text(span) + ", "));
            foreach (var put in new[] { "v_", "v_: int", "v_: int = 1", "v_: int = None", "v_: list[int] = []", "v_: int = missing_", "*v_: int", "*", "/", "self", "cls", "v_: int = (1 + 1)", "v_: str = \"a\" + \"b\"", "v_: str = f\"{1}\"", "v_: int = print()", "v_: object = lambda: 1", "print: int", "badName: int" })
            {
                Offer($"{put} before {which}", (span.Start, 0, put + ", "));
                Offer($"{put} for {which}", (span.Start, span.Length, put));
                Offer($"{put} after {which}", (span.End, 0, ", " + put));
            }

            if (parameters[i].Type?.Span is { } annotation)
                Offer($"{which} without its type", (span.Start, annotation.End - span.Start, parameters[i].Name));
        }

        if (def.ReturnType?.Span is { } returned)
        {
            var arrow = _source.LastIndexOf("->", returned.Start, StringComparison.Ordinal);
            Offer($"function without its return type in {owner}", (arrow, returned.End - arrow, ""));
        }
        else if (_source.IndexOf(')', parameters.Count > 0 ? parameters[^1].Span!.Value.End : open) is > 0 and var close)
        {
            foreach (var put in Types.Where(t => !t.Contains('@')))
                Offer($"function returning {put} in {owner}", (close + 1, 0, " -> " + put));
        }
    }

    private void TypeHeader(Statement type)
    {
        var (name, line, column, decorators, bases, generics) = type switch
        {
            ClassDef c => (c.Name, c.NameLineStart, c.NameColumnStart, c.Decorators, c.BaseClasses, c.TypeParameters),
            StructDef s => (s.Name, s.NameLineStart, s.NameColumnStart, s.Decorators, s.BaseClasses, s.TypeParameters),
            InterfaceDef i => (i.Name, i.NameLineStart, i.NameColumnStart, i.Decorators, i.BaseInterfaces, i.TypeParameters),
            EnumDef e => (e.Name, e.NameLineStart, e.NameColumnStart, e.Decorators, [], []),
            UnionDef u => (u.Name, u.NameLineStart, u.NameColumnStart, u.Decorators, [], u.TypeParameters),
            _ => ("", 0, 0, [], ImmutableArray<TypeAnnotation>.Empty, ImmutableArray<TypeParameterDef>.Empty),
        };
        var kind = type.GetType().Name;
        DecoratorsOf(type, decorators, kind);
        if (NameOf(line, column, name) is not { } span)
            return;
        var start = LineStart(line) + IndentOf(line);
        foreach (var keyword in new[] { "class", "struct", "interface", "enum", "union" })
            Offer($"{kind} as {keyword}", (start, span.Start - start, keyword + " "));
        foreach (var other in new[] { "bad_name", "BADNAME", "list", "print", "Exception", "_Hidden" })
        {
            Offer($"{kind} named {other}", (span.Start, span.Length, other));
            Offer($"{kind} named {other} everywhere", Everywhere(name, other));
        }

        foreach (var put in TypeParameters.Where(_ => generics.IsDefaultOrEmpty))
            Offer($"{kind} with {put}", (span.End, 0, put));
        if (!bases.IsDefaultOrEmpty && bases.All(b => b.Span is not null))
        {
            var (from, to) = (bases[0].Span!.Value.Start, bases[^1].Span!.Value.End);
            foreach (var put in Bases)
            {
                Offer($"{kind} on {put}", (from, to - from, put.Replace("@", name, StringComparison.Ordinal)));
                Offer($"{kind} also on {put}", (to, 0, ", " + put.Replace("@", name, StringComparison.Ordinal)));
            }

            Offer($"{kind} on the same twice", (to, 0, ", " + Text(bases[0].Span!.Value)));
            Offer($"{kind} on nothing", (from - 1, to - from + 2, ""));
            if (bases.Length > 1)
                Offer($"{kind} on the last base first", (from, to - from, string.Join(", ", bases.Reverse().Select(b => Text(b.Span!.Value)))));
        }
        else if (generics.IsDefaultOrEmpty && bases.IsDefaultOrEmpty)
        {
            foreach (var put in Bases)
                Offer($"{kind} newly on {put}", (span.End, 0, $"({put.Replace("@", name, StringComparison.Ordinal)})"));
        }
    }

    private void DecoratorsOf(Statement owner, ImmutableArray<Decorator> decorators, string kind)
    {
        var first = LineStart(FirstLine(owner));
        var indent = owner.ColumnStart - 1;
        var takesNone = SemanticFactShapes.SlotsOf(owner.GetType()).All(s => s.Name != "Decorators");
        foreach (var put in Decorators.Take(takesNone ? 1 : Decorators.Length))
            Offer($"@{put} on {kind}", (first, 0, Indented("@" + put, indent)));
        foreach (var decorator in decorators.Where(d => d.LineStart > 0 && IndentOf(d.LineStart) == indent))
        {
            var (from, to) = (LineStart(decorator.LineStart), LineStart(decorator.LineEnd + 1));
            Offer($"without @{decorator.Name} on {kind}", (from, to - from, ""));
            Offer($"doubled @{decorator.Name} on {kind}", (from, 0, _source[from..to]));
            if (decorator.Arguments.Length + decorator.KeywordArguments.Length > 0)
                Offer($"@{decorator.Name} without arguments on {kind}", (from, to - from, Indented("@" + decorator.Name, indent)));
        }
    }

    private void WholeProgram(Module module)
    {
        foreach (var import in module.Body.OfType<FromImportStatement>())
        {
            if (import.Span is { } span)
            {
                Offer("from-import of everything", (span.Start, span.Length, $"from {import.Module} import *"));
                Offer("from-import of a missing name", (span.Start, span.Length, $"from {import.Module} import missing_"));
                Offer("from-import from a missing module", (span.Start, span.Length, "from missing_ import v_"));
                Offer("from-import as something unused", (span.End, 0, "\n" + Text(span) + " as v_"));
            }
        }

        Offer("no main", Everywhere("main", "other_main"));
    }

    // ---- text ----

    private string Text(TextSpan span) => _source.Substring(span.Start, span.Length);
    private int LineStart(int line) => line - 1 < _lineStarts.Length ? _lineStarts[Math.Max(0, line - 1)] : _source.Length;
    private string LineText(int line) => _source[LineStart(line)..LineStart(line + 1)].TrimEnd('\n');
    private int IndentOf(int line) => LineText(line).TakeWhile(c => c == ' ').Count();

    /// <summary>The line of the first decorator, or of the statement.</summary>
    private int FirstLine(Statement statement)
    {
        var line = statement.LineStart;
        var slot = SemanticFactShapes.SlotsOf(statement.GetType()).FirstOrDefault(s => s.Name == "Decorators");
        if (slot?.Read(statement) is ImmutableArray<Decorator> { IsDefaultOrEmpty: false } decorators)
            line = Math.Min(line, decorators.Where(d => d.LineStart > 0).Select(d => d.LineStart).DefaultIfEmpty(line).Min());
        return line;
    }

    /// <summary>The last line of anything inside: a compound statement ends where its last child does.</summary>
    private static int LastLine(object node)
    {
        var last = node is Node n ? n.LineEnd : 0;
        foreach (var slot in SemanticFactShapes.SlotsOf(node.GetType()))
        {
            if (slot.Read(node) is { } value)
                last = ChildrenIn(value).Select(LastLine).Append(last).Max();
        }

        return last;
    }

    private TextSpan? NameOf(int line, int column, string name)
    {
        var start = line < 1 ? -1 : LineStart(line) + column - 1;
        return start >= 0 && start + name.Length <= _source.Length && string.CompareOrdinal(_source, start, name, 0, name.Length) == 0
            ? new TextSpan(start, name.Length) : null;
    }

    private (int, int, string)[] Everywhere(string name, string other) =>
        Regex.Matches(_source, $@"(?<![\w`]){Regex.Escape(name)}(?![\w`])").Select(m => (m.Index, m.Length, other)).ToArray();

    private static string Indented(string text, int indent) =>
        string.Concat(text.Split('\n').Select(l => new string(' ', indent) + l + "\n"));

    /// <summary>The lines of a block further in or out; lines that are not as deep keep what they have.</summary>
    private static string Shift(string block, int by) => string.Concat(EndLine(block).TrimEnd('\n').Split('\n').Select(l =>
        (l.Length == 0 ? "" : by >= 0 ? new string(' ', by) + l : l[Math.Min(-by, l.TakeWhile(c => c == ' ').Count())..]) + "\n"));

    private static string EndLine(string text) => text.Length == 0 || text.EndsWith('\n') ? text : text + "\n";
    private static string EndsLine(string text) => text.Length == 0 || text.EndsWith('\n') ? "" : "\n";
}
