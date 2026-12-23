using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// Handles textDocument/prepareTypeHierarchy requests.
/// Resolves the type symbol at the cursor position and returns a TypeHierarchyItem.
/// </summary>
internal sealed class SharpyTypeHierarchyPrepareHandler : TypeHierarchyPrepareHandlerBase
{
    private readonly LanguageService _languageService;
    private readonly CompilerApi _api;

    public SharpyTypeHierarchyPrepareHandler(LanguageService languageService, CompilerApi api)
    {
        _languageService = languageService;
        _api = api;
    }

    public override async Task<Container<TypeHierarchyItem>?> Handle(
        TypeHierarchyPrepareParams request,
        CancellationToken ct)
    {
        var uri = request.TextDocument.Uri.ToString();
        if (await CursorTarget.ResolveAsync(_languageService, _api, uri, request.Position, ct).ConfigureAwait(false)
            is not var (analysis, node, _, _))
            return null;

        var typeSymbol = ResolveTypeSymbol(node, analysis);
        if (typeSymbol == null)
            return null;

        var item = TypeHierarchyHelper.CreateItem(typeSymbol, uri);
        if (item == null)
            return null;

        return new Container<TypeHierarchyItem>(item);
    }

    private static TypeSymbol? ResolveTypeSymbol(Node node, SemanticResult analysis)
    {
        return node switch
        {
            ClassDef c => analysis.SymbolTable?.Lookup(c.Name) as TypeSymbol,
            StructDef s => analysis.SymbolTable?.Lookup(s.Name) as TypeSymbol,
            InterfaceDef i => analysis.SymbolTable?.Lookup(i.Name) as TypeSymbol,
            Identifier id => analysis.SemanticQuery!.GetIdentifierSymbol(id) as TypeSymbol,
            _ => null
        };
    }

    protected override TypeHierarchyRegistrationOptions CreateRegistrationOptions(
        TypeHierarchyCapability capability,
        ClientCapabilities clientCapabilities)
    {
        return new TypeHierarchyRegistrationOptions
        {
            DocumentSelector = TextDocumentSelector.ForPattern("**/*.spy")
        };
    }
}
