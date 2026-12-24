using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Warns about local variables that are assigned but never read.
/// Skips parameters, underscore-prefixed variables, and loop variables.
/// </summary>
internal class UnusedVariableValidator : ValidatingAstWalker
{
    public override string Name => "UnusedVariableValidator";
    public override int Order => 420;

    // Per-function state for tracking definitions from within expressions (walrus operator)
    private Dictionary<string, VariableInfo> _currentDefined = null!;
    private HashSet<string> _currentParameters = null!;

    // Override Visit methods to dispatch to per-function validation.
    // We don't call base for these because ValidateFunction handles its own traversal.

    public override void VisitFunctionDef(FunctionDef node)
    {
        ValidateFunction(node);
        // Don't call base — ValidateFunction handles its own traversal
    }

    public override void VisitClassDef(ClassDef node)
    {
        foreach (var member in node.Body)
        {
            if (member is FunctionDef method)
                ValidateFunction(method);
        }
        // Don't call base — we've handled method traversal
    }

    public override void VisitStructDef(StructDef node)
    {
        foreach (var member in node.Body)
        {
            if (member is FunctionDef method)
                ValidateFunction(method);
        }
        // Don't call base — we've handled method traversal
    }

    private void ValidateFunction(FunctionDef func)
    {
        using var orderProbe49 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:50");
        // Skip abstract methods and stub bodies
        orderProbe49.At(52);
        if (Shared.MemberClassification.HasAbstractDecorator(func.Decorators))
            return;
        orderProbe49.At(54);
        if (AstHelper.IsEllipsisStubBody(func.Body))
            return;

        orderProbe49.At(57);
        var defined = new Dictionary<string, VariableInfo>();
        orderProbe49.At(58);
        var read = new HashSet<string>();

        // Parameters are defined but should not be warned about
        orderProbe49.At(61);
        var parameters = new HashSet<string>();
        orderProbe49.At(62);
        foreach (var param in func.Parameters)
        {
            parameters.Add(param.Name);
        }

        // Save and restore per-function instance state for walrus operator tracking.
        // This is necessary because ValidateFunction is called recursively for nested
        // functions, and without save/restore the instance fields would point to the
        // nested function's data after the recursive call returns.
        orderProbe49.At(71);
        var savedDefined = _currentDefined;
        orderProbe49.At(72);
        var savedParameters = _currentParameters;
        orderProbe49.At(73);
        _currentDefined = defined;
        orderProbe49.At(74);
        _currentParameters = parameters;

        orderProbe49.At(76);
        var readCollector = new ReadCollector(read, this);

        // Collect definitions and reads from the function body
        orderProbe49.At(79);
        foreach (var stmt in func.Body)
        {
            CollectFromStatement(stmt, defined, read, parameters, readCollector);
        }

        // Restore outer scope state
        orderProbe49.At(85);
        _currentDefined = savedDefined;
        orderProbe49.At(86);
        _currentParameters = savedParameters;

        // Emit warnings for unused variables
        orderProbe49.At(89);
        foreach (var (name, info) in defined)
        {
            using var orderProbe89 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:90");
            orderProbe89.At(91);
            if (read.Contains(name))
                continue;

            // Skip underscore-prefixed (intentionally unused convention)
            orderProbe89.At(95);
            if (name.StartsWith('_'))
                continue;

            // Skip parameters
            orderProbe89.At(99);
            if (parameters.Contains(name))
                continue;

            // Skip loop variables
            orderProbe89.At(103);
            if (info.IsLoopVariable)
                continue;

            orderProbe89.At(106);
            AddWarning(
                $"Local variable '{name}' is assigned but never used",
                info.Line, info.Column,
                code: DiagnosticCodes.Validation.UnusedVariable,
                span: info.Span);
        }
    }

    /// <summary>
    /// True when the type-checker classified <paramref name="node"/> as a rebinding of an
    /// existing variable (<c>TargetBinding.Rebinds</c>). A rebinding store updates a name owned
    /// by an enclosing scope (module variable, enclosing-function variable, or module property);
    /// it is not a local declaration and must never fire SPY0451 (#1787). Returns false when no
    /// <c>TargetBinding</c> was recorded (e.g. the type-checker did not run), which falls back to
    /// the syntactic default of treating the assignment as a definition.
    /// </summary>
    private bool IsRebindingStore(Node node)
        => Context.SemanticInfo?.GetTargetBinding(node)?.Kind == TargetBindingKind.Rebinds;

