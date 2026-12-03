using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sharpy.Compiler.Tests.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace Sharpy.Compiler.Tests.Conformance;

/// <summary>
/// plan-074752 D1's inventory (#2424): every production member that names <c>PassStatement</c> — the AST's other
/// no-operand statement, so the one every walker, switch, comparer and printer already has to place — names both
/// <c>GlobalStatement</c> and <c>NonlocalStatement</c> too, or is exempt here with its reason.
///
/// <para><b>The scan.</b> Every non-test <c>.cs</c> under <c>src/</c> is parsed with Roslyn; a mention is an
/// <see cref="IdentifierNameSyntax"/> spelled <c>PassStatement</c> (a pattern, <c>nameof</c>, a parameter type, a
/// <c>new</c>), never a comment or a doc <c>cref</c>. A site is the enclosing member,
/// <c>file::Type.Member</c> (<see cref="DispatchSiteScan.EnclosingContext"/>); each declaration of it is judged on its
/// own, so one overload cannot cover for another.</para>
///
/// <para><b>Per-kind members.</b> A member whose own name holds <c>PassStatement</c> (<c>VisitPassStatement</c>,
/// <c>ParsePassStatement</c>) is the kind's arm of a per-kind family: its type declaration must declare the same name
/// with <c>GlobalStatement</c> and with <c>NonlocalStatement</c>.</para>
///
/// <para><b>Pinned.</b> <see cref="Sites"/> is the measured inventory: a new member naming <c>PassStatement</c> is red
/// until it is listed, so a new dispatch site is placed for the N6 statements when it is written.</para>
/// </summary>
public class DeclarationStatementDispatchTests
{
    private const string Pass = "PassStatement";
    private static readonly string[] Declarations = { "GlobalStatement", "NonlocalStatement" };

    private readonly ITestOutputHelper _output;

    public DeclarationStatementDispatchTests(ITestOutputHelper output) => _output = output;

    /// <summary>Sites exempt from naming the two nodes, each with why.</summary>
    private static readonly Dictionary<string, string> Exempt = new(StringComparer.Ordinal)
    {
        ["src/Sharpy.Compiler/Shared/AstHelper.cs::AstHelper.IsAbstractStubBody"] =
            "a stub body is a lone `pass` or `...`: a body holding `global x` is not a stub, so the two nodes must NOT be named here",
    };

    /// <summary>The measured inventory: every production member naming <c>PassStatement</c>.</summary>
    private static readonly string[] Sites =
    {
        "src/Sharpy.Compiler/CodeGen/RoslynEmitter.ClassMembers.cs::RoslynEmitter.GenerateClassMembers",
        "src/Sharpy.Compiler/CodeGen/RoslynEmitter.ClassMembers.cs::RoslynEmitter.GenerateInterfaceMembersCore",
        "src/Sharpy.Compiler/CodeGen/RoslynEmitter.Statements.cs::RoslynEmitter.GenerateBodyStatements",
        "src/Sharpy.Compiler/Parser/Ast/AstVisitor.cs::AstVisitor.Visit",
        "src/Sharpy.Compiler/Parser/Ast/AstVisitor.cs::AstVisitor.VisitPassStatement",
        "src/Sharpy.Compiler/Parser/Ast/AstVisitor.cs::AstVisitor`1.Visit",
        "src/Sharpy.Compiler/Parser/Ast/AstVisitor.cs::AstVisitor`1.VisitPassStatement",
        "src/Sharpy.Compiler/Parser/Parser.Statements.cs::Parser.ParsePassStatement",
        "src/Sharpy.Compiler/Pretty/AstNormalizer.cs::AstNormalizer.VisitPassStatement",
        "src/Sharpy.Compiler/Pretty/StructuralEqualityComparer.cs::StructuralEqualityComparer.Equals",
        "src/Sharpy.Compiler/Pretty/UnparseVisitor.Statements.cs::UnparseVisitor.VisitPassStatement",
        "src/Sharpy.Compiler/Semantic/TypeChecker.cs::TypeChecker.CheckStatementCore",
        "src/Sharpy.Compiler/Semantic/Validation/ModuleLevelValidator.cs::ModuleLevelValidator.Validate",
        "src/Sharpy.Compiler/Semantic/Validation/UnusedVariableValidator.cs::UnusedVariableValidator.CollectFromStatement",
        "src/Sharpy.Compiler/Services/AstFingerprint.cs::AstFingerprint.StatementStructuralEquals",
        "src/Sharpy.Compiler/Shared/AstHelper.cs::AstHelper.IsAbstractStubBody",
    };

