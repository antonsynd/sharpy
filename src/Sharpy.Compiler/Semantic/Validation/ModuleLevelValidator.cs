using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Logging;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates module-level code adheres to entry point rules:
/// 1. Entry point files MUST have a main() function
/// 2. Module-level variable declarations MUST have type annotations
/// 3. No bare executable statements at module level
/// 4. No <c>let</c> at module level — module scope is <c>const</c>-only (#1974, R-BL); the
///    type-body twin of this refusal is <c>TypeBodyStatementValidator</c>
///
/// This validator runs early in the pipeline (Order 50) to catch structural
/// errors before other validators attempt to process invalid code.
/// </summary>
internal class ModuleLevelValidator : SemanticValidatorBase
{
    public override string Name => "ModuleLevelValidator";
    public override int Order => 50; // Very early, before signature validation (150)

    /// <summary>The SPY0340 text for a module-level <c>let</c> — the R-BL steer to <c>const</c> (#1974).</summary>
    internal const string ModuleLetMessage =
        "`let` declares a local binding and is not allowed at module level; "
        + "module-scope bindings are `const`: use 'const NAME[: T] = ...'";

    private ICompilerLogger _logger = NullLogger.Instance;
    private SemanticContext _context = null!;

    public override void Validate(Module module, SemanticContext context)
    {
        using var orderProbe32 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ModuleLevelValidator.cs:33");
        orderProbe32.At(34);
        _context = context;
        orderProbe32.At(35);
        _logger = context.Logger;
        orderProbe32.At(36);
        _logger.LogDebug("Starting module-level validation");

        orderProbe32.At(38);
        bool hasMainFunction = false;
        orderProbe32.At(39);
        bool hasEscapedMain = false;
        orderProbe32.At(40);
        var executableStatements = new List<Statement>();
        orderProbe32.At(41);
        var untypedVariables = new List<VariableDeclaration>();
        orderProbe32.At(42);
        var letStatements = new List<Statement>();

        // First pass: categorize all top-level statements
        orderProbe32.At(45);
        foreach (var topLevel in module.Body)
        {
            using var orderProbe45 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("ModuleLevelValidator.cs:46");
            // A statement-scoped @suppress wrapper (#1024/#1124) is transparent here — classify by
            // the inner statement so a `@suppress(...) import x` is still a valid module-level import.
            orderProbe45.At(49);
            var stmt = topLevel.UnwrapDecorated();
            orderProbe45.At(50);
            switch (stmt)
            {
                // The one entry predicate (#2013): an escaped `main` is an ordinary function.
                case FunctionDef funcDef when ModuleIdentifiers.IsEntryMain(funcDef):
                    hasMainFunction = true;
                    break;

                case FunctionDef funcDef when funcDef.Name == "main":
                    hasEscapedMain = true;
                    break;

                case FunctionDef:
                case ClassDef:
                case StructDef:
                case InterfaceDef:
                case EnumDef:
                case UnionDef:
                case DelegateDef:
                case PropertyDef:
                case TypeAlias:
                case ImportStatement:
                case FromImportStatement:
                    // These are valid module-level declarations
                    break;

                case EventDef:
                    // A declaration, not an executable statement. A module-level event IS refused — events
                    // live only in a class/struct/interface body — but that verdict is
                    // DeclarationPositionValidator's SPY0708 naming the kind (#2362, R-IK); this arm used to
                    // file it as executable (SPY0340), a wrong-kind second message. Listed explicitly because
                    // the default arm below files every unlisted statement as executable.
                    break;

                // `let` introduces a LOCAL binding; module scope is const-only (#1974, R-BL). Both
                // shapes must be claimed before the arms below: the annotated `let x: T = e` would
                // otherwise pass the VariableDeclaration arm as a valid module variable, and the bare
                // `let x = e` would get the generic executable-statement text without the steer.
                case Assignment { IsLet: true }:
                case VariableDeclaration { IsLet: true }:
                    letStatements.Add(stmt);
                    break;

                case VariableDeclaration varDecl:
                    // Module-level variable declarations must have type annotations
                    if (varDecl.Type == null && !varDecl.IsConst)
                    {
                        untypedVariables.Add(varDecl);
                    }
                    // Const declarations without type annotation are OK (inferred from value)
                    break;

                case ExpressionStatement:
                case Assignment:
                case IfStatement:
                case WhileStatement:
                case ForStatement:
                case TryStatement:
                case WithStatement:
                case AssertStatement:
                case ReturnStatement:
                case BreakStatement:
                case ContinueStatement:
                case RaiseStatement:
                case PassStatement:
                    // These are executable statements - not allowed at module level
                    executableStatements.Add(stmt);
                    break;

                case GlobalStatement:
                case NonlocalStatement:
                    // N6 (#2424): a declaration at module level is the type checker's SPY0623
                    // (plan-074752 D2), its one diagnostic.
                    break;

                default:
                    // Unknown statement type - treat as executable
                    executableStatements.Add(stmt);
                    break;
            }
        }

        // Report errors for untyped module-level variables
        orderProbe32.At(132);
        foreach (var varDecl in untypedVariables)
        {
            AddError(_context,
                $"Top-level variable '{varDecl.Name}' requires a type annotation",
                varDecl.LineStart, varDecl.ColumnStart, code: DiagnosticCodes.Semantic.ModuleLevelNoTypeAnnotation,
                span: varDecl.Span);
        }

        // A module-level `let` is refused under the same code as any other non-declaration
        // statement at module level, with the ruled steer to `const` (R-BL).
        orderProbe32.At(142);
        foreach (var stmt in letStatements)
        {
            AddError(_context,
                ModuleLetMessage,
                stmt.LineStart, stmt.ColumnStart, code: DiagnosticCodes.Semantic.ModuleLevelExecutableStatement,
                span: stmt.Span);
        }

        // Executable statements are never allowed at module level.
        // Entry points must use main(), library modules cannot have bare statements.
        orderProbe32.At(152);
        if (executableStatements.Count > 0)
        {
            foreach (var stmt in executableStatements)
            {
                AddError(_context,
                    "Executable statements are not allowed at module level",
                    stmt.LineStart, stmt.ColumnStart, code: DiagnosticCodes.Semantic.ModuleLevelExecutableStatement,
                    span: stmt.Span);
            }
        }

        // Entry point files must have a main() function
        orderProbe32.At(164);
        if (_context.IsEntryPoint && !hasMainFunction)
        {
            // Backticks mean the literal spelling, so `main` is not the entry point; steer the user
            // who meant one (owner ruling 2026-09-24, #2013).
            AddError(_context,
                hasEscapedMain
                    ? "Entry point file requires a 'main()' function; did you mean `main()` (without backticks)?"
                    : "Entry point file requires a 'main()' function",
                module.LineStart, module.ColumnStart, code: DiagnosticCodes.Validation.MissingMainFunction,
                span: module.Span);
        }
    }
}