    private void CollectFromStatement(Statement stmt, Dictionary<string, VariableInfo> defined,
        HashSet<string> read, HashSet<string> parameters, ReadCollector readCollector)
    {
        switch (stmt)
        {
            case VariableDeclaration varDecl:
                if (!parameters.Contains(varDecl.Name))
                {
                    defined[varDecl.Name] = new VariableInfo(
                        varDecl.LineStart, varDecl.ColumnStart, varDecl.Span, false);
                }
                if (varDecl.InitialValue != null)
                    readCollector.Visit(varDecl.InitialValue);
                break;

            case Assignment assign:
                // Collect reads from the value side first
                readCollector.Visit(assign.Value);

                if (assign.Target is Identifier targetId)
                {
                    if (assign.Operator == AssignmentOperator.Assign)
                    {
                        // Simple assignment defines a variable — UNLESS the type-checker classified
                        // it as a rebinding (TargetBinding.Rebinds), meaning it stores into a name
                        // owned by an enclosing scope (module variable, enclosing-function variable,
                        // or module property). The store runs — the program observes its effect — so
                        // the assignment is not "unused" (#1787). This subsumes the earlier
                        // IsModulePropertyStore check (#1459): a property store IS a rebinding.
                        if (!parameters.Contains(targetId.Name) && !IsRebindingStore(targetId))
                        {
                            defined[targetId.Name] = new VariableInfo(
                                assign.LineStart, assign.ColumnStart, assign.Span, false);
                        }
                    }
                    else
                    {
                        // Augmented assignment (+=, -=, etc.) reads the variable too
                        read.Add(targetId.Name);
                    }
                }
                else if (assign.Target is TupleLiteral tuple)
                {
                    // Tuple unpacking — each element is a definition, unless it rebinds an
                    // enclosing scope's name (TargetBinding.Rebinds, #1787).
                    foreach (var elem in tuple.Elements)
                    {
                        if (elem is Identifier tupleId
                            && !parameters.Contains(tupleId.Name)
                            && !IsRebindingStore(tupleId))
                        {
                            defined[tupleId.Name] = new VariableInfo(
                                assign.LineStart, assign.ColumnStart, elem.Span, false);
                        }
                    }
                }
                else
                {
                    // Member access, index, etc. - reads the target
                    readCollector.Visit(assign.Target);
                }
                break;

            case ReturnStatement ret:
                if (ret.Value != null)
                    readCollector.Visit(ret.Value);
                break;

            case ExpressionStatement exprStmt:
                readCollector.Visit(exprStmt.Expression);
                break;

            case IfStatement ifStmt:
                readCollector.Visit(ifStmt.Test);
                foreach (var s in ifStmt.ThenBody)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                foreach (var elif in ifStmt.ElifClauses)
                {
                    using var orderProbe201 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:202");
                    orderProbe201.At(203);
                    readCollector.Visit(elif.Test);
                    orderProbe201.At(204);
                    foreach (var s in elif.Body)
                        CollectFromStatement(s, defined, read, parameters, readCollector);
                }
                foreach (var s in ifStmt.ElseBody)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                break;

            case WhileStatement whileStmt:
                readCollector.Visit(whileStmt.Test);
                foreach (var s in whileStmt.Body)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                foreach (var s in whileStmt.ElseBody)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                break;

            case ForStatement forStmt:
                readCollector.Visit(forStmt.Iterator);
                // Loop variable is defined but marked as loop variable (skip warning)
                CollectForTarget(forStmt.Target, defined, parameters, isLoopVariable: true);
                foreach (var s in forStmt.Body)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                foreach (var s in forStmt.ElseBody)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                break;

            case TryStatement tryStmt:
                foreach (var s in tryStmt.Body)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                foreach (var handler in tryStmt.Handlers)
                {
                    using var orderProbe232 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:233");
                    orderProbe232.At(234);
                    if (handler.Name != null)
                    {
                        // except Exception as e: defines variable 'e'
                        defined[handler.Name] = new VariableInfo(
                            handler.LineStart, handler.ColumnStart, handler.Span, false);
                    }
                    orderProbe232.At(240);
                    foreach (var s in handler.Body)
                        CollectFromStatement(s, defined, read, parameters, readCollector);
                }
                foreach (var s in tryStmt.ElseBody)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                foreach (var s in tryStmt.FinallyBody)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                break;

            case WithStatement withStmt:
                foreach (var item in withStmt.Items)
                {
                    using var orderProbe250 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:251");
                    orderProbe250.At(252);
                    readCollector.Visit(item.ContextExpression);
                    orderProbe250.At(253);
                    if (item.Target is Identifier id)
                    {
                        defined[id.Name] = new VariableInfo(
                            item.LineStart, item.ColumnStart, item.Span, false);
                    }
                    else if (item.Target != null)
                    {
                        readCollector.Visit(item.Target);
                    }
                }
                foreach (var s in withStmt.Body)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                break;

            case RaiseStatement raiseStmt:
                if (raiseStmt.Exception != null)
                    readCollector.Visit(raiseStmt.Exception);
                break;

            case AssertStatement assertStmt:
                readCollector.Visit(assertStmt.Test);
                if (assertStmt.Message != null)
                    readCollector.Visit(assertStmt.Message);
                break;

            case FunctionDef nestedFunc:
                // Validate the nested function independently for its own unused variables
                ValidateFunction(nestedFunc);
                // Scan the nested function's body for reads of enclosing scope variables (closures)
                CollectReadsFromNestedFunction(nestedFunc, read);
                break;

            case MatchStatement matchStmt:
                readCollector.Visit(matchStmt.Scrutinee);
                foreach (var matchCase in matchStmt.Cases)
                {
                    using var orderProbe287 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:288");
                    orderProbe287.At(289);
                    CollectDefinitionsFromPattern(matchCase.Pattern, defined, parameters, read);
                    orderProbe287.At(290);
                    if (matchCase.Guard != null)
                        readCollector.Visit(matchCase.Guard);
                    orderProbe287.At(292);
                    foreach (var s in matchCase.Body)
                        CollectFromStatement(s, defined, read, parameters, readCollector);
                }
                break;

            case ClassDef:
            case StructDef:
            case InterfaceDef:
            case EnumDef:
            case PropertyDef:
            case EventDef:
                // These define their own scope and are validated at the top level
                break;

            case DeferStatement deferStmt:
                foreach (var s in deferStmt.Body)
                    CollectFromStatement(s, defined, read, parameters, readCollector);
                break;

            case YieldStatement yieldStmt:
                if (yieldStmt.Value != null)
                    readCollector.Visit(yieldStmt.Value);
                break;

            case DecoratedStatement decorated:
                // @suppress wrapper (#1024): decorators are compile-time-only; the inner
                // statement's definitions and reads must still be tracked.
                CollectFromStatement(decorated.Statement, defined, read, parameters, readCollector);
                break;

            case PassStatement:
            case GlobalStatement:
            case NonlocalStatement:
            case BreakStatement:
            case ContinueStatement:
            case ImportStatement:
            case FromImportStatement:
            case TypeAlias:
            case UnionDef:
            case DelegateDef:
                break;
            default:
                // walker-default-contract: any kind not listed above is deliberately ignored by
                // this walker (rostered in DispatchSiteInventoryTests).
                break;
        }
    }

