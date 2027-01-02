using FluentAssertions;
using Sharpy.Compiler;
using Sharpy.Lsp.Handlers;
using Xunit;
using static Sharpy.Lsp.Handlers.SharpySemanticTokensHandler;

namespace Sharpy.Lsp.Tests;

/// <summary>
/// Tests for semantic token collection used by SharpySemanticTokensHandler.
/// Verifies token type assignment, modifier bits, and AST traversal coverage.
/// </summary>
public class SemanticTokensTests
{
    private readonly CompilerApi _api = new();

    private System.Collections.Generic.List<RawToken> CollectTokensFrom(string source)
    {
        var parseResult = _api.Parse(source);
        parseResult.Success.Should().BeTrue("source should parse without errors: {0}",
            string.Join("; ", parseResult.Diagnostics.Select(d => d.Message)));
        parseResult.Ast.Should().NotBeNull();

        var tokens = new System.Collections.Generic.List<RawToken>();
        SharpySemanticTokensHandler.CollectTokens(parseResult.Ast!.Body, tokens);
        return tokens;
    }

    #region Token type assignment

    [Fact]
    public void DecoratedStatement_InnerStatementAndDecorator_GetTokens()
    {
        // Statement-scoped @suppress (#1024): the wrapper must be transparent to coloring —
        // the decorator gets a decorator token and everything inside the wrapped statement
        // is tokenized exactly as if unwrapped (`not` emits a keyword token).
        var tokens = CollectTokensFrom(
            "def main() -> None:\n    flag: bool = True\n    @suppress(\"SPY0480\")\n    flag = not flag\n    print(flag)");
        tokens.Should().Contain(t => t.TokenType == TDecorator && t.Line == 2,
            "@suppress should be colored as a decorator");
        tokens.Should().Contain(t => t.TokenType == TKeyword && t.Line == 3,
            "the wrapped statement's contents should still produce tokens");
    }

    [Fact]
    public void Function_GetsTokenTypeFunction()
    {
        var tokens = CollectTokensFrom("def greet() -> str:\n    return \"hi\"\ndef main():\n    print(greet())");
        tokens.Should().Contain(t => t.TokenType == TFunction && t.Line == 0, "greet should be a function token");
        tokens.Should().Contain(t => t.TokenType == TFunction && t.Line == 2, "main should be a function token");
    }

    [Fact]
    public void Class_GetsTokenTypeClass()
    {
        var tokens = CollectTokensFrom("class Foo:\n    x: int = 0\ndef main():\n    f: Foo = Foo()\n    print(f.x)");
        tokens.Should().Contain(t => t.TokenType == TClass && t.Line == 0);
    }

    [Fact]
    public void Struct_GetsTokenTypeStruct()
    {
        var tokens = CollectTokensFrom("struct Point:\n    x: int\n    y: int\ndef main():\n    p: Point = Point(x=1, y=2)\n    print(p.x)");
        tokens.Should().Contain(t => t.TokenType == TStruct && t.Line == 0);
    }

    [Fact]
    public void Interface_GetsTokenTypeInterface()
    {
        var tokens = CollectTokensFrom(
            "interface Drawable:\n    def draw(self) -> str:\n        pass\n" +
            "class Circle(Drawable):\n    def draw(self) -> str:\n        return \"circle\"\n" +
            "def main():\n    c: Circle = Circle()\n    print(c.draw())");
        tokens.Should().Contain(t => t.TokenType == TInterface && t.Line == 0);
    }

    [Fact]
    public void Enum_GetsTokenTypeEnum()
    {
        var tokens = CollectTokensFrom("enum Color:\n    RED = 0\n    GREEN = 1\ndef main():\n    c: Color = Color.RED\n    print(c)");
        tokens.Should().Contain(t => t.TokenType == TEnum && t.Line == 0);
    }

    [Fact]
    public void EnumMember_GetsTokenTypeEnumMember()
    {
        var tokens = CollectTokensFrom("enum Color:\n    RED = 0\n    GREEN = 1\ndef main():\n    c: Color = Color.RED\n    print(c)");
        var members = tokens.Where(t => t.TokenType == TEnumMember).ToList();
        members.Should().HaveCount(2);
        members.Should().Contain(t => t.Line == 1, "RED on line 2 (0-based: 1)");
        members.Should().Contain(t => t.Line == 2, "GREEN on line 3 (0-based: 2)");
    }

    [Fact]
    public void Variable_GetsTokenTypeVariable()
    {
        var tokens = CollectTokensFrom("x: int = 42\ndef main():\n    print(x)");
        tokens.Should().Contain(t => t.TokenType == TVariable && t.Line == 0);
    }

    // ── Nested union / delegate / alias tokens (#1729) ──
    // CollectTokens recurses into a type body (CollectTokens(c.Body, …)), so a nested union,
    // delegate or alias emits the same tokens it would at module level, one indent level deeper.

    [Fact]
    public void NestedUnion_HeadIsTypeToken_CasesAreEnumMemberTokens()
    {
        // Line 0: class Host; line 1: union Shape (TType); lines 2-3: cases (TEnumMember).
        var tokens = CollectTokensFrom(
            "class Host:\n    union Shape:\n        case Circle(r: float)\n        case Square(s: float)\n");

        tokens.Should().Contain(t => t.TokenType == TClass && t.Line == 0, "the host class head");
        tokens.Should().Contain(t => t.TokenType == TType && t.Line == 1,
            "a nested union head colors as a `type` declaration, on its own line");
        var caseTokens = tokens.Where(t => t.TokenType == TEnumMember).ToList();
        caseTokens.Should().HaveCount(2, "the two nested union cases each get an enumMember token");
        caseTokens.Should().Contain(t => t.Line == 2);
        caseTokens.Should().Contain(t => t.Line == 3);
    }

    [Fact]
    public void NestedDelegate_HeadIsTypeToken_ParametersAreParameterTokens()
    {
        // Line 0: class Host; line 1: delegate Cb(v: int) -> None.
        var tokens = CollectTokensFrom("class Host:\n    delegate Cb(v: int) -> None\n");

        tokens.Should().Contain(t => t.TokenType == TType && t.Line == 1,
            "a nested delegate head colors as a `type` declaration");
        tokens.Should().Contain(t => t.TokenType == TParameter && t.Line == 1,
            "the nested delegate's parameter `v` colors as a parameter declaration");
    }

