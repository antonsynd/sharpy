namespace Sharpy.Compiler.Parser.Ast;

/// <summary>
/// The keyword that introduces a binding, where one does: a name it introduces is always a new binding, never a store to a
/// binding that exists.
/// </summary>
public enum Introducer
{
    /// <summary>No keyword: the name rebinds a visible binding, or introduces one where there is none.</summary>
    None,

    /// <summary><c>let</c>: the binding is assigned once.</summary>
    Let,

    /// <summary><c>var</c>: the binding takes stores, as a keywordless one does.</summary>
    Var,
}

/// <summary>The source spelling of an <see cref="Introducer"/>.</summary>
internal static class IntroducerExtensions
{
    /// <summary>The keyword, or null for none.</summary>
    internal static string? Keyword(this Introducer introducer) => introducer switch
    {
        Introducer.None => null,
        Introducer.Let => "let",
        Introducer.Var => "var",
        _ => throw new System.ArgumentOutOfRangeException(nameof(introducer), introducer, "an introducer has a keyword"),
    };

    /// <summary>The keyword and the blank after it, or nothing.</summary>
    internal static string Prefix(this Introducer introducer) => introducer.Keyword() is { } keyword ? keyword + " " : "";
}