    private void CollectDefinitionsFromPattern(Pattern pattern,
        Dictionary<string, VariableInfo> defined, HashSet<string> parameters,
        HashSet<string> read)
    {
        switch (pattern)
        {
            case BindingPattern binding:
                // Constant patterns (RFC 3535) and union-resolved patterns (#1562) are READS
                // of the referenced constant/case, not captures — add the name to `read` so
                // the enclosing declaration is not warned as unused (#1787 sibling).
                if (Context.SemanticInfo?.GetPatternConstantSymbol(binding) != null)
                {
                    using var orderProbe350 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:351");
                    orderProbe350.At(352);
                    read.Add(binding.Name.Name);
                    orderProbe350.At(353);
                    break;
                }
                if (Context.SemanticInfo?.GetPatternUnionCase(binding) != null)
                    break;
                if (!parameters.Contains(binding.Name.Name))
                {
                    defined[binding.Name.Name] = new VariableInfo(
                        binding.LineStart, binding.ColumnStart, binding.Span, false);
                }
                break;

            case OrPattern orPattern:
                foreach (var alt in orPattern.Alternatives)
                    CollectDefinitionsFromPattern(alt, defined, parameters, read);
                break;

            case TuplePattern tuplePattern:
                foreach (var elem in tuplePattern.Elements)
                    CollectDefinitionsFromPattern(elem, defined, parameters, read);
                break;

            case PropertyPattern propertyPattern:
                foreach (var field in propertyPattern.Fields)
                    CollectDefinitionsFromPattern(field.Pattern, defined, parameters, read);
                break;

            case PositionalPattern positionalPattern:
                foreach (var elem in positionalPattern.Elements)
                    CollectDefinitionsFromPattern(elem, defined, parameters, read);
                break;

            case ListPattern listPattern:
                foreach (var elem in listPattern.Elements)
                    CollectDefinitionsFromPattern(elem, defined, parameters, read);
                break;

            case StarPattern starPattern:
                if (starPattern.Capture != null)
                    CollectDefinitionsFromPattern(starPattern.Capture, defined, parameters, read);
                break;

            case AndPattern andPattern:
                CollectDefinitionsFromPattern(andPattern.Left, defined, parameters, read);
                CollectDefinitionsFromPattern(andPattern.Right, defined, parameters, read);
                break;

            case AsPattern asPattern:
                if (!parameters.Contains(asPattern.Name.Name))
                {
                    defined[asPattern.Name.Name] = new VariableInfo(
                        asPattern.Name.LineStart, asPattern.Name.ColumnStart, asPattern.Name.Span, false);
                }
                CollectDefinitionsFromPattern(asPattern.Inner, defined, parameters, read);
                break;

            case GuardPattern guardPattern:
                CollectDefinitionsFromPattern(guardPattern.Inner, defined, parameters, read);
                break;
            default:
                // walker-default-contract: any kind not listed above is deliberately ignored by
                // this walker (rostered in DispatchSiteInventoryTests).
                break;
        }
    }

