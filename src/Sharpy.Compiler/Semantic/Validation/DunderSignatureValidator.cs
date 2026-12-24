using Sharpy.Compiler.Diagnostics;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Shared;

namespace Sharpy.Compiler.Semantic.Validation;

/// <summary>
/// Validates that no two overloads in ANY overload group — module functions, methods, struct
/// methods, <c>__init__</c>, dunders — map to the same C# parameter types (#1721). The key is
/// <see cref="ClrSignatureKey"/>: resolved types' <see cref="SemanticType.CanonicalKey"/> with
/// the distinctions C# erases removed, so <c>float</c>/<c>double</c> (one <c>float64</c>),
/// <c>tuple[a: int]</c>/<c>tuple[int]</c>, <c>str | None</c>/<c>str</c> and
/// <c>LiteralString</c>/<c>str</c> collide, while <c>int</c>/<c>int?</c>, <c>int</c>/<c>int | None</c>
/// and same-named classes from two modules stay distinct.
/// Absorbs the former <c>ConstructorOverloadValidator</c> — <c>__init__</c> is a dunder.
/// </summary>
internal class DunderSignatureValidator : SemanticValidatorBase
{
    public override string Name => "DunderSignatureValidator";
    public override int Order => 407;

    public override void Validate(Module module, SemanticContext context)
    {
        var visitor = new ClassCollector();
        visitor.Visit(module);

        foreach (var classDef in visitor.Classes)
            CheckAllOverloadGroups(context, classDef, classDef.Name);

        foreach (var structDef in visitor.Structs)
            CheckAllOverloadGroups(context, structDef, structDef.Name);

        CheckModuleFunctions(context, module);
    }

    private void CheckAllOverloadGroups(SemanticContext context, Statement declaration, string typeName)
    {
        var typeSymbol = context.LookupDeclaredType(declaration, typeName);
        if (typeSymbol == null)
            return;

        // The constructors are the last group, wherever `__init__` stands among the methods.
        var groups = typeSymbol.Methods.Where(m => m.Name != DunderNames.Init)
            .Concat(typeSymbol.Constructors)
            .GroupBy(m => m.Name);

        foreach (var overloads in groups)
        {
            var name = overloads.Key;

            // A regular method's group is the overload set NameResolver ACCEPTED: a twin with the
            // same source signature was already refused there (SPY0355, the overload table's rule)
            // and is not an overload, so it is not a CLR collision either — one mistake, one
            // diagnostic (P21g, #2360: the same-signature twin drew SPY0355 and SPY0701). Dunders keep
            // the raw list: NameResolver's signature check skips them, so this is their one owner.
            var group = !DunderDetector.IsDunderMethod(name)
                && typeSymbol.MethodOverloads.TryGetValue(name, out var accepted)
                    ? accepted.ToList()
                    : overloads.ToList();
            if (group.Count < 2)
                continue;
            CheckGroupForClrCollisions(context, typeSymbol.Name, name, group);
        }
    }

    private void CheckModuleFunctions(SemanticContext context, Module module)
    {
        var seen = new HashSet<string>();
        foreach (var stmt in module.Body)
        {
            if (stmt is FunctionDef funcDef && seen.Add(funcDef.Name))
            {
                var overloads = context.SymbolTable.LookupFunctionOverloads(funcDef.Name);
                if (overloads == null || overloads.Count < 2)
                    continue;
                CheckGroupForClrCollisions(context, "<module>", funcDef.Name, overloads);
            }
        }
    }

    private void CheckGroupForClrCollisions(
        SemanticContext context, string hostName, string groupName,
        List<FunctionSymbol> overloads)
    {
        var seen = new Dictionary<string, FunctionSymbol>();
        foreach (var func in overloads)
        {
            var clrKey = Semantic.ClrSignatureKey.Of(func);
            if (seen.TryGetValue(clrKey, out var first))
            {
                AddError(
                    context,
                    $"Duplicate CLR-mapped signature for '{groupName}' in '{hostName}' — " +
                    $"both at line {first.DeclarationLine} and line {func.DeclarationLine} " +
                    $"map to the same C# parameter types",
                    func.DeclarationLine, func.DeclarationColumn,
                    code: DiagnosticCodes.ValidationOverflow.DuplicateDunderSignature);
            }
            else
            {
                seen[clrKey] = func;
            }
        }
    }


    private class ClassCollector : AstVisitor
    {
        public List<ClassDef> Classes { get; } = new();
        public List<StructDef> Structs { get; } = new();

        public override void VisitClassDef(ClassDef node)
        {
            Classes.Add(node);
            base.VisitClassDef(node);
        }

        public override void VisitStructDef(StructDef node)
        {
            Structs.Add(node);
            base.VisitStructDef(node);
        }
    }
}
