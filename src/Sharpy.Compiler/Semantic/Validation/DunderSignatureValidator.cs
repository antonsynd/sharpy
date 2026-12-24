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
        using var orderProbe22 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:23");
        orderProbe22.At(24);
        var visitor = new ClassCollector();
        orderProbe22.At(25);
        visitor.Visit(module);

        orderProbe22.At(27);
        foreach (var classDef in visitor.Classes)
        {
            using var orderProbe27 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:28");
            orderProbe27.At(29);
            var typeSymbol = context.LookupDeclaredType(classDef, classDef.Name);
            orderProbe27.At(30);
            if (typeSymbol == null)
                continue;
            orderProbe27.At(32);
            CheckAllOverloadGroups(context, typeSymbol);
        }

        orderProbe22.At(35);
        foreach (var structDef in visitor.Structs)
        {
            using var orderProbe35 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:36");
            orderProbe35.At(37);
            var typeSymbol = context.LookupDeclaredType(structDef, structDef.Name);
            orderProbe35.At(38);
            if (typeSymbol == null)
                continue;
            orderProbe35.At(40);
            CheckAllOverloadGroups(context, typeSymbol);
        }

        orderProbe22.At(43);
        CheckModuleFunctions(context, module);
    }

    private void CheckAllOverloadGroups(SemanticContext context, TypeSymbol typeSymbol)
    {
        using var orderProbe46 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:47");
        orderProbe46.At(48);
        var groups = new Dictionary<string, List<FunctionSymbol>>();
        orderProbe46.At(49);
        foreach (var method in typeSymbol.Methods)
        {
            using var orderProbe49 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:50");
            orderProbe49.At(51);
            if (method.Name == DunderNames.Init)
                continue;
            orderProbe49.At(53);
            if (!groups.TryGetValue(method.Name, out var list))
            {
                using var orderProbe53 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:54");
                orderProbe53.At(55);
                list = new List<FunctionSymbol>();
                orderProbe53.At(56);
                groups[method.Name] = list;
            }
            orderProbe49.At(58);
            list.Add(method);
        }

        orderProbe46.At(61);
        foreach (var ctor in typeSymbol.Constructors)
        {
            using var orderProbe61 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:62");
            orderProbe61.At(63);
            if (!groups.TryGetValue(DunderNames.Init, out var list))
            {
                using var orderProbe63 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:64");
                orderProbe63.At(65);
                list = new List<FunctionSymbol>();
                orderProbe63.At(66);
                groups[DunderNames.Init] = list;
            }
            orderProbe61.At(68);
            list.Add(ctor);
        }

        orderProbe46.At(71);
        foreach (var (name, overloads) in groups)
        {
            using var orderProbe71 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:72");
            // A regular method's group is the overload set NameResolver ACCEPTED: a twin with the
            // same source signature was already refused there (SPY0355, the overload table's rule)
            // and is not an overload, so it is not a CLR collision either — one mistake, one
            // diagnostic (P21g, #2360: the same-signature twin drew SPY0355 and SPY0701). Dunders keep
            // the raw list: NameResolver's signature check skips them, so this is their one owner.
            orderProbe71.At(78);
            var group = !DunderDetector.IsDunderMethod(name)
                && typeSymbol.MethodOverloads.TryGetValue(name, out var accepted)
                    ? accepted.ToList()
                    : overloads;
            orderProbe71.At(82);
            if (group.Count < 2)
                continue;
            orderProbe71.At(84);
            CheckGroupForClrCollisions(context, typeSymbol.Name, name, group);
        }
    }

    private void CheckModuleFunctions(SemanticContext context, Module module)
    {
        using var orderProbe88 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:89");
        orderProbe88.At(90);
        var seen = new HashSet<string>();
        orderProbe88.At(91);
        foreach (var stmt in module.Body)
        {
            if (stmt is FunctionDef funcDef && seen.Add(funcDef.Name))
            {
                using var orderProbe93 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:94");
                orderProbe93.At(95);
                var overloads = context.SymbolTable.LookupFunctionOverloads(funcDef.Name);
                orderProbe93.At(96);
                if (overloads == null || overloads.Count < 2)
                    continue;
                orderProbe93.At(98);
                CheckGroupForClrCollisions(context, "<module>", funcDef.Name, overloads);
            }
        }
    }

    private void CheckGroupForClrCollisions(
        SemanticContext context, string hostName, string groupName,
        List<FunctionSymbol> overloads)
    {
        using var orderProbe105 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:106");
        orderProbe105.At(107);
        var seen = new Dictionary<string, FunctionSymbol>();
        orderProbe105.At(108);
        foreach (var func in overloads)
        {
            using var orderProbe108 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:109");
            orderProbe108.At(110);
            var clrKey = Semantic.ClrSignatureKey.Of(func);
            orderProbe108.At(111);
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
            using var orderProbe134 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:135");
            orderProbe134.At(136);
            Classes.Add(node);
            orderProbe134.At(137);
            base.VisitClassDef(node);
        }

        public override void VisitStructDef(StructDef node)
        {
            using var orderProbe140 = Sharpy.Compiler.Diagnostics.OrderProbe.Start("DunderSignatureValidator.cs:141");
            orderProbe140.At(142);
            Structs.Add(node);
            orderProbe140.At(143);
            base.VisitStructDef(node);
        }
    }
}
