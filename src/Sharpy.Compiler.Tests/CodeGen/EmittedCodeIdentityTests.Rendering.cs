using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Diagnostics;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>One input as text a person can diff, and the rules an input must meet whatever the other side says.</summary>
public partial class EmittedCodeIdentityTests
{
    /// <summary>
    /// Codes that mean the compiler broke rather than that it refused a program: the infrastructure range, a tree that
    /// does not print as it means, and the two generic code-generation failures.
    /// </summary>
    private static bool IsCompilerFailure(string? code) =>
        code is DiagnosticCodes.CodeGen.EmittedTreePrecedenceInversion or DiagnosticCodes.CodeGen.GeneratorExecutionError
            or DiagnosticCodes.CodeGen.InternalGeneratedCSharpParseError
        || (code is not null && code.StartsWith("SPY09", StringComparison.Ordinal));

    /// <summary>One input run and judged: its manifest entry, its text, and the configurations its emitter calls had.</summary>
    private sealed record Result(Recorded Recorded, string Text, IReadOnlyList<string> Seen)
    {
        public Detail? Detail { get; init; }
    }

    private static Result RunInput(Input input, Workspace workspace, TimeSpan? limit = null) => RunInput(input, input.Asked, workspace, limit);

    private static Result RunInput(Input input, Configuration passed, Workspace workspace, TimeSpan? limit = null)
    {
        if (RunWithin(LimitOf(input, limit), input, passed, workspace) is not { } outcome)
        {
            var asked = HeaderOf(input) + "=== no answer\n";
            return new Result(new Recorded(input.Group, input.Probe, 0, HashOf(asked), [], Unanswered: true, NeverFinishes: input.NeverFinishes), asked, []);
        }

        var facts = outcome.Detail is { } detail ? HashOf(detail.Text) : null;
        var failures = FailuresOf(input, outcome).Select(workspace.Normalize).ToList();
        var text = Render(input, outcome, workspace.Normalize) + (facts is null ? "" : $"=== facts {facts}\n");
        if (input.MayFail && failures.Count > 0)
        {
            text += "=== failures\n" + string.Concat(failures.Select(f => Escaped(f) + "\n"));
            failures.Clear();
        }

        failures.AddRange(outcome.Setup.Select(workspace.Normalize));
        return new Result(new Recorded(input.Group, input.Probe, outcome.Units.Count, HashOf(text), failures, facts,
            outcome.Diagnostics.Count(d => d.IsError), NeverFinishes: input.NeverFinishes), text,
            outcome.Calls.SelectMany(c => c.Seen).ToList())
        { Detail = outcome.Detail };
    }

    /// <summary>What makes an input red on its own: two compilers that fail alike would otherwise compare equal.</summary>
    private static List<string> FailuresOf(Input input, Outcome outcome)
    {
        var failures = new List<string>();
        if (outcome.Exception is { } thrown)
            failures.Add($"the compiler threw {thrown}");
        failures.AddRange(outcome.Calls.Where(c => c.Exception is not null).Select(c => $"the emitter threw {c.Exception}"));
        // The note that the limit was reached is of that range too, and an input with a limit asks for it.
        failures.AddRange(outcome.Diagnostics.Concat(outcome.Calls.SelectMany(c => c.Diagnostics))
            .Where(d => IsCompilerFailure(d.Code) && !(input.Asked.MaxErrors > 0 && d.Code == DiagnosticCodes.Infrastructure.TooManyErrors))
            .Select(d => $"compiler failure {d.Code}: {d.Message}").Distinct());

        if (input.MustEmit && outcome.Units.Count == 0)
            failures.Add("emitted nothing, and it must emit");
        if (input.MustEmit && outcome.Diagnostics.FirstOrDefault(d => d.IsError) is { } error)
            failures.Add($"reported {error.Code}, and it must compile: {error.Message}");

        var emitted = outcome.Calls.Count(c => !c.IsGenerator && c.Exception is null && !c.Diagnostics.Any(d => d.IsError));
        if (input.MayReuse ? emitted > outcome.Units.Count : emitted != outcome.Units.Count)
            failures.Add($"{outcome.Units.Count} units came out of {emitted} emitter calls without an error");
        failures.AddRange(outcome.Calls.SelectMany(c => ConfigurationMismatches(input.Asked, outcome, c)));
        return failures;
    }

