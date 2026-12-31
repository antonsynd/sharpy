using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// Handles textDocument/references requests.
/// Returns all locations where a symbol is referenced.
/// </summary>
internal sealed class SharpyReferencesHandler : ReferencesHandlerBase
{
    private readonly SharpyWorkspace _workspace;
    private readonly LanguageService _languageService;
    private readonly CompilerApi _api;

    public SharpyReferencesHandler(SharpyWorkspace workspace, LanguageService languageService, CompilerApi api)
    {
        _workspace = workspace;
        _languageService = languageService;
        _api = api;
    }

    public override async Task<LocationContainer?> Handle(ReferenceParams request, CancellationToken ct)
    {
        var uri = request.TextDocument.Uri.ToString();
        if (await CursorTarget.ResolveAsync(_languageService, _api, uri, request.Position, ct).ConfigureAwait(false)
            is not var (analysis, node, line, col))
            return null;

        var query = analysis.SemanticQuery!;
        var symbol = DeclarationCursorResolver.Resolve(node, query, line, col, logger: null);

        if (symbol == null)
            return null;

        var locations = new System.Collections.Generic.List<Location>();
        var seen = new RangeDedupe();
        var bindings = DeclarationCursorResolver.BindingSet(symbol, analysis);

        foreach (var binding in bindings)
        {
            if (request.Context.IncludeDeclaration && binding.EffectiveNameLine != null)
            {
                var declUri = SymbolLocationHelper.ToDocumentUri(binding.DeclaringFilePath ?? uri);
                var declRange = SymbolLocationHelper.NameRange(binding);

                if (seen.IsFirst(declUri, declRange))
                {
                    locations.Add(new Location { Uri = declUri, Range = declRange });
                }
            }

            var references = query.GetReferences(binding);
            AddReferenceLocations(locations, seen, references, binding.Name, uri);
        }

        // Collect references from other workspace files
        await VisitOtherFilesAsync(
            _workspace, _languageService, uri, symbol, "Finding references", "Searching",
            (references, otherUri) => AddReferenceLocations(locations, seen, references, symbol.Name, otherUri),
            ct).ConfigureAwait(false);

        return new LocationContainer(locations);
    }

    /// <summary>
    /// Finds <paramref name="symbol"/>'s references in every open document except
    /// <paramref name="uri"/> and hands each document's references to <paramref name="visit"/>,
    /// reporting progress under <paramref name="title"/> as "<paramref name="verb"/> file".
    /// A document that fails to analyze, or whose visit throws, is skipped.
    /// </summary>
    internal static async Task VisitOtherFilesAsync(
        SharpyWorkspace workspace,
        LanguageService languageService,
        string uri,
        Compiler.Semantic.Symbol symbol,
        string title,
        string verb,
        Action<IReadOnlyList<Compiler.Semantic.SymbolReference>, string> visit,
        CancellationToken ct)
    {
        var allUris = workspace.GetAllDocumentUris();
        var otherUris = allUris.Where(u => !string.Equals(u, uri, StringComparison.Ordinal)).ToList();

        if (otherUris.Count > 0)
        {
            var reporter = languageService.ProgressReporter;
            using var progress = reporter != null
                ? await reporter.BeginAsync(title, ct).ConfigureAwait(false)
                : ProgressScope.NoOp;

            for (var i = 0; i < otherUris.Count; i++)
            {
                var otherUri = otherUris[i];
                progress.Report(
                    $"{verb} {System.IO.Path.GetFileName(LanguageService.UriToFilePath(otherUri) ?? otherUri)}",
                    (i + 1) * 100 / otherUris.Count);

                try
                {
                    var otherAnalysis = await languageService.GetAnalysisAsync(otherUri, ct).ConfigureAwait(false);
                    if (otherAnalysis?.SemanticQuery == null)
                        continue;

                    var crossRefs = otherAnalysis.SemanticQuery.FindReferencesBySymbolIdentity(
                        symbol.Name, symbol.DeclaringFilePath);
                    visit(crossRefs, otherUri);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Skip files that fail to analyze
                }
            }
        }
    }

    private static void AddReferenceLocations(
        System.Collections.Generic.List<Location> locations,
        RangeDedupe seen,
        IReadOnlyList<Compiler.Semantic.SymbolReference> references,
        string symbolName,
        string fallbackUri)
    {
        foreach (var refLoc in references)
        {
            var refUri = SymbolLocationHelper.ToDocumentUri(refLoc.FilePath ?? fallbackUri);
            var refRange = SymbolLocationHelper.ReferenceRange(refLoc, symbolName);

            if (seen.IsFirst(refUri, refRange))
            {
                locations.Add(new Location { Uri = refUri, Range = refRange });
            }
        }
    }

    protected override ReferenceRegistrationOptions CreateRegistrationOptions(
        ReferenceCapability capability,
        ClientCapabilities clientCapabilities)
    {
        return new ReferenceRegistrationOptions
        {
            DocumentSelector = TextDocumentSelector.ForPattern("**/*.spy")
        };
    }
}
