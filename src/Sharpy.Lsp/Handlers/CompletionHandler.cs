using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Services;
using Sharpy.Compiler.Text;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// Handles textDocument/completion requests.
/// Provides scope-aware, member, and type completions.
/// </summary>
internal sealed class SharpyCompletionHandler : CompletionHandlerBase
{
    private static readonly AstPositionService PositionService = new();

    private readonly LanguageService _languageService;
    private readonly CompilerApi _api;

    public SharpyCompletionHandler(LanguageService languageService, CompilerApi api)
    {
        _languageService = languageService;
        _api = api;
    }

    public override async Task<CompletionList> Handle(CompletionParams request, CancellationToken ct)
    {
        var uri = request.TextDocument.Uri.ToString();
        var analysis = await _languageService.GetAnalysisAsync(uri, ct).ConfigureAwait(false);
        var (line, col) = PositionConverter.ToCompiler(request.Position);
        var isMemberRequest = request.Context?.TriggerCharacter == ".";

        if (analysis?.SymbolTable == null)
        {
            // The buffer does not analyse. For a member request that is not an edge case, it is the
            // NORMAL state: an editor sends completion at the instant the user types '.', and a
            // trailing dot is the most common transient syntax error there is (measured: SPY0101,
            // with Ast, SymbolTable and SemanticQuery all null). "No analysis ⇒ no completion" made
            // member completion fire only on text that already compiles, which is when it is least
            // needed (#1360). Answer from the last good analysis instead, but only when the drift
            // check below can prove the stale tree still describes the code being asked about.
            //
            // Scope completion is deliberately NOT served this way: there is no comparable bound on
            // how stale a whole visible-symbol list may be, so it would be a guess wearing an
            // answer's clothes. That remains today's behaviour (empty).
            return isMemberRequest
                ? MemberCompletionsFromLastGoodAnalysis(uri, line, col)
                : new CompletionList();
        }

        var items = new System.Collections.Generic.List<CompletionItem>();

        // Check if this is a member completion (after '.')
        if (isMemberRequest && analysis.Ast != null && analysis.SemanticQuery != null)
        {
            // Return members when the receiver resolves; return EMPTY when it does not.
            // Falling through to scope completion for a dot-triggered request would dump every
            // visible symbol — none of which are reachable through that dot (#1360).
            TryAddMemberCompletions(analysis, line, col, items);
            return new CompletionList(items);
        }

        // Default: scope completion — all visible symbols
        foreach (var symbol in analysis.SymbolTable.GetVisibleSymbols())
        {
            items.Add(SymbolToCompletionItem(symbol));
        }

        if (analysis.Ast != null && _languageService.GetSourceText(uri) is { } text)
            AddN6KeywordCompletions(analysis.Ast, text, line, col, items);

        return new CompletionList(items);
    }

    /// <summary>
    /// <c>global</c> and <c>nonlocal</c> (N6, plan-074752 A8) are statement keywords of a
    /// function-like body, offered only at a statement's start (#2424 c17, plan-4f7aad T11) and
    /// where the checker accepts them: <c>global</c> in every function-like body
    /// (<see cref="FunctionLikeBodies"/>), <c>nonlocal</c> only where another function-like body
    /// encloses that one with no type body between, the one place it can name a binding (the
    /// checker's <c>FindNonlocalBinding</c> walk). Neither is offered at module level, in a type
    /// body, in a body's header (its name, parameters or return annotation), or inside an
    /// expression (mid-expression, an argument list, after a dot).
    /// </summary>
    /// <remarks>
    /// The body a statement start belongs to is decided by indentation, as the parser decides it
    /// (the offside rule): the statement at column <c>c</c> joins the innermost block, open at the
    /// last code line above it, whose header starts left of <c>c</c>. So a blank indented line
    /// after a body's last statement, which no node's span reaches, is still that body's.
    /// </remarks>
    private static void AddN6KeywordCompletions(
        Module ast, SourceText text, int line, int col, System.Collections.Generic.List<CompletionItem> items)
    {
        if (StatementStartColumn(text, line, col) is not { } statementColumn
            || InsideAContinuedConstruct(ast, line, col))
        {
            return;
        }

        var blocks = OpenBlocks(ast, text, line, statementColumn);

        int innermost = -1;
        for (var i = blocks.Count - 1; i >= 0; i--)
        {
            // The innermost block holder that is function-like or a type body decides; an `if`, a
            // loop, a `try` or a `with` sits inside its function's body.
            if (IsTypeBody(blocks[i]))
                return;

            if (FunctionLikeBodies(blocks[i]) is { } bodies)
            {
                // Off its bodies (on its header, an observer's header) is no statement position.
                if (!InAnyBody(bodies, line, col))
                    return;
                innermost = i;
                break;
            }
        }

        if (innermost < 0)
            return;

        items.Add(KeywordCompletionItem("global"));

        for (var i = innermost - 1; i >= 0; i--)
        {
            if (FunctionLikeBodies(blocks[i]) is not null)
            {
                items.Add(KeywordCompletionItem("nonlocal"));
                return;
            }

            if (IsTypeBody(blocks[i]))
                return;
        }
    }

