using Sharpy.Compiler.Logging;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Factory for creating pre-configured validation pipelines.
/// </summary>
internal static class ValidationPipelineFactory
{
    /// <summary>
    /// Create the default pipeline with all standard validators.
    /// Uses CFG-based control flow analysis which handles unreachable code
    /// detection, missing return paths, and break/continue validation via graph analysis.
    /// </summary>
    public static ValidationPipeline CreateDefault(ICompilerLogger? logger = null)
    {
        return new ValidationPipeline(logger)
            // Order values determine execution sequence
            .AddValidator(new ModuleLevelValidator())       // Order: 50 (earliest, validates module structure)
            .AddValidator(new TypeBodyStatementValidator()) // Order: 51 (statements in a class/struct/interface/union body — let is SPY0340)
            .AddValidator(new CircularImportUsageValidator()) // Order: 52 (deferred circular import usage)
            .AddValidator(new DeclarationPositionValidator()) // Order: 53 (type definition / import outside a declaring position — SPY0708)
            .AddValidator(new NamingConventionValidator())  // Order: 55 (naming convention warnings)
            .AddValidator(new TransitionWarningValidator()) // Order: 56 (Python/C# transition hints — SPY0470+)
            .AddValidator(new BuiltinNameShadowingValidator()) // Order: 57 (value-position builtin shadowing — SPY0483)
            .AddValidator(new LocalNameCollisionValidator()) // Order: 58 (locals colliding after mangling — SPY0522)
            .AddValidator(new DecoratorValidator())         // Order: 60 (validates decorator usage)
            .AddValidator(new BodylessSyntaxValidator())    // Order: 62 (deprecation warnings for body-less methods)
            .AddValidator(new SourceGeneratorValidator())   // Order: 65 (validates @[Generator] usage and signatures)
            .AddValidator(new StructRulesValidator())       // Order: 145 (struct-specific rules)
            .AddValidator(new AbstractMemberValidator())    // Order: 146 (abstract member in non-abstract class — SPY0493)
            .AddValidator(new EnumRulesValidator())         // Order: 147 (enum-specific rules)
            .AddValidator(new SignatureValidator())         // Order: 150 (early, validates dunder signatures)
            .AddValidator(new ConversionOperatorValidator()) // Order: 152 (conversion operator rules)
            .AddValidator(new GeneratorValidator())         // Order: 155 (generator guard rails)
            .AddValidator(new EqualityContractValidator())  // Order: 160 (warns on __eq__ without object overload)
            .AddValidator(new ConstantPositionValidator())  // Order: 250
            .AddValidator(new InitializerCycleValidator()) // Order: 251 (a value whose initializer reads it back on every run, or a const cycle — SPY0278, plan-775c50 D8)
            .AddValidator(new ControlFlowValidator())       // Order: 400 (CFG-based, handles unreachable code)
            .AddValidator(new LoopTransferBindingValidator()) // Order: 401 (records the loop each break/continue targets — #1816)
            .AddValidator(new DefiniteAssignmentValidator()) // Order: 402 (bare-declared variable use-before-assign — #1559)
            .AddValidator(new ExhaustivenessValidator())    // Order: 405 (match exhaustiveness)
            .AddValidator(new MatchArmOrderValidator())    // Order: 406 (irrefutable arm not last — #1624)
            .AddValidator(new DunderSignatureValidator())    // Order: 407 (duplicate CLR-mapped dunder signatures — SPY0701)
            .AddValidator(new WalrusPositionValidator())    // Order: 408 (PEP 572 prohibited walrus positions — SPY0704)
            .AddValidator(new ExceptHandlerOrderValidator()) // Order: 409 (except handler an earlier one covers — SPY0488, #2363)
            .AddValidator(new PropertyValidator())           // Order: 410 (property declaration rules)
            .AddValidator(new FinalFieldValidator())        // Order: 411 (@final field assignment restrictions)
            .AddValidator(new EventValidator())             // Order: 412 (event declaration rules)
            .AddValidator(new ModuleMemberStoreValidator()) // Order: 413 (a store to another module's const or let — SPY0225)
            .AddValidator(new FrozenDataclassValidator())   // Order: 414 (frozen dataclass field reassignment — #1902)
            .AddValidator(new VarianceValidator())            // Order: 415 (type parameter variance rules)
            .AddValidator(new UnusedVariableValidator())      // Order: 420 (unused variable warnings)
            .AddValidator(new UnusedImportValidator())       // Order: 430 (unused import warnings)
            .AddValidator(new MustUseValidator())            // Order: 435 (discarded Result/Optional — SPY0480)
            .AddValidator(new AccessValidator())            // Order: 450
            .AddValidator(new DunderInvocationValidator())  // Order: 460 (dunder call rules)
            .AddValidator(new InterfaceImplementationValidator()) // Order: 480 (interface impl checks)
            .AddValidator(new ProtocolValidator())          // Order: 500
            .AddValidator(new OperatorValidator())          // Order: 501
            ;
    }

    /// <summary>
    /// Create a minimal pipeline for testing.
    /// </summary>
    public static ValidationPipeline CreateMinimal(ICompilerLogger? logger = null)
    {
        return new ValidationPipeline(logger);
    }

    /// <summary>
    /// Create pipeline for fast compilation (skip expensive validators).
    /// Useful for IDE/LSP scenarios where speed matters more than completeness.
    /// </summary>
    public static ValidationPipeline CreateFast(ICompilerLogger? logger = null)
    {
        return new ValidationPipeline(logger)
            .AddValidator(new ControlFlowValidator());  // CFG-based for quick checks
        // Skip signature validators, protocol validators, etc.
    }
}
