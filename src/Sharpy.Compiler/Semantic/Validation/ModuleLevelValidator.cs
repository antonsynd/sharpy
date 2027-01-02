using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates module-level code adheres to entry point rules:
/// 1. Entry point files MUST have a main() function
/// 2. Module-level variable declarations MUST have type annotations
/// 3. No bare executable statements at module level
/// 4. A module-level <c>let</c> or <c>var</c> MUST have a type annotation (#1974): other modules
///    read its type. A type body's twin is <c>TypeBodyStatementValidator</c>
///
/// This validator runs early in the pipeline (Order 50) to catch structural
/// errors before other validators attempt to process invalid code.
/// </summary>
internal class ModuleLevelValidator : SemanticValidatorBase
{
    public override string Name => "ModuleLevelValidator";
    public override int Order => 50; // Very early, before signature validation (150)

    /// <summary>The SPY0340 text for an unannotated <c>let</c> or <c>var</c> at module level.</summary>
    internal static string ModuleIntroducerMessage(Introducer introducer)
        => $"A '{introducer.Prefix().TrimEnd()}' at module level needs a type: write '{introducer.Prefix()}x: T = ...'";

    private SemanticContext _context = null!;

    public override void Validate(Module module, SemanticContext context)
    {
        _context = context;
        context.Logger.LogDebug("Starting module-level validation");

        bool hasMainFunction = false;
        bool hasEscapedMain = false;
        var executableStatements = new List<Statement>();
        var untypedVariables = new List<VariableDeclaration>();
        var introductions = new List<Assignment>();

        // First pass: categorize all top-level statements
        foreach (var topLevel in module.Body)
        {
            // A statement-scoped @suppress wrapper (#1024/#1124) is transparent here — classify by
            // the inner statement so a `@suppress(...) import x` is still a valid module-level import.
            var stmt = topLevel.UnwrapDecorated();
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

                // `let x = e` and `var x = e`, which the parser reads as assignments: claimed before the
                // arm below, whose executable-statement text lacks the steer.
                case Assignment { Introducer: not Introducer.None } introduction:
                    introductions.Add(introduction);
                    break;

                case VariableDeclaration varDecl:
                    // Module-level variable declarations must have type annotations
                    if (varDecl.Type == null && !varDecl.IsConst)
                    {
                        untypedVariables.Add(varDecl);
                    }
                    // Const declarations without type annotation are OK (inferred from value)
                    break;

                case GlobalStatement:
                case NonlocalStatement:
                    // N6 (#2424): a declaration at module level is the type checker's SPY0623
                    // (plan-074752 D2), its one diagnostic.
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
                default:
                    // These, and any kind no arm names, are executable - not allowed at module level
                    executableStatements.Add(stmt);
                    break;
            }
        }

        // Report errors for untyped module-level variables
        foreach (var varDecl in untypedVariables)
        {
            AddError(_context,
                $"Top-level variable '{varDecl.Name}' requires a type annotation",
                varDecl,
                code: DiagnosticCodes.Semantic.ModuleLevelNoTypeAnnotation);
        }

        foreach (var introduction in introductions)
        {
            AddError(_context, ModuleIntroducerMessage(introduction.Introducer), introduction,
                code: DiagnosticCodes.Semantic.ModuleLevelExecutableStatement);
        }

        // Executable statements are never allowed at module level.
        // Entry points must use main(), library modules cannot have bare statements.
        foreach (var stmt in executableStatements)
        {
            AddError(_context,
                "Executable statements are not allowed at module level",
                stmt,
                code: DiagnosticCodes.Semantic.ModuleLevelExecutableStatement);
        }

        // Entry point files must have a main() function
        if (_context.IsEntryPoint && !hasMainFunction)
        {
            // Backticks mean the literal spelling, so `main` is not the entry point; steer the user
            // who meant one (owner ruling 2026-09-24, #2013).
            AddError(_context,
                hasEscapedMain
                    ? "Entry point file requires a 'main()' function; did you mean `main()` (without backticks)?"
                    : "Entry point file requires a 'main()' function",
                module,
                code: DiagnosticCodes.Validation.MissingMainFunction);
        }
    }
}