    private static void CollectForTarget(Expression target, Dictionary<string, VariableInfo> defined,
        HashSet<string> parameters, bool isLoopVariable)
    {
        if (target is Identifier id && !parameters.Contains(id.Name))
        {
            defined[id.Name] = new VariableInfo(
                id.LineStart, id.ColumnStart, id.Span, isLoopVariable);
        }
        else if (target is TupleLiteral tuple)
        {
            foreach (var elem in tuple.Elements)
                CollectForTarget(elem, defined, parameters, isLoopVariable);
        }
    }

    /// <summary>
    /// Scan a nested function for identifier reads that may reference
    /// variables from an enclosing scope (closure captures).
    /// Includes parameter default values and decorator names, which are
    /// evaluated in the enclosing scope, not the nested function's scope.
    /// </summary>
    private static void CollectReadsFromNestedFunction(FunctionDef func, HashSet<string> outerRead)
    {
        using var orderProbe439 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:440");
        orderProbe439.At(441);
        var collector = new ReadCollector(outerRead);

        // Parameter default values are evaluated in the enclosing scope
        orderProbe439.At(444);
        foreach (var param in func.Parameters)
        {
            if (param.DefaultValue != null)
                collector.Visit(param.DefaultValue);
        }

        // Decorator names and arguments may reference enclosing scope variables (#1787).
        // The name itself (e.g. `@my_decorator`) is a read of that name; the arguments
        // (e.g. `@lru_cache(maxsize=cache_size)`) are expressions evaluated in the
        // enclosing scope and must be visited for reads.
        orderProbe439.At(454);
        foreach (var decorator in func.Decorators)
        {
            using var orderProbe454 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:455");
            orderProbe454.At(456);
            outerRead.Add(decorator.Name);
            orderProbe454.At(457);
            foreach (var arg in decorator.Arguments)
                collector.Visit(arg);
            orderProbe454.At(459);
            foreach (var kwarg in decorator.KeywordArguments)
                collector.Visit(kwarg.Value);
        }

        // Walk the entire nested function body for identifier reads
        orderProbe439.At(464);
        foreach (var stmt in func.Body)
        {
            collector.Visit(stmt);
        }
    }

    /// <summary>
    /// AstVisitor that collects all identifier reads from AST nodes.
    /// DefaultVisit handles recursive traversal into child nodes automatically.
    /// Special handling for WalrusExpression to track definitions.
    /// </summary>
    private sealed class ReadCollector : AstVisitor
    {
        private readonly HashSet<string> _read;
        private readonly UnusedVariableValidator? _validator;

        public ReadCollector(HashSet<string> read, UnusedVariableValidator validator)
        {
            using var orderProbe480 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:481");
            orderProbe480.At(482);
            _read = read;
            orderProbe480.At(483);
            _validator = validator;
        }

        public ReadCollector(HashSet<string> read)
        {
            using var orderProbe486 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:487");
            orderProbe486.At(488);
            _read = read;
            orderProbe486.At(489);
            _validator = null;
        }

        public override void VisitIdentifier(Identifier node) => _read.Add(node.Name);

        public override void VisitWalrusExpression(WalrusExpression node)
        {
            using var orderProbe494 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("UnusedVariableValidator.cs:495");
            // Walrus (name := value) defines the target variable — unless the type-checker
            // classified it as a rebinding (TargetBinding.Rebinds), meaning the walrus
            // stores into a name owned by an enclosing scope (#1787).
            orderProbe494.At(499);
            if (_validator != null
                && !_validator._currentParameters.Contains(node.Target)
                && !_validator.IsRebindingStore(node))
            {
                _validator._currentDefined[node.Target] = new VariableInfo(
                    node.LineStart, node.ColumnStart, node.Span, false);
            }
            // Visit value for reads but don't visit node as a whole (which would add target as read)
            orderProbe494.At(507);
            Visit(node.Value);
        }
    }

    private record VariableInfo(int? Line, int? Column, Text.TextSpan? Span, bool IsLoopVariable);
}
