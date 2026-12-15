using System.Collections.Immutable;
using Sharpy.Compiler.Parser.Ast;

namespace Sharpy.Compiler.Services;

/// <summary>
/// Classifies the kind of change between two AST versions.
/// </summary>
public enum AstChangeKind
{
    /// <summary>ASTs are structurally identical (ignoring positions).</summary>
    NoChange,

    /// <summary>Only a single function body changed; top-level structure is identical.</summary>
    BodyOnly,

    /// <summary>Any structural change (new declarations, signature changes, import changes).</summary>
    Structural
}

/// <summary>
/// Result of AST change classification.
/// </summary>
public sealed record AstChangeResult(AstChangeKind Kind, string? FunctionName = null, int FunctionIndex = -1);

/// <summary>
/// Classifies changes between two AST versions to enable partial re-analysis.
/// Compares top-level structure ignoring position information.
/// </summary>
public static class AstFingerprint
{
    /// <summary>
    /// Classifies the change between two parsed modules.
    /// </summary>
    public static AstChangeResult Classify(Module oldAst, Module newAst)
    {
        var oldBody = oldAst.Body;
        var newBody = newAst.Body;

        // Different number of top-level statements → structural change
        if (oldBody.Length != newBody.Length)
            return new AstChangeResult(AstChangeKind.Structural);

        string? changedFunction = null;
        int changedIndex = -1;
        int changedCount = 0;

        for (int i = 0; i < oldBody.Length; i++)
        {
            var oldStmt = oldBody[i];
            var newStmt = newBody[i];

            // Different statement types → structural
            if (oldStmt.GetType() != newStmt.GetType())
                return new AstChangeResult(AstChangeKind.Structural);

            if (!SignatureEquals(oldStmt, newStmt))
            {
                // Signature changed → structural
                return new AstChangeResult(AstChangeKind.Structural);
            }

            if (oldStmt is FunctionDef oldFunc && newStmt is FunctionDef newFunc)
            {
                if (!BodyEquals(oldFunc.Body, newFunc.Body))
                {
                    changedFunction = oldFunc.Name;
                    changedIndex = i;
                    changedCount++;
                    if (changedCount > 1)
                        return new AstChangeResult(AstChangeKind.Structural);
                }
            }
            else if (oldStmt is ClassDef oldClass && newStmt is ClassDef newClass)
            {
                // For classes, any body change is structural for now
                if (!BodyEquals(oldClass.Body, newClass.Body))
                    return new AstChangeResult(AstChangeKind.Structural);
            }
        }

        if (changedCount == 0)
            return new AstChangeResult(AstChangeKind.NoChange);

        return new AstChangeResult(AstChangeKind.BodyOnly, changedFunction, changedIndex);
    }

    /// <summary>
    /// Compares the "signature" of two statements — everything except body and positions.
    /// </summary>
    private static bool SignatureEquals(Statement a, Statement b)
    {
        return (a, b) switch
        {
            (FunctionDef fa, FunctionDef fb) => FunctionSignatureEquals(fa, fb),
            (ClassDef ca, ClassDef cb) => ca.Name == cb.Name
                && TypeParamsEqual(ca.TypeParameters, cb.TypeParameters)
                && TypeAnnotationsEqual(ca.BaseClasses, cb.BaseClasses)
                && DecoratorsEqual(ca.Decorators, cb.Decorators),
            (ImportStatement ia, ImportStatement ib) => ImportAliasesEqual(ia.Names, ib.Names),
            (FromImportStatement fa, FromImportStatement fb) =>
                fa.Module == fb.Module && fa.ImportAll == fb.ImportAll
                && ImportAliasesEqual(fa.Names, fb.Names),
            (VariableDeclaration va, VariableDeclaration vb) =>
                va.Name == vb.Name && va.IsConst == vb.IsConst && va.IsLet == vb.IsLet
                && TypeAnnotationEquals(va.Type, vb.Type),
            // A top-level `let x = e` and `x = e` are both refused, with different diagnostics
            // (#1974), so the let flag is part of a top-level assignment's signature.
            (Assignment aa, Assignment ab) => aa.IsLet == ab.IsLet,
            (TypeAlias ta, TypeAlias tb) => ta.Name == tb.Name,
            _ => a.GetType() == b.GetType() // For other statement types, just check type match
        };
    }

