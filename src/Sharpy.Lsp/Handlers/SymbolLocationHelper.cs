using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using Sharpy.Compiler.Semantic;
using LspRange = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace Sharpy.Lsp.Handlers;

/// <summary>
/// Shared helpers for converting a <see cref="Symbol"/>'s declaration location
/// and a <see cref="SymbolReference"/>'s extent to LSP locations and ranges.
/// </summary>
internal static class SymbolLocationHelper
{
    /// <summary>
    /// Creates an LSP <see cref="Location"/> from a symbol's declaration metadata.
    /// Returns null if the symbol has no declaration span.
    /// </summary>
    public static Location? GetSymbolLocation(Symbol symbol, string fallbackUri)
    {
        if (symbol.DeclarationSpan == null)
            return null;

        return new Location
        {
            Uri = ToDocumentUri(symbol.DeclaringFilePath ?? fallbackUri),
            Range = NameRange(symbol)
        };
    }

    /// <summary>
    /// The document a <c>file://</c> URI or a file system path names.
    /// </summary>
    internal static DocumentUri ToDocumentUri(string filePathOrUri) =>
        filePathOrUri.StartsWith("file://", StringComparison.Ordinal)
            ? DocumentUri.From(filePathOrUri)
            : DocumentUri.FromFileSystemPath(filePathOrUri);

    /// <summary>
    /// The range of the symbol's name token at its declaration.
    /// </summary>
    internal static LspRange NameRange(Symbol symbol) =>
        RangeAt(symbol.EffectiveNameLine ?? 1, symbol.EffectiveNameColumn ?? 1,
            SymbolExtents.NameExtentLength(symbol));

    /// <summary>
    /// The range one reference to <paramref name="symbolName"/> occupies.
    /// </summary>
    internal static LspRange ReferenceRange(SymbolReference reference, string symbolName) =>
        RangeAt(reference.Line, reference.Column,
            SymbolExtents.ReferenceExtentLength(reference, symbolName));

    /// <summary>
    /// The single-line LSP range of <paramref name="length"/> characters at a 1-based compiler position.
    /// </summary>
    private static LspRange RangeAt(int compilerLine, int compilerColumn, int length)
    {
        var line = System.Math.Max(0, compilerLine - 1);
        var column = System.Math.Max(0, compilerColumn - 1);

        return new LspRange(new Position(line, column), new Position(line, column + length));
    }
}
