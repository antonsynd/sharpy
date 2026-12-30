using FluentAssertions;
using Sharpy.Compiler.Parser.Ast;
using Sharpy.Compiler.Semantic;
using Xunit;
using FunctionType = Sharpy.Compiler.Semantic.FunctionType;

namespace Sharpy.Compiler.Tests.Semantic;

/// <summary>
/// <see cref="SemanticInfo.ReferencedClrTypeNames"/> finds a .NET type in every place a type can hold another one. In a
/// program the held type is nearly always the type of some expression too, so a lost arm shows in no program (SPY0615).
/// </summary>
public class ReferencedClrTypeNamesTests
{
    private static readonly SemanticType Held = new UserDefinedType
    {
        Name = "DateTime",
        Symbol = new TypeSymbol { Name = "DateTime", TypeKind = TypeKind.Struct, ClrType = typeof(DateTime) },
    };

    private static readonly Dictionary<string, SemanticType> Holders = new()
    {
        ["type argument"] = new GenericType { Name = "list", TypeArguments = [Held] },
        ["generic definition"] = new GenericType { Name = "DateTime", GenericDefinition = ((UserDefinedType)Held).Symbol },
        ["optional"] = new OptionalType { UnderlyingType = Held },
        ["nullable"] = new NullableType { UnderlyingType = Held },
        ["ok"] = new ResultType { OkType = Held, ErrorType = SemanticType.Str },
        ["error"] = new ResultType { OkType = SemanticType.Str, ErrorType = Held },
        ["parameter"] = new FunctionType { ParameterTypes = [Held], ReturnType = SemanticType.Str },
        ["return"] = new FunctionType { ReturnType = Held },
        ["tuple element"] = new TupleType { ElementTypes = [SemanticType.Str, Held] },
        ["argument of a generic function"] = new GenericFunctionType { FunctionSymbol = new FunctionSymbol { Name = "f" }, TypeArguments = [Held] },
        ["union"] = new UnionType { Name = "U", Symbol = ((UserDefinedType)Held).Symbol },
        ["union case"] = new UnionType { Name = "U", CaseTypes = [Held] },
        ["task result"] = new TaskType { ResultType = Held },
    };

    public static TheoryData<string> Places => new(Holders.Keys);

    [Theory]
    [MemberData(nameof(Places))]
    public void ATypeInsideAnotherType_IsNamed(string place)
    {
        var info = new SemanticInfo();
        info.SetExpressionType(new Identifier { Name = "x" }, Holders[place]);

        info.ReferencedClrTypeNames().Should().Contain("System.DateTime");
    }
}