    [Fact]
    public void EveryPassStatementSite_NamesBothDeclarationStatements()
    {
        var mentions = Scan();
        var problems = new List<string>();

        foreach (var site in mentions)
        {
            if (Exempt.ContainsKey(site.Key))
                continue;

            if (site.Member.Contains(Pass, StringComparison.Ordinal))
            {
                foreach (var kind in Declarations)
                {
                    var sibling = site.Member.Replace(Pass, kind, StringComparison.Ordinal);
                    if (!site.TypeMemberNames.Contains(sibling))
                        problems.Add($"{site.Key} (line {site.Line}): per-kind member, and its type declares no {sibling}");
                }
                continue;
            }

            foreach (var kind in Declarations.Where(k => !site.Names.Contains(k)))
                problems.Add($"{site.Key} (line {site.Line}): names {Pass} and not {kind}");
        }

        foreach (var site in mentions.Select(m => m.Key).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            _output.WriteLine($"SITE {site}{(Exempt.ContainsKey(site) ? "  [exempt]" : "")}");

        problems.Should().BeEmpty("every member naming PassStatement names GlobalStatement and NonlocalStatement (plan-074752 D1)");
    }

    [Fact]
    public void Inventory_IsTheMeasuredSiteList()
    {
        var found = Scan().Select(m => m.Key).Distinct().ToList();

        found.Should().BeEquivalentTo(Sites,
            "a member that starts naming PassStatement is listed here when it is written, and a removed one leaves the list");
        Exempt.Keys.Should().BeSubsetOf(Sites, "an exemption names a live site");
    }

    private sealed record Mention(string Key, string Member, int Line, HashSet<string> Names, HashSet<string> TypeMemberNames);

    /// <summary>One entry per member DECLARATION that names <c>PassStatement</c>.</summary>
    private static List<Mention> Scan()
    {
        var repoRoot = DispatchSiteScan.FindRepoRoot();
        var srcDir = Path.Combine(repoRoot, "src");
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.GetDirectories(srcDir)
            .Where(d => !Path.GetFileName(d).EndsWith("Tests", StringComparison.Ordinal)
                        && Path.GetFileName(d) != "Sharpy.TestInfrastructure")
            .SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        files.Should().Contain(f => f.EndsWith($"Parser{sep}Ast{sep}AstVisitor.cs", StringComparison.Ordinal), "the scan reads the compiler's sources");

        var result = new List<Mention>();
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            if (!text.Contains(Pass, StringComparison.Ordinal))
                continue;

            var root = CSharpSyntaxTree.ParseText(text, path: file).GetRoot();
            var relative = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');

            var byMember = root.DescendantNodes().OfType<IdentifierNameSyntax>()
                .Where(id => id.Identifier.ValueText == Pass)
                .Select(id => (Id: id, Member: id.Ancestors().OfType<MemberDeclarationSyntax>()
                    .FirstOrDefault(m => m is not BaseTypeDeclarationSyntax and not BaseNamespaceDeclarationSyntax)))
                .Where(x => x.Member != null)
                .GroupBy(x => x.Member!);

            foreach (var group in byMember)
            {
                var member = group.Key;
                var context = DispatchSiteScan.EnclosingContext(group.First().Id);
                var names = member.DescendantNodes().OfType<IdentifierNameSyntax>()
                    .Select(i => i.Identifier.ValueText)
                    .ToHashSet(StringComparer.Ordinal);
                var typeMembers = (member.Parent as TypeDeclarationSyntax)?.Members
                    .Select(MemberName).Where(n => n != null).Select(n => n!)
                    .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
                var line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                result.Add(new Mention($"{relative}::{context}", MemberName(member) ?? context, line, names, typeMembers));
            }
        }

        return result;
    }

    private static string? MemberName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax m => m.Identifier.ValueText,
        PropertyDeclarationSyntax p => p.Identifier.ValueText,
        ConstructorDeclarationSyntax c => c.Identifier.ValueText,
        FieldDeclarationSyntax f => f.Declaration.Variables.FirstOrDefault()?.Identifier.ValueText,
        _ => null,
    };
}