    [Fact]
    public void NestedTypeAlias_HeadIsTypeToken()
    {
        // Line 0: class Host; line 1: type Id = int. The alias emits no member but is still tokenized.
        var tokens = CollectTokensFrom("class Host:\n    type Id = int\n    x: int = 0\n");

        tokens.Should().Contain(t => t.TokenType == TType && t.Line == 1,
            "a nested type-alias head colors as a `type` declaration on its own line");
        // Positive control: the sibling field `x` on line 2 still tokenizes as a variable, so the
        // alias arm did not suppress the rest of the body.
        tokens.Should().Contain(t => t.TokenType == TVariable && t.Line == 2,
            "the field after the alias is still tokenized");
    }

    [Fact]
    public void Parameter_GetsTokenTypeParameter()
    {
        var tokens = CollectTokensFrom("def add(a: int, b: int) -> int:\n    return a + b\ndef main():\n    print(add(1, 2))");
        var params_ = tokens.Where(t => t.TokenType == TParameter).ToList();
        // 2 declaration tokens (a, b) + 2 usage-site tokens (a, b in return a + b)
        params_.Should().HaveCount(4, "a and b should have declaration and usage-site tokens");
    }

    [Fact]
    public void Property_GetsTokenTypeProperty()
    {
        var tokens = CollectTokensFrom(@"
class Box:
    _value: int
    def __init__(self, v: int):
        self._value = v
    property get value(self) -> int:
        return self._value

def main():
    b: Box = Box(1)
    print(b.value)
");
        tokens.Should().Contain(t => t.TokenType == TProperty);
    }

    [Fact]
    public void PropertyObservers_GetKeywordAndParameterTokens()
    {
        // Observer clauses parse unconditionally (gating is semantic), so the token collector
        // sees them even without the feature enabled (#416).
        var tokens = CollectTokensFrom(
            "class Character:\n" +
            "    property health: int = 0\n" +
            "        before_set(new_value):\n" +
            "            print(new_value)\n" +
            "        after_set(old_value):\n" +
            "            print(old_value)\n");

        // before_set (line 2) and after_set (line 4) keywords.
        tokens.Should().Contain(t => t.TokenType == TKeyword && t.Line == 2);
        tokens.Should().Contain(t => t.TokenType == TKeyword && t.Line == 4);
        // The declared observer parameters new_value / old_value.
        tokens.Should().Contain(t => t.TokenType == TParameter && t.Line == 2);
        tokens.Should().Contain(t => t.TokenType == TParameter && t.Line == 4);
    }

    #endregion

    #region Modifier bits

    [Fact]
    public void Function_HasDeclarationAndDefinitionModifiers()
    {
        var tokens = CollectTokensFrom("def greet() -> str:\n    return \"hi\"\ndef main():\n    print(greet())");
        var funcToken = tokens.First(t => t.TokenType == TFunction && t.Line == 0);
        (funcToken.Modifiers & ModDeclaration).Should().NotBe(0, "function should have declaration modifier");
        (funcToken.Modifiers & ModDefinition).Should().NotBe(0, "function should have definition modifier");
    }

    [Fact]
    public void AsyncFunction_HasAsyncModifier()
    {
        var tokens = CollectTokensFrom("async def fetch() -> int:\n    return 42\ndef main():\n    print(1)");
        var funcToken = tokens.First(t => t.TokenType == TFunction && t.Line == 0);
        (funcToken.Modifiers & ModAsync).Should().NotBe(0, "async function should have async modifier");
    }

    [Fact]
    public void StaticFunction_HasStaticModifier()
    {
        var tokens = CollectTokensFrom(@"
class Util:
    @static
    def helper() -> int:
        return 1

def main():
    print(Util.helper())
");
        var funcTokens = tokens.Where(t => t.TokenType == TFunction).ToList();
        funcTokens.Should().Contain(t => (t.Modifiers & ModStatic) != 0, "static method should have static modifier");
    }

    [Fact]
    public void ConstVariable_HasReadonlyModifier()
    {
        var tokens = CollectTokensFrom("const MAX: int = 100\ndef main():\n    print(MAX)");
        var varToken = tokens.First(t => t.TokenType == TVariable);
        (varToken.Modifiers & ModReadonly).Should().NotBe(0, "const should have readonly modifier");
        (varToken.Modifiers & ModDeclaration).Should().NotBe(0, "const should have declaration modifier");
    }

    [Fact]
    public void Class_HasDeclarationAndDefinitionModifiers()
    {
        var tokens = CollectTokensFrom("class Foo:\n    x: int = 0\ndef main():\n    f: Foo = Foo()\n    print(f.x)");
        var classToken = tokens.First(t => t.TokenType == TClass);
        (classToken.Modifiers & ModDeclaration).Should().NotBe(0);
        (classToken.Modifiers & ModDefinition).Should().NotBe(0);
    }

    [Fact]
    public void Parameter_HasDeclarationModifier()
    {
        var tokens = CollectTokensFrom("def add(a: int) -> int:\n    return a\ndef main():\n    print(add(1))");
        var paramToken = tokens.First(t => t.TokenType == TParameter);
        (paramToken.Modifiers & ModDeclaration).Should().NotBe(0);
    }

    [Fact]
    public void EnumMember_HasDeclarationModifier()
    {
        var tokens = CollectTokensFrom("enum Color:\n    RED = 0\ndef main():\n    c: Color = Color.RED\n    print(c)");
        var memberToken = tokens.First(t => t.TokenType == TEnumMember);
        (memberToken.Modifiers & ModDeclaration).Should().NotBe(0);
    }

    #endregion

    #region AST traversal coverage

    [Fact]
    public void IfStatement_TraversesAllBranches()
    {
        var tokens = CollectTokensFrom(@"
def main():
    x: int = 1
    if x > 0:
        y: int = 2
        print(y)
    elif x < 0:
        z: int = 3
        print(z)
    else:
        w: int = 4
        print(w)
");
        var varTokens = tokens.Where(t => t.TokenType == TVariable).ToList();
        varTokens.Should().HaveCountGreaterThanOrEqualTo(4, "x, y, z, w should all produce variable tokens");
    }

    [Fact]
    public void ForStatement_TraversesBody()
    {
        var tokens = CollectTokensFrom(@"
def main():
    for i in range(10):
        x: int = i
        print(x)
");
        tokens.Should().Contain(t => t.TokenType == TVariable, "variable inside for body should be found");
    }

    [Fact]
    public void WhileStatement_TraversesBody()
    {
        var tokens = CollectTokensFrom(@"
def main():
    i: int = 0
    while i < 10:
        j: int = i
        i = i + 1
    print(i)
");
        var varTokens = tokens.Where(t => t.TokenType == TVariable).ToList();
        varTokens.Should().HaveCountGreaterThanOrEqualTo(2, "i and j should be found");
    }

    [Fact]
    public void TryStatement_TraversesAllParts()
    {
        var tokens = CollectTokensFrom(@"
def main():
    try:
        x: int = 1
        print(x)
    except Exception:
        y: int = 2
        print(y)
    finally:
        z: int = 3
        print(z)
");
        var varTokens = tokens.Where(t => t.TokenType == TVariable).ToList();
        varTokens.Should().HaveCountGreaterThanOrEqualTo(3, "x, y, z should all be found");
    }

    [Fact]
    public void MatchStatement_TraversesCaseBodies()
    {
        var tokens = CollectTokensFrom(@"
def main():
    x: int = 1
    match x:
        case 1:
            y: int = 10
            print(y)
        case 2:
            z: int = 20
            print(z)
        case _:
            w: int = 30
            print(w)
");
        var varTokens = tokens.Where(t => t.TokenType == TVariable).ToList();
        varTokens.Should().HaveCountGreaterThanOrEqualTo(4, "x, y, z, w should all be found");
    }

    [Fact]
    public void ClassWithMethods_TraversesBody()
    {
        var tokens = CollectTokensFrom(@"
class Animal:
    name: str
    def __init__(self, name: str):
        self.name = name
    def speak(self) -> str:
        return self.name

def main():
    a: Animal = Animal(""dog"")
    print(a.speak())
");
        tokens.Should().Contain(t => t.TokenType == TClass && t.Line == 1, "Animal class");
        var methods = tokens.Where(t => t.TokenType == TFunction).ToList();
        methods.Should().HaveCountGreaterThanOrEqualTo(2, "__init__ and speak should be found");
    }

    [Fact]
    public void SelfParameter_IsSkipped()
    {
        var tokens = CollectTokensFrom(@"
class Foo:
    x: int = 0
    def method(self, a: int) -> int:
        return a + self.x

def main():
    f: Foo = Foo()
    print(f.method(1))
");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter).ToList();
        // self should be skipped; "a" declaration + "a" usage in "return a + self.x"
        paramTokens.Should().HaveCount(2);
        paramTokens.Should().OnlyContain(t => t.Length == 1, "all parameter tokens should be for 'a' with length 1");
    }

    [Fact]
    public void Decorator_GetsTokenTypeDecorator()
    {
        var tokens = CollectTokensFrom(@"
class Foo:
    @static
    def helper() -> int:
        return 1

def main():
    print(Foo.helper())
");
        tokens.Should().Contain(t => t.TokenType == TDecorator, "decorator should produce decorator token");
    }

    [Fact]
    public void Tokens_UseZeroBasedPositions()
    {
        var tokens = CollectTokensFrom("x: int = 1\ndef main():\n    print(x)");
        // x is at line 1 col 1 in compiler (1-based) -> line 0 col 0 in LSP (0-based)
        var varToken = tokens.First(t => t.TokenType == TVariable);
        varToken.Line.Should().Be(0, "first line should be 0 in LSP coordinates");
        varToken.Col.Should().Be(0, "first column should be 0 in LSP coordinates");
    }

    [Fact]
    public void Token_LengthMatchesNameLength()
    {
        var tokens = CollectTokensFrom("def greet() -> str:\n    return \"hi\"\ndef main():\n    print(greet())");
        var greetToken = tokens.First(t => t.TokenType == TFunction && t.Line == 0);
        greetToken.Length.Should().Be(5, "greet has 5 characters");

        var mainToken = tokens.First(t => t.TokenType == TFunction && t.Line == 2);
        mainToken.Length.Should().Be(4, "main has 4 characters");
    }

    [Fact]
    public void BacktickedDecorator_TokenLengthCoversBackticks()
    {
        // @`static` is legal (the escaped spelling resolves to the static decorator, #1604).
        // With no argument list the token takes the recorded ColumnStart..ColumnEnd extent,
        // which spans "@`static`" — nine columns, backticks included (#1454).
        var tokens = CollectTokensFrom(
            "class Foo:\n    @`static`\n    def helper() -> int:\n        return 1\n" +
            "def main():\n    print(Foo.helper())");
        var plain = tokens.First(t => t.TokenType == TDecorator && t.Line == 1);
        plain.Length.Should().Be(9, "\"@`static`\" spans nine source columns, backticks included");

        // With arguments the extent is rebuilt from the recorded escape flags; bracket-attribute
        // parts record them, so the token covers "@[`Obsolete`" — twelve columns (#1454).
        var bracket = CollectTokensFrom(
            "@[`Obsolete`(\"old\")]\ndef old_fn() -> None:\n    pass\ndef main():\n    old_fn()");
        var attr = bracket.First(t => t.TokenType == TDecorator);
        attr.Length.Should().Be(12, "\"@[`Obsolete`\" spans twelve source columns, backticks included");
    }

    [Fact]
    public void BacktickedRegularDecoratorWithArgs_TokenLengthCoversBackticks()
    {
        // The REGULAR arm with arguments: the extent is rebuilt from the per-part escape flags
        // the parser records since #1604 — before that the regular arm dropped them and the
        // token was two columns short per escaped part.
        var tokens = CollectTokensFrom(
            "@`deprecated`(\"old\")\ndef old_fn() -> None:\n    pass\ndef main():\n    old_fn()");
        var deco = tokens.First(t => t.TokenType == TDecorator);
        deco.Length.Should().Be(13, "\"@`deprecated`\" spans thirteen source columns, backticks included");
    }

    [Fact]
    public void BacktickedEnumMember_TokenLengthCoversBackticks()
    {
        // The symbol-less fallback reads the EnumMember's recorded escape flag (#1604); the
        // token spans "`class`" — seven columns, backticks included.
        var tokens = CollectTokensFrom("enum E:\n    `class` = 1\n    RED = 2\n");
        var members = tokens.Where(t => t.TokenType == TEnumMember).ToList();

        members[0].Length.Should().Be(7, "\"`class`\" spans seven source columns, backticks included");
        members[1].Length.Should().Be(3, "bare members keep the bare spelling length");
    }

    [Fact]
    public void EmptyStatementList_ProducesNoTokens()
    {
        var tokens = new System.Collections.Generic.List<RawToken>();
        SharpySemanticTokensHandler.CollectTokens(
            Enumerable.Empty<Sharpy.Compiler.Parser.Ast.Statement>(),
            tokens);
        tokens.Should().BeEmpty();
    }

    #endregion

    #region Keyword tokens for operator-keywords

    [Fact]
    public void NotKeyword_GetsTokenTypeKeyword()
    {
        var tokens = CollectTokensFrom("def main():\n    x: bool = not True\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'not' should produce a keyword token");
        keywords[0].Length.Should().Be(3, "not has 3 characters");
    }

    [Fact]
    public void AndKeyword_GetsTokenTypeKeyword()
    {
        var tokens = CollectTokensFrom("def main():\n    x: bool = True and False\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'and' should produce a keyword token");
        keywords[0].Length.Should().Be(3, "and has 3 characters");
    }

    [Fact]
    public void OrKeyword_GetsTokenTypeKeyword()
    {
        var tokens = CollectTokensFrom("def main():\n    x: bool = True or False\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'or' should produce a keyword token");
        keywords[0].Length.Should().Be(2, "or has 2 characters");
    }

    [Fact]
    public void InKeyword_InBinaryOp_GetsTokenTypeKeyword()
    {
        var tokens = CollectTokensFrom("def main():\n    items: list[int] = [1, 2, 3]\n    x: bool = 1 in items\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'in' should produce a keyword token");
        keywords[0].Length.Should().Be(2, "in has 2 characters");
    }

    [Fact]
    public void NotKeyword_InUnaryExpression_HasCorrectPosition()
    {
        // "def main():\n    x: bool = not True"
        // "not" starts at line 2 (1-based), column 15 (1-based) -> LSP line 1, col 14
        var tokens = CollectTokensFrom("def main():\n    x: bool = not True\n    print(x)");
        var keyword = tokens.First(t => t.TokenType == TKeyword);
        keyword.Line.Should().Be(1, "not is on the second line (0-based)");
        keyword.Col.Should().Be(14, "not starts at column 15 (1-based) -> 14 (0-based)");
    }

    [Fact]
    public void MultipleKeywords_InComplexExpression()
    {
        var tokens = CollectTokensFrom("def main():\n    x: bool = not True and not False\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        // "not" (first), "and", "not" (second)
        keywords.Should().HaveCount(3, "not, and, not should all produce keyword tokens");
    }

    [Fact]
    public void AndKeyword_MultiLine_HasCorrectPosition()
    {
        // "and" on a different line, using backslash line continuation
        // Line 2: "    x: bool = True \"
        // Line 3: "        and False"
        // "and" is at line 3, col 9 (1-based) -> LSP (2, 8)
        var tokens = CollectTokensFrom(
            "def main():\n    x: bool = True \\\n        and False\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'and' should produce a keyword token");
        keywords[0].Line.Should().Be(2, "and is on line 3 (0-based: 2)");
        keywords[0].Col.Should().Be(8, "and starts at column 9 (0-based: 8)");
        keywords[0].Length.Should().Be(3);
    }

    [Fact]
    public void OrKeyword_MultiLine_HasCorrectPosition()
    {
        // "or" on a different line, using backslash line continuation
        // Line 2: "    x: bool = True \"
        // Line 3: "        or False"
        // "or" is at line 3, col 9 (1-based) -> LSP (2, 8)
        var tokens = CollectTokensFrom(
            "def main():\n    x: bool = True \\\n        or False\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'or' should produce a keyword token");
        keywords[0].Line.Should().Be(2, "or is on line 3 (0-based: 2)");
        keywords[0].Col.Should().Be(8, "or starts at column 9 (0-based: 8)");
        keywords[0].Length.Should().Be(2);
    }

    [Fact]
    public void InKeyword_MultiLine_HasCorrectPosition()
    {
        // "in" on a different line, using backslash line continuation
        // Line 2: "    items: list[int] = [1, 2, 3]"
        // Line 3: "    x: bool = 1 \"
        // Line 4: "        in items"
        // "in" is at line 4, col 9 (1-based) -> LSP (3, 8)
        var tokens = CollectTokensFrom(
            "def main():\n    items: list[int] = [1, 2, 3]\n    x: bool = 1 \\\n        in items\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().ContainSingle("'in' should produce a keyword token");
        keywords[0].Line.Should().Be(3, "in is on line 4 (0-based: 3)");
        keywords[0].Col.Should().Be(8, "in starts at column 9 (0-based: 8)");
        keywords[0].Length.Should().Be(2);
    }

    [Fact]
    public void NotInKeyword_MultiLine_HasCorrectPositions()
    {
        // "not in" on a different line, using backslash line continuation
        // Line 3: "    x: bool = 1 \"
        // Line 4: "        not in items"
        // "not" at (4, 9) -> LSP (3, 8), "in" at (4, 13) -> LSP (3, 12)
        var tokens = CollectTokensFrom(
            "def main():\n    items: list[int] = [1, 2, 3]\n    x: bool = 1 \\\n        not in items\n    print(x)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().HaveCount(2, "'not' and 'in' should each produce a keyword token");
        var notToken = keywords.First(t => t.Length == 3);
        var inToken = keywords.First(t => t.Length == 2);
        notToken.Line.Should().Be(3, "not is on line 4 (0-based: 3)");
        notToken.Col.Should().Be(8, "not starts at column 9 (0-based: 8)");
        inToken.Line.Should().Be(3, "in is on line 4 (0-based: 3)");
        inToken.Col.Should().Be(12, "in starts at column 13 (0-based: 12)");
    }

    [Fact]
    public void IsNotKeyword_MultiLine_HasCorrectPositions()
    {
        // "is not" on a different line, using backslash line continuation
        // Line 2: "    x: int = 5"
        // Line 3: "    y: bool = x \"
        // Line 4: "        is not None"
        // "is" at (4, 9) -> LSP (3, 8), "not" at (4, 12) -> LSP (3, 11)
        var tokens = CollectTokensFrom(
            "def main():\n    x: int = 5\n    y: bool = x \\\n        is not None\n    print(y)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keywords.Should().HaveCount(2, "'is' and 'not' should each produce a keyword token");
        var isToken = keywords.First(t => t.Length == 2);
        var notToken = keywords.First(t => t.Length == 3);
        isToken.Line.Should().Be(3, "is is on line 4 (0-based: 3)");
        isToken.Col.Should().Be(8, "is starts at column 9 (0-based: 8)");
        notToken.Line.Should().Be(3, "not is on line 4 (0-based: 3)");
        notToken.Col.Should().Be(11, "not starts at column 12 (0-based: 11)");
    }

    [Fact]
    public void AndKeyword_SingleLine_RegressionPosition()
    {
        // Single-line: ensure stored positions work for same-line too
        // "    x: bool = True and False"
        // "and" at (2, 20) -> LSP (1, 19)
        var tokens = CollectTokensFrom("def main():\n    x: bool = True and False\n    print(x)");
        var keyword = tokens.Where(t => t.TokenType == TKeyword).ToList();
        keyword.Should().ContainSingle();
        keyword[0].Line.Should().Be(1, "and is on line 2 (0-based: 1)");
        keyword[0].Col.Should().Be(19, "and starts at column 20 (0-based: 19)");
        keyword[0].Length.Should().Be(3);
    }

    #endregion

    #region Parameter usage-site tokens

    [Fact]
    public void ParameterUsageSite_GetsTokenTypeParameter()
    {
        var tokens = CollectTokensFrom("def foo(id: int) -> int:\n    return id\ndef main():\n    print(foo(1))");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter).ToList();
        // declaration of id + usage of id in return
        paramTokens.Should().HaveCount(2, "id should have declaration and usage-site tokens");
    }

    [Fact]
    public void ParameterUsageSite_InCondition_GetsTokenTypeParameter()
    {
        var tokens = CollectTokensFrom("def check(x: int) -> bool:\n    if x > 0:\n        return True\n    return False\ndef main():\n    print(check(1))");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter).ToList();
        // declaration of x + usage in "if x > 0" + usage in neither (x is in a conditional expression)
        paramTokens.Should().HaveCountGreaterThanOrEqualTo(2, "x should appear at declaration and at least one usage site");
    }

    [Fact]
    public void ParameterUsageSite_InFunctionCall_GetsTokenTypeParameter()
    {
        var tokens = CollectTokensFrom("def greet(name: str) -> str:\n    return name.upper()\ndef main():\n    print(greet(\"test\"))");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter).ToList();
        // declaration + usage in name.upper()
        paramTokens.Should().HaveCount(2, "name should have declaration and usage-site tokens");
    }

    [Fact]
    public void ParameterUsageSite_MultipleParams_GetsTokenTypeParameter()
    {
        var tokens = CollectTokensFrom("def add(a: int, b: int) -> int:\n    return a + b\ndef main():\n    print(add(1, 2))");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter).ToList();
        // a declaration + b declaration + a usage + b usage
        paramTokens.Should().HaveCount(4, "both parameters should have declaration and usage tokens");
    }

    [Fact]
    public void ParameterUsageSite_DoesNotLeakBetweenFunctions()
    {
        var tokens = CollectTokensFrom(
            "def foo(x: int) -> int:\n    return x\n" +
            "def bar(y: int) -> int:\n    return y\n" +
            "def main():\n    print(foo(1))");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter).ToList();
        // foo: x declaration + x usage; bar: y declaration + y usage
        paramTokens.Should().HaveCount(4, "each function's parameters should be tracked independently");
    }

    #endregion

    #region String literal tokens

    [Fact]
    public void StringLiteral_GetsTokenTypeString()
    {
        var tokens = CollectTokensFrom("def main():\n    x: str = \"hello\"");
        tokens.Should().Contain(t => t.TokenType == TString, "string literal should get string token type");
    }

    #endregion

    #region ModifiedArgument tokens

    [Fact]
    public void ModifiedArgument_EmitsKeywordToken()
    {
        // Line 1: "def increment(x: ref int):"
        // Line 2: "    x = x + 1"
        // Line 3: "def main():"
        // Line 4: "    a: int = 5"
        // Line 5: "    increment(ref a)"
        // The call-site "ref" in "increment(ref a)" should emit a TKeyword token.
        // Line 5: "    increment(ref a)"
        //          123456789012345678
        // "ref" starts at column 15 (1-based) -> LSP (4, 14)
        var tokens = CollectTokensFrom(
            "def increment(x: ref int):\n    x = x + 1\ndef main():\n    a: int = 5\n    increment(ref a)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword && t.Line == 4).ToList();
        keywords.Should().Contain(t => t.Length == 3,
            "'ref' at the call site should produce a keyword token with length 3");
    }

    [Fact]
    public void ModifiedArgument_OutModifier_EmitsKeywordToken()
    {
        // Line 1: "def try_parse(s: str, result: out int) -> bool:"
        // Line 2: "    result = int(s)"
        // Line 3: "    return True"
        // Line 4: "def main():"
        // Line 5: "    value: int = 0"
        // Line 6: "    try_parse(\"42\", out value)"
        // The call-site "out" should emit a TKeyword token with length 3.
        var tokens = CollectTokensFrom(
            "def try_parse(s: str, result: out int) -> bool:\n" +
            "    result = int(s)\n" +
            "    return True\n" +
            "def main():\n" +
            "    value: int = 0\n" +
            "    try_parse(\"42\", out value)");
        var keywordsOnCallLine = tokens.Where(t => t.TokenType == TKeyword && t.Line == 5).ToList();
        keywordsOnCallLine.Should().Contain(t => t.Length == 3,
            "'out' at the call site should produce a keyword token with length 3");
    }

    [Fact]
    public void ModifiedArgument_InModifier_EmitsKeywordToken()
    {
        var tokens = CollectTokensFrom(
            "def process(x: in int):\n    print(x)\ndef main():\n    a: int = 5\n    process(in a)");
        var keywords = tokens.Where(t => t.TokenType == TKeyword && t.Line == 4).ToList();
        keywords.Should().Contain(t => t.Length == 2,
            "'in' at the call site should produce a keyword token with length 2");
    }

    [Fact]
    public void ModifiedArgument_OutInlineDeclaration_EmitsKeywordAndTypeTokens()
    {
        var tokens = CollectTokensFrom(
            "def try_parse(s: str, result: out int) -> bool:\n" +
            "    result = int(s)\n" +
            "    return True\n" +
            "def main():\n" +
            "    try_parse(\"42\", out value: int)");
        var keywordsOnCallLine = tokens.Where(t => t.TokenType == TKeyword && t.Line == 4).ToList();
        keywordsOnCallLine.Should().Contain(t => t.Length == 3,
            "'out' at the call site should produce a keyword token with length 3");
        var typeTokensOnCallLine = tokens.Where(t => t.TokenType == TType && t.Line == 4).ToList();
        typeTokensOnCallLine.Should().Contain(t => t.Length == 3,
            "'int' inline type annotation should produce a type token");
    }

    #endregion

    #region let declarations (#1974)

    private const string TryParseHeader =
        "def try_parse(s: str, result: out int) -> bool:\n" +
        "    result = int(s)\n" +
        "    return True\n" +
        "def main():\n";

    private static RawToken Keyword(int line, int col, int length) => new(line, col, length, TKeyword, 0);

    private static RawToken Declaration(int line, int col, int length) => new(line, col, length, TVariable, ModDeclaration);

    [Fact]
    public void Let_UnannotatedName_KeywordAndDeclarationTokens()
    {
        // "    let x = 5": `let` at 0-based col 4, `x` at col 8.
        var tokens = CollectTokensFrom("def main():\n    let x = 5\n    print(x)");
        tokens.Where(t => t.Line == 1).Should().BeEquivalentTo(
            new[] { Keyword(1, 4, 3), Declaration(1, 8, 1) },
            "`let` is a keyword token and the let-declared name a declaration token");
    }

    [Fact]
    public void Let_AnnotatedName_KeywordAndDeclarationTokens()
    {
        var tokens = CollectTokensFrom("def main():\n    let x: int = 5\n    print(x)");
        tokens.Where(t => t.Line == 1).Should().BeEquivalentTo(
            new[] { Keyword(1, 4, 3), Declaration(1, 8, 1) },
            "`let x: T = e` tokenizes like `let x = e`; the annotation is left to the client grammar");
    }

    [Fact]
    public void Let_TupleWithStarredTarget_EveryNameIsADeclaration()
    {
        // "    let a, *rest = [1, 2, 3]": a at col 8, rest at col 12 (after the `*`).
        var tokens = CollectTokensFrom("def main():\n    let a, *rest = [1, 2, 3]\n    print(a)");
        tokens.Where(t => t.Line == 1).Should().BeEquivalentTo(
            new[] { Keyword(1, 4, 3), Declaration(1, 8, 1), Declaration(1, 12, 4) });
    }

    [Fact]
    public void Let_NestedTupleTarget_EveryNameIsADeclaration()
    {
        // "    let (a, b), c = ((1, 2), 3)": a at col 9, b at col 12, c at col 16.
        var tokens = CollectTokensFrom("def main():\n    let (a, b), c = ((1, 2), 3)\n    print(a)");
        tokens.Where(t => t.Line == 1).Should().BeEquivalentTo(
            new[] { Keyword(1, 4, 3), Declaration(1, 9, 1), Declaration(1, 12, 1), Declaration(1, 16, 1) });
    }

    [Fact]
    public void Let_NameSpelledLikeAParameter_IsOneDeclarationToken()
    {
        // The let target is not walked as a read: a name that matches a parameter must not also
        // get a parameter token at the same position.
        var tokens = CollectTokensFrom("def f(x: int) -> None:\n    if x > 0:\n        let x = 5\n        print(x)");
        tokens.Where(t => t.Line == 2).Should().BeEquivalentTo(
            new[] { Keyword(2, 8, 3), Declaration(2, 12, 1) });
    }

    [Fact]
    public void KeywordlessAssignment_GetsNoKeywordToken()
    {
        // Positive control for the IsLet key: the same statement without `let` has no keyword token.
        var tokens = CollectTokensFrom("def main():\n    x = 5\n    print(x)");
        tokens.Should().NotContain(t => t.Line == 1 && t.TokenType == TKeyword);
    }

    [Fact]
    public void OutLet_InlineName_IsADeclarationToken()
    {
        // "    try_parse(\"42\", out let v)": `out` at col 20, `v` at col 28.
        var tokens = CollectTokensFrom(TryParseHeader + "    try_parse(\"42\", out let v)\n    print(v)");
        var callLine = tokens.Where(t => t.Line == 4).ToList();
        callLine.Should().Contain(Keyword(4, 20, 3), "`out` keeps its keyword token");
        callLine.Should().Contain(Keyword(4, 24, 3), "`let` is a keyword token at its own position");
        callLine.Should().Contain(Declaration(4, 28, 1), "the `out let` name is a declaration token");
        callLine.Should().NotContain(t => t.TokenType == TParameter, "the inline name is not a read");
    }

    /// <summary>Each form that carries an introducer: both keywords are coloured alike, and the walrus' at its own place.</summary>
    [Theory]
    [InlineData("    KW x = 5", 4)]
    [InlineData("    KW x: int = 5", 4)]
    [InlineData("    print((KW   x := 5))", 11)]
    [InlineData("    if (KW x := 5) > 1:\n        pass", 8)]
    public void Introducer_IsAKeywordToken(string line, int column)
    {
        foreach (var keyword in new[] { "let", "var" })
            CollectTokensFrom($"def main():\n{line.Replace("KW", keyword)}\n").Where(t => t.Line == 1 && t.TokenType == TKeyword)
                .Should().Equal(new[] { Keyword(1, column, 3) }, keyword);
    }

    [Fact]
    public void OutLet_WideSpacing_KeywordTokenSitsOnTheLetToken()
    {
        // "    try_parse(\"42\", out   let   v)": `let` at col 26, `v` at col 32 — not derivable
        // from `out` or the name, so the token reads the parser-recorded `let` position.
        var tokens = CollectTokensFrom(TryParseHeader + "    try_parse(\"42\", out   let   v)\n    print(v)");
        tokens.Where(t => t.Line == 4 && t.TokenType is TKeyword or TVariable).Should().BeEquivalentTo(
            new[] { Keyword(4, 20, 3), Keyword(4, 26, 3), Declaration(4, 32, 1) });
    }

    [Fact]
    public void OutLet_AnnotatedInlineName_IsADeclarationToken()
    {
        var tokens = CollectTokensFrom(TryParseHeader + "    try_parse(\"42\", out let v: int)\n    print(v)");
        var callLine = tokens.Where(t => t.Line == 4).ToList();
        callLine.Should().Contain(Keyword(4, 20, 3));
        callLine.Should().Contain(Keyword(4, 24, 3));
        callLine.Should().Contain(Declaration(4, 28, 1));
        callLine.Should().Contain(new RawToken(4, 31, 3, TType, 0), "the inline annotation keeps its type token");
    }

    #endregion

    #region QuestionMark (early-return) operator tokens

    [Fact]
    public void QuestionMarkOperator_EmitsKeywordToken()
    {
        // "?" postfix early-return operator should be highlighted as a keyword.
        // Line 1: "def f() -> int !str:"
        // Line 2: "    x: int = compute()?"
        var tokens = CollectTokensFrom(
            "def compute() -> int !str:\n    return 1\n" +
            "def f() -> int !str:\n    x: int = compute()?\n    return x");
        var keywords = tokens.Where(t => t.TokenType == TKeyword && t.Length == 1).ToList();
        keywords.Should().ContainSingle("the postfix '?' should produce a single one-character keyword token");
    }

    [Fact]
    public void QuestionMarkOperator_HasCorrectPosition()
    {
        // Line 4 (0-based 3): "    x: int = compute()?"
        //                      1234567890123456789012345
        // The '?' is at column 23 (1-based) -> LSP (3, 22)
        var tokens = CollectTokensFrom(
            "def compute() -> int !str:\n    return 1\n" +
            "def f() -> int !str:\n    x: int = compute()?\n    return x");
        var question = tokens.Single(t => t.TokenType == TKeyword && t.Length == 1);
        question.Line.Should().Be(3, "the '?' is on line 4 (0-based: 3)");
        question.Col.Should().Be(22, "the '?' is at column 23 (1-based) -> 22 (0-based)");
    }

    [Fact]
    public void QuestionMarkOperator_RecursesIntoOperand()
    {
        // The operand of "?" should still be traversed for parameter usage tokens.
        // Line 1: "def f(x: int) -> int !str:"
        // Line 2: "    y: int = compute(x)?"
        var tokens = CollectTokensFrom(
            "def compute(v: int) -> int !str:\n    return v\n" +
            "def f(x: int) -> int !str:\n    y: int = compute(x)?\n    return y");
        var paramUsageOnLine3 = tokens.Where(t => t.TokenType == TParameter && t.Line == 3).ToList();
        paramUsageOnLine3.Should().Contain(t => t.Length == 1,
            "the 'x' argument inside compute(x)? should still produce a parameter usage token");
    }

    [Fact]
    public void DoubleQuestionMark_EmitsTwoKeywordTokens()
    {
        // "x??" at end of expression -> two early-return tokens (nested QuestionMarkExpression).
        var tokens = CollectTokensFrom(
            "def f() -> int !str:\n    x: int !str = compute()\n    y: int = x??\n    return y\n" +
            "def compute() -> int !str !str:\n    pass");
        var keywords = tokens.Where(t => t.TokenType == TKeyword && t.Length == 1 && t.Line == 2).ToList();
        keywords.Should().HaveCount(2, "'x??' should produce two one-character keyword tokens");
    }

    #endregion

    #region LambdaExpression tokens

    [Fact]
    public void LambdaExpression_EmitsParameterAndTypeTokens()
    {
        // "def main():" on line 1
        // "    f = (x: int, y: str) -> x" on line 2
        // Lambda parameters x, y should produce TParameter tokens.
        // Type annotations int, str should produce TType tokens.
        // Line 2: "    f = (x: int, y: str) -> x"
        //          123456789012345678901234567890
        // 'x' at col 10 (1-based) -> LSP (1, 9)
        // 'int' at col 13 (1-based) -> LSP (1, 12)
        // 'y' at col 18 (1-based) -> LSP (1, 17)
        // 'str' at col 21 (1-based) -> LSP (1, 20)
        var tokens = CollectTokensFrom("def main():\n    f = (x: int, y: str) -> x");
        var paramTokens = tokens.Where(t => t.TokenType == TParameter && t.Line == 1).ToList();
        paramTokens.Should().Contain(t => t.Length == 1 && t.Col == 9,
            "'x' lambda parameter should produce a parameter token");
        paramTokens.Should().Contain(t => t.Length == 1 && t.Col == 17,
            "'y' lambda parameter should produce a parameter token");

        var typeTokens = tokens.Where(t => t.TokenType == TType && t.Line == 1).ToList();
        typeTokens.Should().Contain(t => t.Length == 3 && t.Col == 12,
            "'int' type annotation should produce a type token");
        typeTokens.Should().Contain(t => t.Length == 3 && t.Col == 20,
            "'str' type annotation should produce a type token");
    }

    #endregion

    #region With-item target tokens (#1697)

    [Fact]
    public void WithStatement_IdentifierTarget_GetsParameterToken()
    {
        // Line 0: "def foo(x: int):"
        // Line 1: "    with cm() as x:"
        // Line 2: "        print(x)"
        // The "x" in "as x" (line 1) should produce a TParameter usage-site token.
        //     with cm() as x:
        //     0123456789012345678
        // x at column 17 (0-based)
        var tokens = CollectTokensFrom(
            "def foo(x: int):\n    with cm() as x:\n        print(x)");
        var paramOnWithLine = tokens.Where(t => t.TokenType == TParameter && t.Line == 1).ToList();
        paramOnWithLine.Should().ContainSingle(
            "the with-as identifier target 'x' should produce a parameter usage-site token");
        paramOnWithLine[0].Col.Should().Be(17,
            "'x' target starts at column 18 (1-based) -> 17 (0-based)");
    }

    [Fact]
    public void WithStatement_MemberAccessTarget_GetsParameterTokenForObject()
    {
        // Line 0: "def foo(p: int):"
        // Line 1: "    with cm() as p.x:"
        // Line 2: "        print(p)"
        // After the fix, "p" in "as p.x" (line 1) should produce a TParameter token
        // because CollectExpressionTokens recurses into MemberAccess.Object.
        //     with cm() as p.x:
        //     0123456789012345678
        // p at column 17 (0-based)
        var tokens = CollectTokensFrom(
            "def foo(p: int):\n    with cm() as p.x:\n        print(p)");
        var paramOnWithLine = tokens.Where(t => t.TokenType == TParameter && t.Line == 1).ToList();
        paramOnWithLine.Should().ContainSingle(
            "the with-as member-access target's object 'p' should produce a parameter usage-site token");
        paramOnWithLine[0].Col.Should().Be(17,
            "'p' object starts at column 18 (1-based) -> 17 (0-based)");
    }

    #endregion

    #region Dispatch-totality probes (plan-950124 Phase 2 — SemanticTokensDispatchTotalityTests)

    // Justified-default probes: each absence claim sits next to a positive control on the SAME
    // input, so a collector that emitted nothing at all could not pass.

    [Fact]
    public void PassStatement_YieldsNoToken_WhileSiblingCallDoes()
    {
        var tokens = CollectTokensFrom("def f(x: int) -> None:\n    pass\n    print(x)");
        tokens.Should().NotContain(t => t.Line == 1, "a keyword-only statement produces no server token (client grammar)");
        tokens.Should().Contain(t => t.Line == 2 && t.TokenType == TParameter,
            "positive control: the parameter usage on the next line is tokenized");
    }

    [Fact]
    public void IntegerLiteral_YieldsNoToken_WhileSiblingStringDoes()
    {
        var tokens = CollectTokensFrom("def f() -> None:\n    a = 42\n    b = \"s\"");
        tokens.Should().NotContain(t => t.Line == 1, "a numeric literal is the client grammar's (TNumber is registered but never pushed)");
        tokens.Should().Contain(t => t.Line == 2 && t.TokenType == TString,
            "positive control: the string literal on the next line is tokenized");
    }

    // Misses found by the probe, fixed by delegating arms (no tokens → tokens).

    [Fact]
    public void DeferStatement_BodyIsTokenized_InlineAndBlock()
    {
        var tokens = CollectTokensFrom(
            "def f(msg: str) -> None:\n    defer print(msg)\n    defer:\n        print(msg)\n    print(\"x\")");
        tokens.Should().Contain(t => t.Line == 1 && t.TokenType == TParameter,
            "the inline deferred statement's parameter usage is tokenized");
        tokens.Should().Contain(t => t.Line == 3 && t.TokenType == TParameter,
            "the defer block's parameter usage is tokenized");
    }

    [Fact]
    public void TypeAlias_NameGetsTypeDeclarationToken()
    {
        var tokens = CollectTokensFrom("type Names = list[str]\ndef main() -> None:\n    pass");
        tokens.Should().Contain(t => t.Line == 0 && t.Col == 5 && t.Length == 5 && t.TokenType == TType
            && (t.Modifiers & ModDeclaration) != 0,
            "the alias head is a declared type name like a class head");
    }

    [Fact]
    public void UnionDef_HeadCasesAndBodyGetTokens()
    {
        var tokens = CollectTokensFrom(
            "union Shape:\n    case Circle(r: float)\n    def describe(self) -> str:\n        return \"s\"");
        tokens.Should().Contain(t => t.Line == 0 && t.Col == 6 && t.Length == 5 && t.TokenType == TType,
            "the union head is a type declaration");
        tokens.Should().Contain(t => t.Line == 1 && t.Col == 9 && t.Length == 6 && t.TokenType == TEnumMember,
            "each case is a declared variant");
        tokens.Should().Contain(t => t.Line == 2 && t.TokenType == TFunction,
            "the union body's method is tokenized like a class member");
        tokens.Should().Contain(t => t.Line == 3 && t.TokenType == TString,
            "the method body's literal is tokenized");
    }

    [Fact]
    public void DelegateDef_NameAndParametersGetTokens()
    {
        var tokens = CollectTokensFrom("delegate Cb(v: int) -> None\ndef main() -> None:\n    pass");
        tokens.Should().Contain(t => t.Line == 0 && t.Col == 9 && t.Length == 2 && t.TokenType == TType,
            "the delegate head is a type declaration");
        tokens.Should().Contain(t => t.Line == 0 && t.Col == 12 && t.Length == 1 && t.TokenType == TParameter,
            "its parameter is a declared parameter");
    }

    [Fact]
    public void EventDef_NameGetsPropertyToken()
    {
        var tokens = CollectTokensFrom("delegate Cb(v: int) -> None\nclass Box:\n    event on_change: Cb");
        tokens.Should().Contain(t => t.Line == 2 && t.Col == 10 && t.Length == 9 && t.TokenType == TProperty,
            "an event is a property-like member");
    }

    [Fact]
    public void AwaitExpression_OperandIsTokenized()
    {
        var tokens = CollectTokensFrom("async def f(x: int) -> None:\n    await g(x)");
        tokens.Should().Contain(t => t.Line == 1 && t.TokenType == TParameter,
            "the awaited call's parameter usage is tokenized");
    }

    [Fact]
    public void MatchExpression_ScrutineeAndArmsAreTokenized()
    {
        var tokens = CollectTokensFrom(
            "def f(n: int) -> str:\n    r: str = match n:\n        case 1: \"one\"\n        case _: \"other\"\n    return r");
        tokens.Should().Contain(t => t.Line == 1 && t.TokenType == TParameter,
            "the scrutinee's parameter usage is tokenized");
        tokens.Should().Contain(t => t.Line == 2 && t.TokenType == TString,
            "an arm result literal is tokenized");
        tokens.Should().Contain(t => t.Line == 3 && t.TokenType == TString,
            "every arm result literal is tokenized");
    }

    [Fact]
    public void DictSpreadComprehension_SpreadAndClausesAreTokenized()
    {
        var tokens = CollectTokensFrom(
            "def f(ds: list[dict[str, int]]) -> dict[str, int]:\n    return {**d for d in ds}");
        tokens.Should().Contain(t => t.Line == 1 && t.TokenType == TParameter,
            "the clause iterator's parameter usage is tokenized");
    }

    #endregion
}
