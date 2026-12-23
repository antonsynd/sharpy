using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// What a navigation request points at: the document's analysis (its <c>Ast</c> and
/// <c>SemanticQuery</c> are non-null), the node under the cursor, and the 1-based compiler position.
/// </summary>
internal sealed record CursorTarget(SemanticResult Analysis, Node Node, int Line, int Column)
{
    /// <summary>
    /// Analyzes the document and finds the node at the position. Returns null when the document has
    /// no usable analysis or no node is there.
    /// </summary>
    internal static async Task<CursorTarget?> ResolveAsync(
        LanguageService languageService, CompilerApi api, string uri, Position position, CancellationToken ct)
    {
        var analysis = await languageService.GetAnalysisAsync(uri, ct).ConfigureAwait(false);

        if (analysis?.Ast == null || analysis.SemanticQuery == null)
            return null;

        var (line, col) = PositionConverter.ToCompiler(position);
        var node = api.FindNodeAtPosition(analysis.Ast, line, col);

        return node == null ? null : new CursorTarget(analysis, node, line, col);
    }
}