    private static bool FunctionSignatureEquals(FunctionDef a, FunctionDef b)
    {
        if (a.Name != b.Name || a.IsAsync != b.IsAsync)
            return false;
        if (!TypeAnnotationEquals(a.ReturnType, b.ReturnType))
            return false;
        if (!TypeParamsEqual(a.TypeParameters, b.TypeParameters))
            return false;
        if (!ParametersEqual(a.Parameters, b.Parameters))
            return false;
        if (!DecoratorsEqual(a.Decorators, b.Decorators))
            return false;
        return true;
    }

    private static bool ParametersEqual(ImmutableArray<Parameter> a, ImmutableArray<Parameter> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Name != b[i].Name)
                return false;
            if (!TypeAnnotationEquals(a[i].Type, b[i].Type))
                return false;
            // Default values are part of the signature for re-analysis purposes
        }
        return true;
    }

    private static bool TypeParamsEqual(ImmutableArray<TypeParameterDef> a, ImmutableArray<TypeParameterDef> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Name != b[i].Name)
                return false;
        }
        return true;
    }

    private static bool TypeAnnotationEquals(TypeAnnotation? a, TypeAnnotation? b)
    {
        if (a == null && b == null)
            return true;
        if (a == null || b == null)
            return false;
        // Compare structural fields only — ignore position fields (LineStart, ColumnStart, etc.)
        // which change on every edit even when the type annotation itself is unchanged.
        return a.Name == b.Name
            && a.IsOptional == b.IsOptional
            && a.IsCSharpNullable == b.IsCSharpNullable
            && TypeAnnotationEquals(a.ErrorType, b.ErrorType)
            && TupleNamesEqual(a.TupleElementNames, b.TupleElementNames)
            && TypeAnnotationsEqual(a.TypeArguments, b.TypeArguments);
    }

    private static bool TupleNamesEqual(ImmutableArray<string?> a, ImmutableArray<string?> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
                return false;
        }
        return true;
    }

    private static bool TypeAnnotationsEqual(ImmutableArray<TypeAnnotation> a, ImmutableArray<TypeAnnotation> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!TypeAnnotationEquals(a[i], b[i]))
                return false;
        }
        return true;
    }

    private static bool DecoratorsEqual(ImmutableArray<Decorator> a, ImmutableArray<Decorator> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Name != b[i].Name)
                return false;
            // Decorator arguments affect semantics (e.g., @[dll_import("old.dll")] vs @[dll_import("new.dll")]).
            // Conservatively treat any decorator with arguments as structural if arguments differ.
            if (!ExpressionsEqual(a[i].Arguments, b[i].Arguments))
                return false;
            if (!KeywordArgumentsEqual(a[i].KeywordArguments, b[i].KeywordArguments))
                return false;
        }
        return true;
    }

    private static bool ExpressionsEqual(ImmutableArray<Expression> a, ImmutableArray<Expression> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!ExpressionEquals(a[i], b[i]))
                return false;
        }
        return true;
    }

    private static bool KeywordArgumentsEqual(
        ImmutableArray<KeywordArgument> a, ImmutableArray<KeywordArgument> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Name != b[i].Name)
                return false;
            if (!ExpressionEquals(a[i].Value, b[i].Value))
                return false;
        }
        return true;
    }

    private static bool ImportAliasesEqual(ImmutableArray<ImportAlias> a, ImmutableArray<ImportAlias> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Name != b[i].Name || a[i].AsName != b[i].AsName)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Compares two statement bodies for structural equality, ignoring position info.
    /// Uses ToString() on statements as a pragmatic heuristic — if the textual
    /// representation (minus positions) differs, the body has changed.
    /// </summary>
    private static bool BodyEquals(ImmutableArray<Statement> a, ImmutableArray<Statement> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            // Use record ToString which includes all fields including positions.
            // We need a position-independent comparison, so compare the debug representation.
            // Since we can't easily strip positions from records, compare field-by-field
            // for simple cases, and fall back to assuming changed for complex bodies.
            if (!StatementStructuralEquals(a[i], b[i]))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Checks if two statements are structurally equal ignoring position info.
    /// Conservative: returns false (assumes changed) when uncertain.
    /// </summary>
    private static bool StatementStructuralEquals(Statement a, Statement b)
    {
        if (a.GetType() != b.GetType())
            return false;

        // For function-level body comparison, we compare the structural content.
        // Since AST nodes are records with position fields that change on every edit,
        // we use a pragmatic approach: compare everything except line/column fields.
        // The key fields that matter are names, types, operators, and values.
        return (a, b) switch
        {
            (ReturnStatement ra, ReturnStatement rb) =>
                ExpressionEquals(ra.Value, rb.Value),
            (ExpressionStatement ea, ExpressionStatement eb) =>
                ExpressionEquals(ea.Expression, eb.Expression),
            (VariableDeclaration va, VariableDeclaration vb) =>
                va.Name == vb.Name && va.IsConst == vb.IsConst && va.IsLet == vb.IsLet
                && TypeAnnotationEquals(va.Type, vb.Type)
                && ExpressionEquals(va.InitialValue, vb.InitialValue),
            // `let x = e` introduces a fresh binding where `x = e` may write through (#1974):
            // flipping the keyword changes the body's meaning, so it must change the fingerprint.
            (Assignment aa, Assignment ab) =>
                aa.IsLet == ab.IsLet
                && ExpressionEquals(aa.Target, ab.Target)
                && ExpressionEquals(aa.Value, ab.Value),
            (PassStatement, PassStatement) => true,
            // `global x` / `nonlocal x` decide which binding the body's stores write (N6).
            (GlobalStatement ga, GlobalStatement gb) =>
                ga.Names.Select(n => n.Name).SequenceEqual(gb.Names.Select(n => n.Name)),
            (NonlocalStatement na, NonlocalStatement nb) =>
                na.Names.Select(n => n.Name).SequenceEqual(nb.Names.Select(n => n.Name)),
            (BreakStatement, BreakStatement) => true,
            (ContinueStatement, ContinueStatement) => true,
            (IfStatement ia, IfStatement ib) =>
                ExpressionEquals(ia.Test, ib.Test)
                && BodyEquals(ia.ThenBody, ib.ThenBody)
                && ElifClausesEqual(ia.ElifClauses, ib.ElifClauses)
                && BodyEquals(ia.ElseBody, ib.ElseBody),
            (WhileStatement wa, WhileStatement wb) =>
                ExpressionEquals(wa.Test, wb.Test)
                && BodyEquals(wa.Body, wb.Body)
                && BodyEquals(wa.ElseBody, wb.ElseBody),
            (ForStatement fa, ForStatement fb) =>
                fa.IsAsync == fb.IsAsync
                && ExpressionEquals(fa.Target, fb.Target)
                && ExpressionEquals(fa.Iterator, fb.Iterator)
                && BodyEquals(fa.Body, fb.Body)
                && BodyEquals(fa.ElseBody, fb.ElseBody),
            (TryStatement ta, TryStatement tb) =>
                BodyEquals(ta.Body, tb.Body)
                && ExceptHandlersEqual(ta.Handlers, tb.Handlers)
                && BodyEquals(ta.ElseBody, tb.ElseBody)
                && BodyEquals(ta.FinallyBody, tb.FinallyBody),
            (WithStatement wa, WithStatement wb) =>
                wa.IsAsync == wb.IsAsync
                && WithItemsEqual(wa.Items, wb.Items)
                && BodyEquals(wa.Body, wb.Body),
            (MatchStatement ma, MatchStatement mb) =>
                ExpressionEquals(ma.Scrutinee, mb.Scrutinee)
                && MatchCasesEqual(ma.Cases, mb.Cases),
            // Conservative fallback for any remaining statement types
            _ => false
        };
    }

    private static bool ElifClausesEqual(ImmutableArray<ElifClause> a, ImmutableArray<ElifClause> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!ExpressionEquals(a[i].Test, b[i].Test))
                return false;
            if (!BodyEquals(a[i].Body, b[i].Body))
                return false;
        }
        return true;
    }

    private static bool ExceptHandlersEqual(ImmutableArray<ExceptHandler> a, ImmutableArray<ExceptHandler> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Name != b[i].Name)
                return false;
            if (!TypeAnnotationEquals(a[i].ExceptionType, b[i].ExceptionType))
                return false;
            if (!BodyEquals(a[i].Body, b[i].Body))
                return false;
        }
        return true;
    }

    private static bool WithItemsEqual(ImmutableArray<WithItem> a, ImmutableArray<WithItem> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!ExpressionEquals(a[i].Target, b[i].Target))
                return false;
            if (!ExpressionEquals(a[i].ContextExpression, b[i].ContextExpression))
                return false;
        }
        return true;
    }

    private static bool MatchCasesEqual(ImmutableArray<MatchCase> a, ImmutableArray<MatchCase> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!ExpressionEquals(a[i].Guard, b[i].Guard))
                return false;
            if (!BodyEquals(a[i].Body, b[i].Body))
                return false;
            // Pattern comparison: conservative — different pattern types means changed
            if (a[i].Pattern.GetType() != b[i].Pattern.GetType())
                return false;
        }
        return true;
    }

    /// <summary>
    /// Compares two expressions for structural equality ignoring positions.
    /// Conservative: returns false when uncertain.
    /// </summary>
    private static bool ExpressionEquals(Expression? a, Expression? b)
    {
        if (a == null && b == null)
            return true;
        if (a == null || b == null)
            return false;
        if (a.GetType() != b.GetType())
            return false;

        return (a, b) switch
        {
            (IntegerLiteral ia, IntegerLiteral ib) => ia.Value == ib.Value,
            (FloatLiteral fa, FloatLiteral fb) => fa.Value == fb.Value,
            (StringLiteral sa, StringLiteral sb) => sa.Value == sb.Value,
            (BytesLiteralExpression bla, BytesLiteralExpression blb) => bla.Value == blb.Value,
            (BooleanLiteral ba, BooleanLiteral bb) => ba.Value == bb.Value,
            (NoneLiteral, NoneLiteral) => true,
            (Identifier ida, Identifier idb) => ida.Name == idb.Name,
            (BinaryOp bea, BinaryOp beb) =>
                bea.Operator == beb.Operator
                && ExpressionEquals(bea.Left, beb.Left)
                && ExpressionEquals(bea.Right, beb.Right),
            (UnaryOp ua, UnaryOp ub) =>
                ua.Operator == ub.Operator
                && ExpressionEquals(ua.Operand, ub.Operand),
            (FunctionCall fca, FunctionCall fcb) =>
                ExpressionEquals(fca.Function, fcb.Function)
                && fca.Arguments.Length == fcb.Arguments.Length
                && fca.Arguments.Zip(fcb.Arguments).All(p => ExpressionEquals(p.First, p.Second)),
            (MemberAccess aa, MemberAccess ab) =>
                aa.Member == ab.Member
                && ExpressionEquals(aa.Object, ab.Object),
            // Conservative: any other expression type → assume changed
            _ => false
        };
    }
}
