using Sharpy.Compiler.Shared;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Semantic;

/// <summary>
/// Analyzes module-level statements to detect variables with execution order issues.
/// A variable has execution order issues if it cannot safely be a static field initializer.
///
/// <para><b>Execution Order Issues Include:</b></para>
/// <list type="bullet">
/// <item><description>Assignment before declaration (e.g., x = 5 before x: int = 10)</description></item>
/// <item><description>Multiple declarations of the same variable</description></item>
/// <item><description>A variable created by assignment alone (no type annotation)</description></item>
/// </list>
///
/// <para>
/// What a declaration's initializer reads is NOT an issue (plan-775c50 D1, #2420): the
/// <c>CodeGenInfo</c> of a module-level <see cref="VariableDeclaration"/> does not depend on
/// its initializer, so a reference to it is emitted the same way whatever that initializer names.
/// </para>
/// </summary>
internal class ExecutionOrderAnalyzer
{
    /// <summary>
    /// The names among <paramref name="statements"/> that have execution order issues.
    /// </summary>
    public HashSet<string> Analyze(IReadOnlyList<Statement> statements)
    {
        // A decorated module-level declaration is refused (SPY0322), so only a bare
        // VariableDeclaration can name a const here.
        var constNames = new HashSet<string>();
        foreach (var statement in statements)
        {
            if (statement is VariableDeclaration varDecl
                && (varDecl.IsConst || NameFormDetector.IsConstantCaseName(varDecl.Name)))
                { }
        }

        var declared = new HashSet<string>();
        var withIssues = new HashSet<string>();
        foreach (var statement in statements)
        {
            if (statement is VariableDeclaration seen
                && (seen.IsConst || NameFormDetector.IsConstantCaseName(seen.Name)))
                constNames.Add(seen.Name);
            // @suppress wrapper (#1024): decorators are compile-time-only; the inner
            // assignment still participates in module-level execution ordering.
            var stmt = statement.UnwrapDecorated();

            if (stmt is VariableDeclaration varDecl && !constNames.Contains(varDecl.Name))
            {
                // Multiple declarations
                if (!declared.Add(varDecl.Name))
                    withIssues.Add(varDecl.Name);
            }
            else if (stmt is Assignment { Target: Identifier target }
                && !declared.Contains(target.Name) && !constNames.Contains(target.Name))
            {
                // A variable first created by an assignment is a local of Main(),
                // declared later or not.
                withIssues.Add(target.Name);
            }
        }
        return withIssues;
    }
}
