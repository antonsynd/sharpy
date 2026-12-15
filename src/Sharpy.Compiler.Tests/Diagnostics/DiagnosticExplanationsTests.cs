using Xunit;
using Sharpy.Compiler.Diagnostics;

namespace Sharpy.Compiler.Tests.Diagnostics;

public class DiagnosticExplanationsTests
{
    [Theory]
    [InlineData("SPY0200")]
    [InlineData("SPY0302")]
    [InlineData("SPY0001")]
    [InlineData("SPY0100")]
    [InlineData("SPY0002")]
    [InlineData("SPY0222")]
    [InlineData("SPY0340")]
    [InlineData("SPY0403")]
    [InlineData("SPY0507")]
    [InlineData("SPY0450")]
    [InlineData("SPY0609")]
    public void Get_KnownCode_ReturnsExplanation(string code)
    {
        var explanation = DiagnosticExplanations.Get(code);

        Assert.NotNull(explanation);
        Assert.Equal(code, explanation!.Code);
    }

    [Fact]
    public void Get_UnknownCode_ReturnsNull()
    {
        var explanation = DiagnosticExplanations.Get("SPY9999");

        Assert.Null(explanation);
    }

    [Theory]
    [InlineData("spy0200")]
    [InlineData("Spy0200")]
    [InlineData("SPY0200")]
    public void Get_CaseInsensitive(string code)
    {
        var explanation = DiagnosticExplanations.Get(code);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0200", explanation!.Code);
    }