    /// <summary>The context the emitter was given against the configuration the input asked for.</summary>
    private static IEnumerable<string> ConfigurationMismatches(Configuration asked, Outcome outcome, EmitterCall call)
    {
        string? Mismatch(string what, string got, string want) =>
            got == want ? null : $"{call.SourceFile}: emitted with {what} {got}, asked for {want}";

        var isAlone = outcome.Calls.Select(c => c.SourceFile).Distinct(StringComparer.Ordinal).Take(2).Count() == 1;
        var isEntry = !call.IsGenerator && asked.IsExecutable && call.SourceFile == outcome.EntryPath;
        var features = asked.Features.Concat(FutureImports(call.SourceFile)).Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal);
        return new[]
        {
            Mismatch("logging", OnOff(call.Logs), OnOff(!asked.Quiet)),
            Mismatch("test host", OnOff(call.Host), OnOff(asked.Host)),
            // The generator route has no #line switch: its context keeps the default.
            Mismatch("#line", OnOff(call.Lines), OnOff(asked.Lines || call.IsGenerator)),
            Mismatch("entry point", OnOff(call.IsEntryPoint), OnOff(isEntry)),
            Mismatch("namespace", call.Namespace, isAlone ? asked.NamespaceWhenAlone ?? asked.Namespace : asked.Namespace),
            Mismatch("features", string.Join(',', call.Features), string.Join(',', features)),
        }.OfType<string>();
    }

    /// <remarks>A program compiled from memory has the compiler's own name for a file; none of the inputs' has a feature.</remarks>
    private static IEnumerable<string> FutureImports(string? file) => file is null or "<source>" ? [] :
        File.ReadLines(file).Select(l => Regex.Match(l, @"^from __future__ import (?<names>[\w, ]+)")).Where(m => m.Success)
            .SelectMany(m => m.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    /// <summary>What the text says of the input itself.</summary>
    private static string HeaderOf(Input input) => string.Concat(
        new[] { $"input {input.Id}", $"asked {input.Asked}{(input.MustEmit ? " must-emit" : "")}", input.Note }.OfType<string>().Select(l => Escaped(l) + "\n"));

    private static string Render(Input input, Outcome outcome, Func<string?, string> normalize)
    {
        var text = new StringBuilder(HeaderOf(input));
        void Line(string line) => text.Append(Escaped(line)).Append('\n');
        void DiagnosticLines(IEnumerable<CompilerDiagnostic> diagnostics, string indent)
        {
            // The order of the files is not the compiler's promise and varies from run to run; the order within one is.
            foreach (var file in diagnostics.GroupBy(d => normalize(d.FilePath)).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                Line($"{indent}diagnostics of {file.Key}");
                foreach (var diagnostic in InOneOrder(file))
                    Line($"{indent}  {RenderDiagnostic(diagnostic, normalize)}");
            }
        }

        if (outcome.Exception is { } thrown)
            Line($"threw {normalize(thrown)}");
        DiagnosticLines(outcome.Diagnostics, "");
        if (outcome.Detail is { } detail)
        {
            Line("=== as reported");
            DiagnosticLines(detail.Reported, "");
        }

        foreach (var (path, unit) in outcome.Units.Select(u => (Path: normalize(u.Key), u.Value)).OrderBy(u => u.Path, StringComparer.Ordinal))
        {
            Line($"=== unit {path}");
            text.Append(normalize(unit)).Append('\n');
        }

        foreach (var (file, call) in outcome.Calls.Select(c => (File: normalize(c.SourceFile), c)).OrderBy(c => c.File, StringComparer.Ordinal)
            .ThenBy(c => c.c.Route, StringComparer.Ordinal))
        {
            Line($"=== emitter call {file} from {call.Route}");
            Line($"context host={OnOff(call.Host)} lines={OnOff(call.Lines)} entry={OnOff(call.IsEntryPoint)} init={OnOff(call.IsPackageInit)} "
                + $"namespace={call.Namespace} root={normalize(call.RootPath)} features={string.Join(',', call.Features)}");
            Line($"tree {call.Digest}");
            if (call.Exception is { } emitterThrew)
                Line($"threw {normalize(emitterThrew)}");
            foreach (var log in call.Log)
                Line($"log {normalize(log)}");
            DiagnosticLines(call.Diagnostics, "");
        }

        return text.ToString();
    }

    /// <summary>
    /// The control-flow validator reports the unreachable blocks of a function in the order of a hash set of blocks,
    /// which differs from run to run. Neighbouring reports of it are written by position; everything else keeps its place.
    /// </summary>
    private static List<CompilerDiagnostic> InOneOrder(IEnumerable<CompilerDiagnostic> diagnostics) =>
        InOneOrder(diagnostics, d => d.Code, d => (d.Line ?? 0, d.Column ?? 0));

    private static List<T> InOneOrder<T>(IEnumerable<T> diagnostics, Func<T, string?> code, Func<T, (int Line, int Column)> position)
    {
        var (all, run) = (new List<T>(), new List<T>());
        foreach (var diagnostic in diagnostics)
        {
            if (code(diagnostic) == DiagnosticCodes.Validation.UnreachableCodeWarning)
            {
                run.Add(diagnostic);
                continue;
            }

            Flush();
            all.Add(diagnostic);
        }

        Flush();
        return all;

        void Flush()
        {
            all.AddRange(run.OrderBy(position));
            run.Clear();
        }
    }

    private static string RenderDiagnostic(CompilerDiagnostic diagnostic, Func<string?, string> normalize)
    {
        var text = $"{diagnostic.Severity} {diagnostic.Code} {diagnostic.Line}:{diagnostic.Column} span={diagnostic.Span} "
            + $"{diagnostic.Phase}: {normalize(diagnostic.Message)}";
        foreach (var (key, value) in (diagnostic.Data ?? new Dictionary<string, string>()).OrderBy(d => d.Key, StringComparer.Ordinal))
            text += $" | {key}={normalize(value)}";
        foreach (var related in diagnostic.RelatedLocations ?? [])
            text += $" | related {normalize(related.FilePath)} {related.Line}:{related.Column} span={related.Span} {normalize(related.Message)}";
        // An empty list is not the same as none: the symbol cache writes the two apart.
        return diagnostic.RelatedLocations is { Count: 0 } ? text + " | related none" : text;
    }

    /// <summary>
    /// The emitter's own tree in three digests, because equal text can hide a different tree: every token's kind, text,
    /// value text and value with its CLR type; every node's kind and child count, in pre-order; and all trivia, whose
    /// structure (a directive's tokens and nodes) counts with the rest. A missing token, a syntax error and an inactive
    /// directive print like their opposites, so each is a number of its own.
    /// </summary>
    private static string TreeDigest(SyntaxNode root, Func<string?, string> normalize)
    {
        using Digest tokens = new(), nodes = new(), trivia = new();
        foreach (var token in root.DescendantTokens(descendIntoTrivia: true))
        {
            tokens.Add(token.RawKind);
            tokens.Add(Flags(token.IsMissing, token.ContainsDiagnostics));
            tokens.Add(normalize(token.Text));
            tokens.Add(normalize(token.ValueText));
            tokens.Add(token.Value?.GetType().FullName ?? "");
            tokens.Add(token.Value is null or string ? "" : Convert.ToString(token.Value, CultureInfo.InvariantCulture)!);
            AddTrivia(trivia, token.LeadingTrivia, normalize);
            AddTrivia(trivia, token.TrailingTrivia, normalize);
        }

        foreach (var node in root.DescendantNodesAndSelf(descendIntoTrivia: true))
        {
            nodes.Add(node.RawKind);
            nodes.Add(Flags(node.IsMissing, node.ContainsDiagnostics, node is DirectiveTriviaSyntax { IsActive: true }));
            nodes.Add(node.ChildNodesAndTokens().Count);
        }

        return $"tokens={tokens.Finish()} nodes={nodes.Finish()} trivia={trivia.Finish()}";
    }

    private static int Flags(params bool[] flags) => flags.Aggregate(0, (bits, flag) => bits * 2 + (flag ? 1 : 0));

    private static void AddTrivia(Digest digest, SyntaxTriviaList list, Func<string?, string> normalize)
    {
        digest.Add(list.Count);
        foreach (var item in list)
        {
            digest.Add(item.RawKind);
            digest.Add(normalize(item.ToFullString()));
        }
    }

    /// <summary>A hash over numbers and length-prefixed strings, so that no two sequences run together.</summary>
    private sealed class Digest : IDisposable
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private readonly ArrayBufferWriter<byte> _pending = new(1 << 16);

        public void Add(int number)
        {
            BinaryPrimitives.WriteInt32LittleEndian(_pending.GetSpan(sizeof(int)), number);
            _pending.Advance(sizeof(int));
        }

        public void Add(string text)
        {
            Add(text.Length);
            _pending.Write(MemoryMarshal.AsBytes(text.AsSpan())); // not an Encoding: it would merge lone surrogates
            if (_pending.WrittenCount > 1 << 15)
                Flush();
        }

        public string Finish()
        {
            Flush();
            return Convert.ToHexString(_hash.GetHashAndReset())[..16];
        }

        public void Dispose() => _hash.Dispose();

        private void Flush()
        {
            _hash.AppendData(_pending.WrittenSpan);
            _pending.ResetWrittenCount();
        }
    }

    private static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string OnOff(bool value) => value ? "on" : "off";
}