    /// <summary>Whether a block holder is a type body, which no <c>global</c> / <c>nonlocal</c> crosses.</summary>
    private static bool IsTypeBody(Node block) => block is ClassDef or StructDef or InterfaceDef or EnumDef or UnionDef;

    /// <summary>
    /// The 1-based column of the statement the cursor starts, or null when the cursor is not at a
    /// statement's start: only indentation, then at most the word being typed, precedes it on its
    /// line.
    /// </summary>
    private static int? StatementStartColumn(SourceText text, int line, int col)
    {
        if (line < 1 || line > text.LineCount)
            return null;

        var lineText = text.GetLineText(line);
        var prefix = lineText.Substring(0, System.Math.Min(System.Math.Max(0, col - 1), lineText.Length));
        var indent = 0;
        while (indent < prefix.Length && (prefix[indent] == ' ' || prefix[indent] == '\t'))
            indent++;

        for (var i = indent; i < prefix.Length; i++)
        {
            var c = prefix[i];
            var wordChar = c == '_' || char.IsLetter(c) || (i > indent && char.IsDigit(c));
            if (!wordChar)
                return null;
        }

        return indent + 1;
    }

    /// <summary>
    /// Whether the cursor's line continues a construct begun on an earlier line that holds no
    /// statements: an expression (an argument list, a bracketed or continued operand) or a simple
    /// statement split over lines.
    /// </summary>
    private static bool InsideAContinuedConstruct(Module ast, int line, int col)
    {
        foreach (var node in PositionService.FindAllContainingNodes(ast, line, col))
        {
            if (node.LineStart < line && !HoldsStatements(node))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The block holders a statement at <paramref name="statementColumn"/> on
    /// <paramref name="line"/> sits in, outermost first: the nodes holding statements that are open
    /// at the last code line above it and start left of the statement's column (the offside rule).
    /// </summary>
    private static System.Collections.Generic.List<Node> OpenBlocks(
        Module ast, SourceText text, int line, int statementColumn)
    {
        var blocks = new System.Collections.Generic.List<Node>();
        for (var above = line - 1; above >= 1; above--)
        {
            var aboveText = text.GetLineText(above);
            var first = 0;
            while (first < aboveText.Length && char.IsWhiteSpace(aboveText[first]))
                first++;
            if (first == aboveText.Length || aboveText[first] == '#')
                continue;

            foreach (var node in PositionService.FindAllContainingNodes(ast, above, first + 1))
            {
                if (node is not Module && HoldsStatements(node) && node.ColumnStart < statementColumn)
                    blocks.Add(node);
            }

            break;
        }

        return blocks;
    }

    /// <summary>Whether a node holds statements of its own (a block holder: a def, a class, an
    /// <c>if</c>, a loop, a property or event accessor, …).</summary>
    private static bool HoldsStatements(Node node)
        => node is Module || node.GetChildNodes().Any(child => child is Statement);

    /// <summary>
    /// The statement bodies a node holds that the checker checks in a function-like scope of their
    /// own (<c>SymbolTable.ClassifyScope</c>'s <c>FunctionLike</c> family, each a
    /// <c>DeclareN6Names</c> call site): a def's (a method and an interface default method are
    /// defs), a property accessor's, a property observer's and an event accessor's. A lambda is
    /// function-like too but holds no statement. Null for a node that holds none; an empty body
    /// (an auto-property's, an auto-event's) holds no position.
    /// </summary>
    private static System.Collections.Generic.IEnumerable<(int LineStart, int HeaderLineEnd, System.Collections.Immutable.ImmutableArray<Statement> Body)>?
        FunctionLikeBodies(Node node) => node switch
        {
            FunctionDef def => new[] { (def.LineStart, def.HeaderLineEnd, def.Body) },
            PropertyDef property => property.Observers
                .Select(o => (o.LineStart, o.HeaderLineEnd, o.Body))
                .Prepend((property.LineStart, property.HeaderLineEnd, property.Body)),
            EventDef evt => new[] { (evt.LineStart, evt.HeaderLineEnd, evt.Body) },
            _ => null,
        };

    /// <summary>
    /// Whether a position the offside rule put inside a holder (<see cref="OpenBlocks"/>) is past
    /// one of its <paramref name="bodies"/>' headers: on a line after its header colon (a blank
    /// first line, a blank line after its last statement), or at or after its first statement. An
    /// observer's header line, and a body header split over lines, are no statement position.
    /// </summary>
    private static bool InAnyBody(
        System.Collections.Generic.IEnumerable<(int LineStart, int HeaderLineEnd, System.Collections.Immutable.ImmutableArray<Statement> Body)> bodies,
        int line, int col)
    {
        var inBody = false;
        foreach (var (lineStart, headerLineEnd, body) in bodies)
        {
            if (headerLineEnd > 0 && line >= lineStart && line <= headerLineEnd)
                return false;

            if (body.IsDefaultOrEmpty)
                continue;

            var first = body[0];
            inBody |= line > first.LineStart
                || (line == first.LineStart && col >= first.ColumnStart)
                || (headerLineEnd > 0 && line > headerLineEnd);
        }

        return inBody;
    }

    private static CompletionItem KeywordCompletionItem(string keyword) => new()
    {
        Label = keyword,
        Kind = CompletionItemKind.Keyword,
    };

    /// <summary>
    /// Adds the completions reachable through the dot at <paramref name="col"/>, returning false
    /// when the receiver offers none — in which case the caller falls through to scope completion,
    /// which is the behaviour that predates this extraction.
    /// </summary>
    private bool TryAddMemberCompletions(
        SemanticResult analysis, int line, int col,
        System.Collections.Generic.List<CompletionItem> items)
    {
        // Look at the node just before the dot. `col - 1` is the dot's own column, and a node's
        // ColumnEnd is exclusive, so this lands on the receiver rather than the member access.
        var node = _api.FindNodeAtPosition(analysis.Ast!, line, System.Math.Max(1, col - 1));
        if (node is not Expression expr)
            return false;

        var type = analysis.SemanticQuery!.GetEffectiveType(expr);
        if (type is UserDefinedType udt && udt.Symbol != null)
        {
            AddMemberCompletions(udt.Symbol, items);
            return true;
        }

        // A module receiver offers that module's exports (#851). Without this arm the request fell
        // through to the scope dump below, so `math.` suggested every visible symbol in the file —
        // the local variables, the user's own functions, the builtins — none of which are reachable
        // through that dot. Empty Exports still falls through: an unloaded module is better served
        // by the scope dump than by an empty list.
        if (type is ModuleType moduleType && moduleType.Symbol.Exports.Count > 0)
        {
            foreach (var (_, exported) in moduleType.Symbol.Exports)
            {
                items.Add(SymbolToCompletionItem(exported));
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Answers a member request from the document's last good analysis while the current text does
    /// not parse (#1360). Returns an empty list rather than a guess whenever the snapshot is
    /// missing or the drift check declines.
    /// </summary>
    private CompletionList MemberCompletionsFromLastGoodAnalysis(string uri, int line, int col)
    {
        var lastGood = _languageService.GetLastGoodAnalysis(uri);
        if (lastGood is not { } snapshot
            || snapshot.Analysis.Ast == null
            || snapshot.Analysis.SemanticQuery == null)
        {
            return new CompletionList();
        }

        var currentText = _languageService.GetSourceText(uri);
        if (currentText == null || !PrefixBeforeDotIsUnchanged(currentText, snapshot.SourceText, line, col))
            return new CompletionList();

        var items = new System.Collections.Generic.List<CompletionItem>();
        return TryAddMemberCompletions(snapshot.Analysis, line, col, items)
            ? new CompletionList(items)
            : new CompletionList();
    }

    /// <summary>
    /// The drift policy, stated rather than left implicit: answer from the stale tree only when
    /// every character BEFORE the trigger dot is byte-identical in the two texts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The stale tree is addressed by (line, column), so any edit that shifts what precedes the
    /// cursor — a line inserted above, a rename earlier on the same line — makes those coordinates
    /// name a different expression. Without this check the handler would happily read whatever the
    /// old tree had at that position: edit <c>print(foo)</c> into <c>print(bar.</c> and it would
    /// offer <c>foo</c>'s members, confidently and wrongly.
    /// </para>
    /// <para>
    /// Requiring an identical prefix is exactly satisfied by the case this exists for — the user
    /// typed one '.' at the end of otherwise unchanged text — and declines everything else. It is
    /// deliberately conservative: a declined request returns nothing, which is what it returned
    /// before, so the failure direction is unchanged behaviour rather than a wrong answer.
    /// </para>
    /// </remarks>
    private static bool PrefixBeforeDotIsUnchanged(
        SourceText current, SourceText stale, int line, int col)
    {
        if (line < 1 || line > current.LineCount)
            return false;

        var dotColumn = System.Math.Max(1, col - 1);
        var dotOffset = current.GetPosition(line, dotColumn);
        if (dotOffset < 0 || dotOffset > current.Length || dotOffset > stale.Length)
            return false;

        return string.CompareOrdinal(current.ToString(), 0, stale.ToString(), 0, dotOffset) == 0;
    }

    private static void AddMemberCompletions(TypeSymbol typeSymbol, System.Collections.Generic.List<CompletionItem> items)
    {
        foreach (var method in typeSymbol.Methods)
        {
            if (method.Name.StartsWith("__") && method.Name.EndsWith("__"))
                continue; // Skip dunder methods in completion

            var item = new CompletionItem
            {
                Label = method.Name,
                Kind = CompletionItemKind.Method,
                Detail = SymbolFormatter.FormatSymbol(method),
                Documentation = string.IsNullOrEmpty(method.Documentation) ? null : new MarkupContent
                {
                    Kind = MarkupKind.Markdown,
                    Value = method.Documentation
                },
            };
            items.Add(item);
        }

        foreach (var field in typeSymbol.Fields)
        {
            var item = new CompletionItem
            {
                Label = field.Name,
                Kind = CompletionItemKind.Field,
                Detail = SymbolFormatter.FormatSymbol(field),
                Documentation = string.IsNullOrEmpty(field.Documentation) ? null : new MarkupContent
                {
                    Kind = MarkupKind.Markdown,
                    Value = field.Documentation
                },
            };
            items.Add(item);
        }

        foreach (var prop in typeSymbol.Properties)
        {
            var item = new CompletionItem
            {
                Label = prop.Name,
                Kind = CompletionItemKind.Property,
                Documentation = string.IsNullOrEmpty(prop.Documentation) ? null : new MarkupContent
                {
                    Kind = MarkupKind.Markdown,
                    Value = prop.Documentation
                },
            };
            items.Add(item);
        }

        foreach (var evt in typeSymbol.Events)
        {
            var item = new CompletionItem
            {
                Label = evt.Name,
                Kind = CompletionItemKind.Event,
                Documentation = string.IsNullOrEmpty(evt.Documentation) ? null : new MarkupContent
                {
                    Kind = MarkupKind.Markdown,
                    Value = evt.Documentation
                },
            };
            items.Add(item);
        }
    }

    private static CompletionItem SymbolToCompletionItem(Symbol symbol)
    {
        var (kind, detail) = symbol switch
        {
            VariableSymbol v => (CompletionItemKind.Variable, SymbolFormatter.FormatSymbol(v)),
            FunctionSymbol f => (CompletionItemKind.Function, SymbolFormatter.FormatSymbol(f)),
            TypeSymbol t => (TypeKindToCompletionKind(t.TypeKind), SymbolFormatter.FormatSymbol(t)),
            ModuleSymbol m => (CompletionItemKind.Module, SymbolFormatter.FormatSymbol(m)),
            TypeAliasSymbol a => (CompletionItemKind.TypeParameter, SymbolFormatter.FormatSymbol(a)),
            _ => (CompletionItemKind.Text, symbol.Name)
        };

        var item = new CompletionItem
        {
            Label = symbol.Name,
            Kind = kind,
            Detail = detail,
            Documentation = string.IsNullOrEmpty(symbol.Documentation) ? null : new MarkupContent
            {
                Kind = MarkupKind.Markdown,
                Value = symbol.Documentation
            },
        };
        return item;
    }

    private static CompletionItemKind TypeKindToCompletionKind(TypeKind typeKind)
    {
        return typeKind switch
        {
            TypeKind.Class => CompletionItemKind.Class,
            TypeKind.Struct => CompletionItemKind.Struct,
            TypeKind.Interface => CompletionItemKind.Interface,
            TypeKind.Enum => CompletionItemKind.Enum,
            TypeKind.Union => CompletionItemKind.Enum,
            TypeKind.Delegate => CompletionItemKind.Function,
            _ => CompletionItemKind.Class
        };
    }

    public override Task<CompletionItem> Handle(CompletionItem request, CancellationToken cancellationToken)
    {
        // No resolve step needed for now
        return Task.FromResult(request);
    }

    protected override CompletionRegistrationOptions CreateRegistrationOptions(
        CompletionCapability capability,
        ClientCapabilities clientCapabilities)
    {
        return new CompletionRegistrationOptions
        {
            DocumentSelector = TextDocumentSelector.ForPattern("**/*.spy"),
            TriggerCharacters = new Container<string>(".", ":"),
            ResolveProvider = false
        };
    }
}