    [Fact]
    public void AllExplanations_HaveRequiredFields()
    {
        var all = DiagnosticExplanations.GetAll();

        Assert.NotEmpty(all);

        foreach (var (code, explanation) in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(explanation.Code), $"{code}: Code is empty");
            Assert.False(string.IsNullOrWhiteSpace(explanation.Title), $"{code}: Title is empty");
            Assert.False(string.IsNullOrWhiteSpace(explanation.Description), $"{code}: Description is empty");
            Assert.False(string.IsNullOrWhiteSpace(explanation.Category), $"{code}: Category is empty");
        }
    }

    [Theory]
    [InlineData("SPY0200")]
    [InlineData("SPY0220")]
    [InlineData("SPY0001")]
    [InlineData("SPY0100")]
    [InlineData("SPY0302")]
    [InlineData("SPY0263")]
    [InlineData("SPY0281")]
    [InlineData("SPY0403")]
    [InlineData("SPY0148")]
    [InlineData("SPY0149")]
    [InlineData("SPY0150")]
    public void CommonCodes_HaveExamplesAndFixes(string code)
    {
        var explanation = DiagnosticExplanations.Get(code);

        Assert.NotNull(explanation);
        Assert.False(string.IsNullOrWhiteSpace(explanation!.Example), $"{code}: missing Example");
        Assert.False(string.IsNullOrWhiteSpace(explanation.Fix), $"{code}: missing Fix");
    }

    [Fact]
    public void GetAll_ReturnsMultipleEntries()
    {
        var all = DiagnosticExplanations.GetAll();

        // All diagnostic codes are documented
        Assert.True(all.Count >= 100, $"Expected at least 100 explanations, got {all.Count}");
    }

    [Fact]
    public void GetAll_CoversAllCategories()
    {
        var all = DiagnosticExplanations.GetAll();
        var categories = all.Values.Select(e => e.Category).Distinct().ToList();

        Assert.Contains("Lexer", categories);
        Assert.Contains("Parser", categories);
        Assert.Contains("Semantic", categories);
        Assert.Contains("Validation", categories);
        Assert.Contains("CodeGen", categories);
        Assert.Contains("Infrastructure", categories);
    }

    [Fact]
    public void AllCodes_AreValidFormat()
    {
        var all = DiagnosticExplanations.GetAll();

        foreach (var (code, _) in all)
        {
            Assert.Matches(@"^SPY\d{4}$", code);
        }
    }

    [Fact]
    public void AllDiagnosticCodes_HaveExplanations()
    {
        var all = DiagnosticExplanations.GetAll();

        // Collect all codes from DiagnosticCodes via reflection
        var codeFields = new List<string>();
        foreach (var nestedType in typeof(DiagnosticCodes).GetNestedTypes())
        {
            foreach (var field in nestedType.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (field.IsLiteral && field.FieldType == typeof(string))
                {
                    var code = (string)field.GetRawConstantValue()!;
                    codeFields.Add(code);
                }
            }
        }

        var missing = codeFields.Where(c => !all.ContainsKey(c)).ToList();

        Assert.True(missing.Count == 0,
            $"The following diagnostic codes are missing explanations: {string.Join(", ", missing)}");
    }

    [Fact]
    public void UndefinedVariable_HasComprehensiveExplanation()
    {
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.Semantic.UndefinedVariable);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0200", explanation!.Code);
        Assert.Equal("Undefined variable", explanation.Title);
        Assert.Equal("Semantic", explanation.Category);
        Assert.Contains("not been declared", explanation.Description);
        Assert.NotNull(explanation.Example);
        Assert.NotNull(explanation.Fix);
    }

    [Fact]
    public void OpenGenericTypeTest_ExplainsTheThreeArmsAndClosedSpelling()
    {
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.Semantic.OpenGenericTypeTest);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0345", explanation!.Code);
        // The reification ruling's three arms, keyed to literals so a regression to the erasure
        // wording (or dropping an arm) fails this cell.
        Assert.Contains("FILL", explanation.Description);
        Assert.Contains("EXPLICIT", explanation.Description);
        Assert.Contains("REFUSE", explanation.Description);
        Assert.Contains("reifies generics", explanation.Description);
    }

    [Fact]
    public void ImpossibleCoercion_ExplainsTheRefusalAndSteer()
    {
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.SemanticOverflow.ImpossibleCoercion);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0610", explanation!.Code);
        Assert.Contains("statically impossible", explanation.Description);
        Assert.Contains("str(x)", explanation.Fix);
    }

    [Fact]
    public void InvalidCast_IsRetiredIntoImpossibleCoercion()
    {
        // SPY0228 retired (#1713): folded into SPY0610. The text must say so — no site emits it.
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.Semantic.InvalidCast);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0228", explanation!.Code);
        Assert.Contains("RETIRED", explanation.Description);
        Assert.Contains("SPY0610", explanation.Description);
    }

    [Theory]
    [InlineData("SPY0405")]
    [InlineData("SPY0406")]
    [InlineData("SPY0421")]
    [InlineData("SPY0422")]
    [InlineData("SPY0365")]
    public void MemberNameConflictCodes_AreRetiredIntoDuplicateDefinition(string code)
    {
        // SPY0405/SPY0406/SPY0421/SPY0422 retired (P21g D3, #2360): a property or event sharing its name
        // with a field or method is the member seam's SPY0204 at the later declaration. SPY0365 retired
        // (P21h D6, #2390): a union case twice is the same seam's SPY0204. No site emits them.
        var explanation = DiagnosticExplanations.Get(code);

        Assert.NotNull(explanation);
        Assert.Equal(code, explanation!.Code);
        Assert.Contains("RETIRED", explanation.Description);
        Assert.Contains("SPY0204", explanation.Description);
    }

    [Fact]
    public void StaticInitializerForwardRead_IsRetiredIntoTheOrderScopeAmbiguity()
    {
        // SPY0618 retired (plan-777361 D9, #2423): rule N3 retired its forward-read rule, and the shape it was narrowed to
        // is rule N2's, whose own code is SPY0619. No site emits it.
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.SemanticOverflow.StaticInitializerForwardRead);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0618", explanation!.Code);
        Assert.Contains("RETIRED", explanation.Description);
        Assert.Contains("SPY0619", explanation.Description);
    }

    [Fact]
    public void OrderScopeAmbiguousRead_NamesBothReadingsAndTheQualifiedSpelling()
    {
        // SPY0619 is rule N2 (plan-777361 D9): the text carries python's reading, scope's reading and the qualified spelling.
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.SemanticOverflow.OrderScopeAmbiguousRead);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0619", explanation!.Code);
        Assert.DoesNotContain("RETIRED", explanation.Description);
        Assert.Contains("top to bottom", explanation.Description);
        Assert.Contains("by scope", explanation.Description);
        Assert.Contains("Box.size", explanation.Fix);
    }

    [Fact]
    public void DeclarationWithoutInitializer_StatesRQiAndBothSteers()
    {
        // SPY0620 is R-QI (plan-777361 D7, D9): the steer names a value and the explicit absence.
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.SemanticOverflow.DeclarationWithoutInitializer);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0620", explanation!.Code);
        Assert.Contains("count: int = 0", explanation.Fix);
        Assert.Contains("count: int | None = None", explanation.Fix);
    }

    [Fact]
    public void InvalidN6Declaration_StatesRRkAndTheConstructSteer()
    {
        // SPY0623 is N6's declaration refusal (plan-074752 D2, R-RK, R-MI): 'global' never creates a
        // binding, and a declared name bound by a construct is steered to assign inside it.
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.SemanticOverflow.InvalidN6Declaration);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0623", explanation!.Code);
        Assert.Contains("never creates one", explanation.Description);
        Assert.Contains("SPY0225", explanation.Description);
        Assert.Contains("for t in [1, 2, 3]:\n          total = t", explanation.Fix);
    }

    [Fact]
    public void GenericTypeInPattern_IsRetiredIntoTheClosedSpelling()
    {
        // SPY0125 retired (#1708/#1619): explicit type arguments in a pattern head are now accepted;
        // a bare open head is refused SPY0345 instead.
        var explanation = DiagnosticExplanations.Get(DiagnosticCodes.Parser.GenericTypeInPattern);

        Assert.NotNull(explanation);
        Assert.Equal("SPY0125", explanation!.Code);
        Assert.Contains("RETIRED", explanation.Description);
        Assert.Contains("SPY0345", explanation.Description);
    }
}
