namespace Sharpy.Compiler.Diagnostics;

/// <summary>
/// DiagnosticExplanations partial: Validation diagnostic entries (SPY0400-SPY0499)
/// </summary>
public static partial class DiagnosticExplanations
{
    private static void AddValidationEntries(Dictionary<string, DiagnosticExplanation> dict)
    {
        // ── Validation errors (SPY0400-SPY0499) ────────────────────────

        Add(dict, DiagnosticCodes.Validation.MutableDefault, "Mutable default parameter", "Validation",
            "A default value is a mutable collection (a list, dict, or set literal; a list()/dict()/set() call; " +
            "or a list/dict/set comprehension) at a host that cannot evaluate it per instance. A FUNCTION or " +
            "lambda parameter always reports this: in Python, a mutable default is one object shared across " +
            "every call, and Sharpy refuses that shape outright rather than reproduce the bug. A `@dataclass` or " +
            "`struct` FIELD default of the same shape is instead evaluated fresh per instance in the synthesized " +
            "constructor — it reports this diagnostic only when the field's own type is nullable/Optional, " +
            "where the sentinel that per-instance initialization needs would collide with a caller who " +
            "legitimately passes None for the field.",
            "def append_to(item: int, lst: list[int] = []) -> list[int]:\n    lst.append(item)\n    return lst",
            "For a function/lambda parameter, use None as the default and create the mutable object inside the " +
            "body:\ndef append_to(item: int, lst: Optional[list[int]] = None) -> list[int]:\n    if lst is None:\n" +
            "        lst = []\n    lst.append(item)\n    return lst\n" +
            "For a nullable-typed dataclass/struct field, initialize it in __post_init__ (dataclass) or an " +
            "explicit __init__ (struct) instead of giving it a mutable-collection default.");

        Add(dict, DiagnosticCodes.Validation.NonConstDefault, "Non-constant default parameter value", "Validation",
            "A function parameter has a default value that is not a compile-time constant. Default values must be " +
            "literals, enum members, or references to a 'const' that is itself a compile-time constant. " +
            "The message names the reason: an operator whose lowering is a call ('//', '%', float '**', str '*', " +
            "ordinal str comparison), a const whose initializer is a call, a const of an Optional or nullable type, " +
            "or a plain field rather than a const. The const's declaration host does not matter — a module const, a " +
            "local const, a class or struct field const and a nested-type field const all read the same fact. A " +
            "tuple literal, a user call, Some(...)/Ok(...)/Err(...), or a lambda default also reports this at " +
            "EVERY host, including a `@dataclass`/`struct` field — only the mutable-collection family (a list/" +
            "dict/set literal, a list()/dict()/set() call, or a list/dict/set comprehension) is admitted at a " +
            "dataclass/struct field and refused elsewhere as SPY0400 instead.",
            "x: int = 10\ndef foo(n: int = x):  # x is a variable, not a constant\n    pass",
            "Use a literal, an enum member, or a const whose own initializer is constant:\n" +
            "const LIMIT: int = 10\ndef foo(n: int = LIMIT):\n    pass");

        Add(dict, DiagnosticCodes.Validation.UnsupportedOperator, "Unsupported operator for type", "Validation",
            "An operator was used with types that don't support it. The validation pipeline checks operator compatibility beyond basic type checking.",
            null,
            "Use an operator that is supported for the given types, or implement the corresponding dunder method on your class.");

        Add(dict, DiagnosticCodes.Validation.MissingMainFunction, "Missing main() function", "Validation",
            "The program does not define a main() function. Every Sharpy program must have a main() function as its entry point. " +
            "A backtick-escaped def `main`() does not count: the backticks mean \"this spelling, literally\", so it is an ordinary " +
            "function emitted verbatim as main(), and the diagnostic asks whether you meant main() without backticks.",
            "def helper() -> int:\n    return 42\n# no main function",
            "Add a main function:\ndef main():\n    result: int = helper()\n    print(result)");

        Add(dict, DiagnosticCodes.Validation.InvalidNullCoalesce, "Invalid null-coalescing operator usage", "Validation",
            "The null-coalescing operator (??) was used with a left operand that is not nullable, or with incompatible types.",
            "x: int = 42\ny: int = x ?? 0  # x is never null",
            "Only use ?? with Optional types:\n  x: Optional[int] = get_value()\n  y: int = x ?? 0");

        // ── Validation errors: Property validation (SPY0405-SPY0415; SPY0405/SPY0406 retired into SPY0204) ───

        Add(dict, DiagnosticCodes.Validation.PropertyFieldNameConflict,
            "Property conflicts with field name",
            "Validation",
            "RETIRED (P21g D3, #2360): folded into SPY0204 (duplicate definition). In one type body a name has one "
            + "meaning: a second declaration of a name under ANY pair of member kinds — field, const, method, "
            + "property, event, nested type, alias — is SPY0204 at the LATER declaration, reported by the "
            + "member-declaration seam. No site emits SPY0405 any longer; this explanation is retained only for "
            + "historical lookups. "
            + "A property has the same name as a field in the same class or struct. Properties and fields occupy the same namespace and cannot share names.",
            "class Foo:\n    name: str\n    property get name(self) -> str:\n        return self._name",
            "Rename the field or the property to avoid the conflict.");

        Add(dict, DiagnosticCodes.Validation.PropertyMethodNameConflict,
            "Property conflicts with method name",
            "Validation",
            "RETIRED (P21g D3, #2360): folded into SPY0204 (duplicate definition). In one type body a name has one "
            + "meaning: a second declaration of a name under ANY pair of member kinds — field, const, method, "
            + "property, event, nested type, alias — is SPY0204 at the LATER declaration, reported by the "
            + "member-declaration seam. No site emits SPY0406 any longer; this explanation is retained only for "
            + "historical lookups. "
            + "A property has the same name as a method in the same class or struct. Properties and methods cannot share names because they both generate members on the C# type.",
            "class Foo:\n    property get name(self) -> str:\n        return self._name\n    def name(self) -> str:\n        return self._name",
            "Rename the method or the property to avoid the conflict.");

        Add(dict, DiagnosticCodes.Validation.MixedAutoAndFunctionStyleProperty,
            "Mixed auto-property and function-style property",
            "Validation",
            "The same property name has both auto-property and function-style definitions. A property must be either entirely auto-property or entirely function-style.",
            "class Foo:\n    property name: str\n    property get name(self) -> str:\n        return self._name",
            "Choose one style: either auto-property or function-style with getter/setter bodies.");

        Add(dict, DiagnosticCodes.Validation.InitOnlyFunctionStyleProperty,
            "'property init' used with function-style property",
            "Validation",
            "The 'property init' accessor is only valid for auto-properties. Function-style properties cannot use init-only semantics.",
            "class Foo:\n    property init name(self, value: str):\n        self._name = value",
            "Use 'property set' for function-style setters, or switch to an auto-property with 'property init name: str'.");

        Add(dict, DiagnosticCodes.Validation.AbstractPropertyMustHaveEllipsisBody,
            "@abstract property must have ellipsis body",
            "Validation",
            "A property decorated with @abstract must use '...' (ellipsis) as its body. Abstract properties declare the interface without providing an implementation.",
            "class Shape:\n    @abstract\n    property get area(self) -> float:\n        return 0.0",
            "Use ellipsis for the body:\n    @abstract\n    property get area(self) -> float: ...");

        Add(dict, DiagnosticCodes.Validation.FinalWithAbstractOrVirtual,
            "@final combined with @abstract or @virtual on property",
            "Validation",
            "A property cannot be both @final and @abstract or @virtual. @final prevents overriding, while @abstract/@virtual require it.",
            "class Foo:\n    @final\n    @abstract\n    property get name(self) -> str: ...",
            "Remove either @final or @abstract/@virtual.");

        Add(dict, DiagnosticCodes.Validation.InvalidPropertyOverride,
            "Invalid property override",
            "Validation",
            "A property with @override has no matching virtual or abstract property in the base class, or the types are incompatible. " +
            "Override properties must have a corresponding virtual or abstract property in the base class with a compatible type.",
            "class Base:\n    property get name(self) -> str:\n        return \"base\"\n\nclass Derived(Base):\n    @override\n    property get missing(self) -> str:\n        return \"derived\"",
            "Ensure the base class has a virtual or abstract property with the same name and compatible type.");

        Add(dict, DiagnosticCodes.Validation.FinalWithoutOverride,
            "@final without @override on method",
            "Validation",
            "A method is marked @final but not @override. The @final decorator prevents further overriding, " +
            "but only makes sense on a method that is itself an override of a virtual or abstract base method.",
            "class Base:\n    @virtual\n    def greet(self) -> str:\n        return \"hello\"\n\n" +
            "class Child(Base):\n    @final\n    def greet(self) -> str:  # missing @override\n        return \"hi\"",
            "Add @override before @final:\nclass Child(Base):\n    @override\n    @final\n    def greet(self) -> str:\n        return \"hi\"");

        Add(dict, DiagnosticCodes.Validation.DunderInUserInterface,
            "Dunder method in user-defined interface",
            "Validation",
            "Dunder methods (e.g., __len__, __str__, __eq__) cannot be declared in user-defined interfaces. " +
            "Only standard library interfaces (ISized, IBoolConvertible, etc.) may declare dunder methods. " +
            "User-defined interfaces should declare regular methods instead.",
            "interface IMyProtocol:\n    def __len__(self) -> int:\n        ...",
            "Use a regular method name in your interface:\ninterface IMyProtocol:\n    def get_length(self) -> int:\n        ...");

        Add(dict, DiagnosticCodes.Validation.UnknownDunderMethod,
            "Unknown dunder method",
            "Validation",
            "Only recognized operator and protocol dunder methods are supported. " +
            "Unknown dunder methods like __custom__ are rejected at compile time. " +
            "Recognized operator dunders include __add__, __sub__, __eq__, __ne__, __lt__, __gt__, etc. " +
            "Recognized protocol dunders include __len__, __bool__, __str__, __iter__, __next__, __contains__, __reversed__, etc.",
            "class Foo:\n    def __custom__(self) -> int:\n        return 42",
            "Use a regular method name instead:\nclass Foo:\n    def custom(self) -> int:\n        return 42");

        Add(dict, DiagnosticCodes.Validation.VirtualOnStructMethod,
            "@virtual or @protected on a struct member",
            "Validation",
            "Struct methods cannot be marked @virtual, and no struct member (method, field, property, event, " +
            "nested type) can be marked @protected, because structs are implicitly sealed in C# — they cannot " +
            "be inherited from, so there is no derived type to override or protect for. Both decorators only " +
            "make sense in a class. The _name convention, which means protected in a class, means private in " +
            "a struct.",
            "struct Point:\n    x: int\n    @virtual\n    def __str__(self) -> str:\n        return \"point\"\n    @protected\n    def helper(self) -> int:\n        return 1",
            "Remove @virtual; use @private (or the _name convention) instead of @protected:\nstruct Point:\n    x: int\n    def __str__(self) -> str:\n        return \"point\"\n    def _helper(self) -> int:\n        return 1");

        Add(dict, DiagnosticCodes.Validation.NonExhaustiveMatchExpression, "Non-exhaustive match expression", "Validation",
            "A match expression does not cover all possible values of the scrutinee type. Match expressions must be exhaustive because they produce a value. " +
            "For enums, all members must be covered. For bools, both True and False must be covered. For tagged unions, all cases must be covered. " +
            "A wildcard pattern (_) or binding pattern covers all remaining cases. Guard clauses do not count toward exhaustiveness.",
            "union Option:\n    case Some(value: int)\n    case None_\nx: int = match opt:\n    case Some(v): v  # missing None_ case",
            "Cover all cases or add a wildcard:\nx: int = match opt:\n    case Some(v): v\n    case _: 0");

        Add(dict, DiagnosticCodes.Validation.VarianceNotAllowed, "Variance annotation not allowed here", "Validation",
            "Type parameter variance annotations (in/out) are only allowed on delegate and interface declarations. " +
            "Classes, structs, methods, and functions cannot have variant type parameters because their type parameters " +
            "may appear in both input and output positions.",
            "class Box[out T]:  # error: variance not allowed on class\n    value: T",
            "Remove the variance annotation:\nclass Box[T]:\n    value: T\n\nOr use a delegate or interface instead:\ndelegate Producer[out T]() -> T");

        Add(dict, DiagnosticCodes.Validation.CovariantInContravariantPosition, "Covariant type parameter in contravariant position", "Validation",
            "A type parameter declared as covariant (out) appears in a contravariant position (e.g., as a parameter type). " +
            "Covariant type parameters can only appear in output positions such as return types. The same code reports " +
            "an INVARIANT position: the type-argument slot of a generic that declares no variance there, such as " +
            "'list[T]' or 'set[T]', admits neither direction, so 'out T' is illegal inside it even in a return type.",
            "delegate BadHandler[out T](value: T) -> None  # error: T is covariant but used as parameter\n\n" +
            "interface ICovariant[out T]:  # error: list[T] is invariant in T\n    def get_list(self) -> list[T]",
            "Change the variance to 'in' or remove it:\ndelegate Handler[in T](value: T) -> None\n\n" +
            "For an invariant position, return a covariant interface instead:\ninterface ICovariant[out T]:\n    def get_list(self) -> IEnumerable[T]");

        Add(dict, DiagnosticCodes.Validation.ContravariantInCovariantPosition, "Contravariant type parameter in covariant position", "Validation",
            "A type parameter declared as contravariant (in) appears in a covariant position (e.g., as a return type). " +
            "Contravariant type parameters can only appear in input positions such as parameter types. The same code " +
            "reports an INVARIANT position: the type-argument slot of a generic that declares no variance there, such " +
            "as 'list[T]' or 'set[T]', admits neither direction, so 'in T' is illegal inside it even in a parameter type.",
            "delegate BadProducer[in T]() -> T  # error: T is contravariant but used as return type\n\n" +
            "interface IContravariant[in T]:  # error: list[T] is invariant in T\n    def consume(self, xs: list[T]) -> None",
            "Change the variance to 'out' or remove it:\ndelegate Producer[out T]() -> T\n\n" +
            "For an invariant position, take the values one at a time:\ninterface IContravariant[in T]:\n    def consume(self, value: T) -> None");


        // ── Event validation (SPY0420-SPY0423) ───────────────────────────

        Add(dict, DiagnosticCodes.Validation.UnpairedEventAccessor, "Unpaired event accessor", "Validation",
            "An event declaration has a function-style accessor (add/remove) without both accessors. Auto-events (without parentheses) generate both add and remove automatically. Function-style events with custom logic must define both.",
            "event add on_click(self, handler: EventHandler):  # error: missing remove accessor\n    pass",
            "Add the missing accessor or use auto-event syntax:\nevent add on_click(self, handler: EventHandler):\n    pass\nevent remove on_click(self, handler: EventHandler):\n    pass");

        Add(dict, DiagnosticCodes.Validation.EventFieldNameConflict, "Event conflicts with field name", "Validation",
            "RETIRED (P21g D3, #2360): folded into SPY0204 (duplicate definition). In one type body a name has one "
            + "meaning: a second declaration of a name under ANY pair of member kinds — field, const, method, "
            + "property, event, nested type, alias — is SPY0204 at the LATER declaration, reported by the "
            + "member-declaration seam. No site emits SPY0421 any longer; this explanation is retained only for "
            + "historical lookups. "
            + "An event has the same name as a field in the same class or struct. Events and fields occupy the same namespace and cannot share names.",
            "class Button:\n    on_click: str  # field\n    event on_click: EventHandler  # error: conflicts with field",
            "Rename either the field or the event to avoid the conflict.");

        Add(dict, DiagnosticCodes.Validation.EventMethodNameConflict, "Event conflicts with method name", "Validation",
            "RETIRED (P21g D3, #2360): folded into SPY0204 (duplicate definition). In one type body a name has one "
            + "meaning: a second declaration of a name under ANY pair of member kinds — field, const, method, "
            + "property, event, nested type, alias — is SPY0204 at the LATER declaration, reported by the "
            + "member-declaration seam. No site emits SPY0422 any longer; this explanation is retained only for "
            + "historical lookups. "
            + "An event has the same name as a method in the same class or struct. Events and methods occupy the same namespace and cannot share names.",
            "class Button:\n    def on_click(self) -> None: pass  # method\n    event on_click: EventHandler  # error: conflicts with method",
            "Rename either the method or the event to avoid the conflict.");

        Add(dict, DiagnosticCodes.Validation.AbstractEventWithBody, "Abstract event must not have a body", "Validation",
            "An abstract event has a function-style accessor with a body. Abstract events define only the signature and cannot provide an implementation.",
            "abstract event on_click(self, handler: EventHandler):  # error: abstract events cannot have implementation\n    pass",
            "Remove the body or remove the abstract keyword:\nabstract event on_click(self, handler: EventHandler)  # no body\n\nOr:\nevent add on_click(self, handler: EventHandler):\n    pass");

        // ── Decorator argument validation (SPY0425) ─────────────────────

        Add(dict, DiagnosticCodes.Validation.NonConstantDecoratorArgument, "Decorator argument must be a compile-time constant", "Validation",
            "Custom decorator arguments must be compile-time constant expressions because they map to C# attribute " +
            "arguments. Allowed: string, int, float, bool literals, None, enum member access (e.g., MyEnum.value), " +
            "type(X), a reference to a 'const' that is itself a compile-time constant, and folds or conditionals over " +
            "those — the same list a parameter default reads, decided by the same fact. The message names the reason " +
            "a const was refused. An attribute argument is not type-checked, so operators whose lowering depends on " +
            "operand types ('*' on str, '//', '%', '**', ordering comparisons) are refused here even over literals.",
            "const NAME: str = \"x\".upper()  # initializer is a call\n@custom(NAME)  # error\ndef foo():\n    pass",
            "Reference a const whose own initializer is constant:\nconst NAME: str = \"X\"\n@custom(NAME)\ndef foo():\n    pass");

        Add(dict, DiagnosticCodes.Validation.InitPropertyNotAssigned, "Init property not assigned in constructor", "Validation",
            "A 'property init' field without a default value must be assigned in every constructor (__init__). Init properties are set-once, so they must be initialized during construction.",
            "class Config:\n    property init port: int\n\n    def __init__(self):\n        pass  # error: 'port' not assigned",
            "Assign the init property in the constructor:\ndef __init__(self):\n    self.port = 8080");

        // ── Validation warnings (SPY0450-SPY0499) ──────────────────────

        Add(dict, DiagnosticCodes.Validation.UnreachableCodeWarning, "Unreachable code detected", "Validation",
            "Code after a return, raise, break, or continue statement can never be executed. This usually indicates dead code that should be removed.",
            "def foo() -> int:\n    return 1\n    x: int = 2  # unreachable",
            "Remove the unreachable code:\ndef foo() -> int:\n    return 1");

        Add(dict, DiagnosticCodes.Validation.UnusedVariable, "Unused variable", "Validation",
            "A local variable is assigned a value but never read. This often indicates a typo in a variable name or leftover debugging code.",
            "def foo():\n    x: int = 42  # x is never used\n    print(\"hello\")",
            "Remove the unused variable, or prefix it with underscore if intentionally unused:\ndef foo():\n    _x: int = 42  # intentionally unused\n    print(\"hello\")");

        Add(dict, DiagnosticCodes.Validation.UnusedImport, "Unused import", "Validation",
            "An imported name is never referenced in the module. Unused imports clutter the code and slow down compilation.",
            "from math import sqrt, pi  # pi is never used\ndef main():\n    print(sqrt(4))",
            "Remove the unused import:\nfrom math import sqrt\ndef main():\n    print(sqrt(4))");

        Add(dict, DiagnosticCodes.Validation.NamingConventionWarning,
            "Naming Convention Warning",
            "Naming",
            "Identifier contains consecutive underscores which may cause name collision after name mangling. " +
            "For example, 'foo__bar' and 'foo_bar' would both mangle to the same C# name.",
            "x: int = 1\nfoo__bar: int = 2  # warning: consecutive underscores",
            "Rename the identifier or use backtick escaping: `foo__bar`");

        Add(dict, DiagnosticCodes.Validation.EqWithoutObjectOverload,
            "__eq__ without object overload",
            "Validation",
            "A class defines '__eq__' but none of its overloads has parameter type 'object'. " +
            "Without '__eq__(self, other: object)', collections like set and dict will use reference equality " +
            "instead of value equality for instances of this class.",
            "class Point:\n    x: int\n    def __eq__(self, other: Point) -> bool:\n        return self.x == other.x",
            "Add an '__eq__(self, other: object)' overload, or if reference equality for collections is intended, suppress the warning.");

        Add(dict, DiagnosticCodes.Validation.EqObjectWithoutHash,
            "__eq__(object) without __hash__",
            "Validation",
            "A class defines '__eq__(self, other: object)' but not '__hash__'. " +
            "The .NET equality contract requires that if Equals is overridden, GetHashCode must also be overridden. " +
            "Without both, the type will behave incorrectly in hash-based collections (set, dict).",
            "class Foo:\n    x: int\n    def __eq__(self, other: object) -> bool:\n        return False",
            "Add a '__hash__(self) -> int' method:\nclass Foo:\n    x: int\n    def __eq__(self, other: object) -> bool:\n        return False\n    def __hash__(self) -> int:\n        return self.x");

        Add(dict, DiagnosticCodes.Validation.HashWithoutEqObject,
            "__hash__ without __eq__(object)",
            "Validation",
            "A class defines '__hash__' but not '__eq__(self, other: object)'. " +
            "The .NET equality contract requires that if GetHashCode is overridden, Equals must also be overridden. " +
            "Without both, the type will behave incorrectly in hash-based collections (set, dict).",
            "class Foo:\n    x: int\n    def __hash__(self) -> int:\n        return self.x",
            "Add an '__eq__(self, other: object) -> bool' method:\nclass Foo:\n    x: int\n    def __eq__(self, other: object) -> bool:\n        return False\n    def __hash__(self) -> int:\n        return self.x");

#pragma warning disable CS0618
        Add(dict, DiagnosticCodes.Validation.AliasedCollectionAugmentedAssignmentHint,
            "Retired: augmented assignment on a collection now mutates in place",
            "Validation",
            "This diagnostic is no longer emitted. It was a transition hint from the period when " +
            "`xs += [1]` / `s |= {3}` / `d |= other` rebound the target instead of mutating it, so a " +
            "second binding kept the old value. Since `inplace_augassign` graduated (#1614) augmented " +
            "assignment on a list, set or dict lowers to the in-place mutator (`extend`, `update`, " +
            "`difference_update`, ...) on every target framework, matching CPython's `__iadd__`-family " +
            "semantics, and every alias observes the change.",
            "xs: list[int] = [1, 2]\nt: list[int] = xs\nxs += [3]\nprint(t)   # [1, 2, 3] — t sees the mutation",
            "No action needed; the code is retired and never reported.");

        Add(dict, DiagnosticCodes.Validation.UnsupportedDunderReversed,
            "__reversed__ now fully supported via generators",
            "Validation",
            "This diagnostic is no longer emitted. The '__reversed__' dunder method is fully supported " +
            "using generator functions with 'yield'. Define '__reversed__' as a generator that yields " +
            "elements in reverse order, and the compiler will generate a 'GetReverseEnumerator()' method " +
            "returning 'IEnumerator<T>' to satisfy 'IReverseEnumerable<T>'.",
            "class Countdown:\n    start: int\n    def __init__(self, start: int):\n        self.start = start\n    def __reversed__(self) -> int:\n        i = self.start\n        while i > 0:\n            yield i\n            i = i - 1",
            "Use 'yield' in '__reversed__' to produce elements in reverse order.");
#pragma warning restore CS0618

        Add(dict, DiagnosticCodes.Validation.VirtualOnObjectOverride,
            "@virtual is redundant on Object override method",
            "Validation",
            "The @virtual decorator is redundant on __str__, __hash__, and __eq__(self, other: object) because " +
            "these always generate 'override' for the corresponding Object methods (ToString, GetHashCode, Equals). " +
            "The @virtual decorator will be ignored.",
            "class Foo:\n    @virtual\n    def __str__(self) -> str:\n        return \"foo\"",
            "Remove the @virtual decorator — the method is already an override:\nclass Foo:\n    def __str__(self) -> str:\n        return \"foo\"");

        Add(dict, DiagnosticCodes.Validation.StaticFieldViaInstance,
            "Static field accessed via instance",
            "Validation",
            "A static field (marked with @static) is being accessed via 'self' instead of the class name. " +
            "While this works, it is misleading because static fields are shared across all instances. " +
            "Prefer accessing them via the class name for clarity.",
            "class Counter:\n    @static\n    count: int = 0\n    def get(self) -> int:\n        return self.count  # warning: static field via instance",
            "Access the field via the class name:\nclass Counter:\n    @static\n    count: int = 0\n    def get(self) -> int:\n        return Counter.count");

        // ── Validation errors: Question mark operator (SPY0460-SPY0462) ──

        Add(dict, DiagnosticCodes.Validation.QuestionMarkNotResultOrOptional,
            "'?' operator requires Result or Optional type",
            "Validation",
            "The postfix '?' (early-return) operator can only be applied to expressions of type Result[T, E] or Optional[T]. " +
            "It unwraps the success value and returns early with the error/None if the expression is an error or absent.",
            "def process(x: int) -> int !str:\n    val: int = x?  # error: int is not Result or Optional",
            "Apply '?' only to Result or Optional values:\ndef process() -> int !str:\n    val: int = get_value()?  # OK if get_value() returns Result");

        Add(dict, DiagnosticCodes.Validation.QuestionMarkIncompatibleReturn,
            "'?' operator incompatible with function return type",
            "Validation",
            "The postfix '?' operator requires the enclosing function's return type to be compatible. " +
            "If '?' is used on a Result[T, E], the function must return Result[U, E] (or a supertype of E). " +
            "If '?' is used on an Optional[T], the function must return Optional[U].",
            "def process() -> int?:\n    val: int = get_result()?  # error: can't use ? on Result in Optional-returning function",
            "Match the function return type:\ndef process() -> int !str:\n    val: int = get_result()?  # OK: both are Result types");

        Add(dict, DiagnosticCodes.Validation.QuestionMarkOutsideFunction,
            "'?' operator used outside a function",
            "Validation",
            "The postfix '?' (early-return) operator can only be used inside a function body. " +
            "It causes an early return, which requires an enclosing function to return from.",
            "x: int = get_value()?  # error: not inside a function",
            "Use '?' inside a function:\ndef process() -> int !str:\n    val: int = get_value()?");

        // ── Validation warnings: Exhaustiveness (SPY0463) ─────────────

        Add(dict, DiagnosticCodes.Validation.NonExhaustiveMatch, "Non-exhaustive match statement", "Validation",
            "A match statement does not cover all possible values of the scrutinee type. " +
            "For enums, all members should be covered. For bools, both True and False should be covered. For tagged unions, all cases should be covered. " +
            "A wildcard pattern (_) or binding pattern covers all remaining cases. Guard clauses do not count toward exhaustiveness.",
            "union Shape:\n    case Circle(r: float)\n    case Square(s: float)\nmatch shape:\n    case Circle(r):  # missing Square case\n        print(r)",
            "Cover all cases or add a wildcard:\nmatch shape:\n    case Circle(r):\n        print(r)\n    case _:\n        pass");

        // ── Validation errors: Dunder invocation rules (SPY0427-SPY0429)

        Add(dict, DiagnosticCodes.Validation.DunderDirectInvocation,
            "Direct dunder method invocation",
            "Validation",
            "Dunder methods (double-underscore methods like __eq__, __str__, __len__) cannot be called directly from user code. " +
            "They define how a type behaves with operators and built-in functions, but users should invoke that behavior " +
            "through operators (==, +, <) or built-in functions (str(), len()), not by calling dunders directly. " +
            "Dunder-to-dunder calls on self or super() are allowed only inside another dunder method body.",
            "class Foo:\n    value: int\n    def compare(self, other: Foo) -> bool:\n        return self.__eq__(other)  # error: direct dunder call",
            "Use the corresponding operator or built-in function:\nclass Foo:\n    value: int\n    def compare(self, other: Foo) -> bool:\n        return self == other  # use == operator");

        Add(dict, DiagnosticCodes.Validation.DunderWrongReceiver,
            "Dunder call on wrong receiver",
            "Validation",
            "Inside a dunder method, dunder calls are only allowed on 'self' (for cross-dunder synthesis) or 'super()' " +
            "(for calling the base class implementation). Calling a dunder on any other object is not allowed — " +
            "use the corresponding operator or built-in function instead.",
            "class Foo:\n    def __eq__(self, other: object) -> bool:\n        return other.__eq__(self)  # error: receiver is not self or super()",
            "Use the corresponding operator:\nclass Foo:\n    def __eq__(self, other: object) -> bool:\n        return other == self  # use == operator");

        Add(dict, DiagnosticCodes.Validation.DunderCapture,
            "Captured dunder method reference",
            "Validation",
            "Dunder method references cannot be captured (assigned to variables, passed as arguments, etc.). " +
            "Dunder methods must be called immediately as part of a function call expression. " +
            "This restriction ensures that dunder dispatch is always static and verifiable at compile time.",
            "class Foo:\n    def __str__(self) -> str:\n        f = self.__eq__  # error: captured dunder reference\n        return \"Foo\"",
            "Call the dunder method immediately instead of capturing it:\nclass Foo:\n    def __str__(self) -> str:\n        result: bool = self.__eq__(other)  # OK: immediate call\n        return \"Foo\"");

        // ── Validation errors: Access modifier decorators (SPY0430-SPY0431)

        Add(dict, DiagnosticCodes.Validation.ConflictingAccessModifiers,
            "Conflicting access modifier decorators",
            "Validation",
            "A definition has multiple conflicting access modifier decorators (e.g., @private and @protected). " +
            "Only one access modifier decorator is allowed per definition.",
            "class Foo:\n    @private\n    @protected\n    def method(self) -> None:\n        ...",
            "Use only one access modifier decorator:\nclass Foo:\n    @private\n    def method(self) -> None:\n        ...");

        Add(dict, DiagnosticCodes.Validation.AccessModifierOnDunder,
            "Access modifier on dunder method",
            "Validation",
            "An access modifier decorator (@private, @protected, @internal) was applied to a dunder method. " +
            "Dunder methods are protocol methods with well-defined semantics and should not have their access level changed.",
            "class Foo:\n    @private\n    def __init__(self) -> None:\n        ...",
            "Remove the access modifier decorator from the dunder method:\nclass Foo:\n    def __init__(self) -> None:\n        ...");

        // ── Validation errors: Unsupported Python constructs (SPY0432) ──

        Add(dict, DiagnosticCodes.Validation.NamedtupleNotSupported,
            "collections.namedtuple is not supported",
            "Validation",
            "Sharpy does not support collections.namedtuple. Use native named tuples " +
            "(type aliases with named fields) or @dataclass for data-holding classes instead.",
            "from collections import namedtuple\nPoint = namedtuple(\"Point\", [\"x\", \"y\"])",
            "Use native named tuples:\ntype Point = tuple[x: float, y: float]\n\n" +
            "Or use @dataclass:\n@dataclass\nclass Point:\n    x: float\n    y: float");

        // ── Validation errors: Late-bound defaults (SPY0433-SPY0434) ────

        Add(dict, DiagnosticCodes.Validation.LateBoundSelfReference,
            "Late-bound default references its own parameter",
            "Validation",
            "A late-bound default expression (=>) references the parameter it is the default for. " +
            "This would be a circular evaluation and is not allowed.",
            "def f(x: int => x) -> int: ...",
            "Remove the self-reference or use a different expression:\n" +
            "def f(x: int => 0) -> int: ...");

        Add(dict, DiagnosticCodes.Validation.LateBoundForwardReference,
            "Late-bound default references a later parameter",
            "Validation",
            "A late-bound default expression (=>) references a parameter that is declared after it. " +
            "Late-bound defaults may only reference parameters that appear before them in the parameter list.",
            "def f(x: int => y, y: int = 0) -> int: ...",
            "Reorder parameters so that referenced parameters come first:\n" +
            "def f(y: int = 0, x: int => y) -> int: ...");

        // ── Validation errors: Struct field ordering (SPY0435) ─────────

        Add(dict, DiagnosticCodes.Validation.StructFieldOrdering,
            "Non-default struct field follows a field with a default value",
            "Validation",
            "In a struct definition, fields without default values must be declared before fields " +
            "with default values. This ensures the auto-generated constructor has required parameters " +
            "before optional ones, which is required by C#.",
            "struct Bad:\n    x: int = 0\n    y: int  # error: no default after default",
            "Move fields without defaults before fields with defaults:\n" +
            "struct Good:\n    y: int\n    x: int = 0");

        // ── Validation errors: Conversion operators (SPY0436-SPY0439) ────

        Add(dict, DiagnosticCodes.Validation.ConversionOperatorNotStatic,
            "Conversion operator must be @static",
            "Validation",
            "Conversion operators (__implicit__ and __explicit__) must be declared as @static methods with no 'self' parameter.",
            "def __implicit__(self, val: int) -> MyType: ...",
            "Add @static and remove self:\n@static\ndef __implicit__(val: int) -> MyType: ...");

        Add(dict, DiagnosticCodes.Validation.ConversionOperatorParamCount,
            "Conversion operator must have exactly 1 parameter",
            "Validation",
            "Conversion operators must have exactly one parameter (the source value to convert).",
            "@static\ndef __implicit__(a: int, b: int) -> MyType: ...",
            "Use exactly one parameter:\n@static\ndef __implicit__(val: int) -> MyType: ...");

        Add(dict, DiagnosticCodes.Validation.ConversionOperatorNoEnclosingType,
            "At least one type must be the enclosing type",
            "Validation",
            "In a conversion operator, either the parameter type or the return type must be the enclosing class/struct type.",
            "class Foo:\n    @static\n    def __implicit__(val: int) -> str: ...",
            "Ensure one of the types is the enclosing type:\nclass Foo:\n    @static\n    def __implicit__(val: int) -> Foo: ...");

        Add(dict, DiagnosticCodes.Validation.ConversionOperatorDuplicate,
            "Cannot define both implicit and explicit for the same type pair",
            "Validation",
            "A class cannot define both __implicit__ and __explicit__ conversion operators for the same source and target type pair.",
            "@static\ndef __implicit__(val: int) -> Foo: ...\n@static\ndef __explicit__(val: int) -> Foo: ...",
            "Choose either __implicit__ or __explicit__ for each type pair.");

        // ── Validation errors: @final field restrictions (SPY0440-SPY0441) ──

        Add(dict, DiagnosticCodes.Validation.FinalFieldAssignmentOutsideConstructor,
            "Cannot assign to @final field outside of constructor",
            "Validation",
            "A field declared with @final can only be assigned inside the declaring type's __init__ constructor. " +
            "Subsequent assignments in other methods (or in a derived class's __init__) are forbidden. " +
            "@final fields emit as C# readonly.",
            "class Point:\n    @final\n    x: int\n\n    def __init__(self, x: int):\n        self.x = x\n\n    def reset(self):\n        self.x = 0  # SPY0440 error",
            "Either remove @final from the field, or move the assignment into __init__ of the declaring class.");

        Add(dict, DiagnosticCodes.Validation.FinalOnLocalVariable,
            "@final is not valid on a local variable",
            "Validation",
            "The @final decorator may only be applied to class or struct fields. " +
            "Local variables and parameters cannot be marked @final.",
            "def foo():\n    @final\n    x: int = 1  # SPY0441 error",
            "Remove the @final decorator. Use a plain local variable, or move the value to a @final field on a type.");

        // ── Validation errors: lru_cache / cache decorators (SPY0442-SPY0443) ──

        Add(dict, DiagnosticCodes.Validation.LruCacheInvalidMaxSize,
            "Invalid maxsize argument for @lru_cache",
            "Validation",
            "The @lru_cache decorator's 'maxsize' argument must be an integer literal or None. " +
            "Non-literal expressions, negative values, and non-integer types are not supported.",
            "@lru_cache(maxsize=\"big\")\ndef f(x: int) -> int: ...",
            "Use an integer literal or None:\n@lru_cache(maxsize=128)\ndef f(x: int) -> int: ...");

        Add(dict, DiagnosticCodes.Validation.LruCacheOnNonFunction,
            "@lru_cache can only be applied to functions and methods",
            "Validation",
            "The @lru_cache and @cache decorators are only valid on function and method definitions. " +
            "They cannot be applied to classes, fields, or other declarations.",
            "@lru_cache\nclass Foo: ...",
            "Apply @lru_cache to a function instead:\n@lru_cache\ndef compute(x: int) -> int: ...");

        // ── Validation errors: Unknown decorator (SPY0444) ──

        Add(dict, DiagnosticCodes.Validation.UnknownDecorator,
            "Unknown decorator — use @[...] for C# attributes",
            "Validation",
            "The decorator name is not a recognized Sharpy keyword. To apply a .NET attribute, " +
            "use the @[AttributeName] bracket syntax instead of @attribute_name.",
            "@serializable\nclass Config: ...",
            "Use bracket attribute syntax:\n@[Serializable]\nclass Config: ...");

        // ── Source generator validation (SPY0445-SPY0447) ──────────────

        Add(dict, DiagnosticCodes.Validation.InvalidGeneratorSignature,
            "Invalid 'generate' method signature on source generator",
            "Validation",
            "A class that extends SourceGenerator must declare exactly one method named 'generate' " +
            "with the signature '(self, context: GeneratorContext) -> GeneratorOutput'. The generator " +
            "engine invokes this method at compile time and expects the exact shape.",
            "class MyGen(SourceGenerator):\n    @override\n    def generate(self) -> GeneratorOutput: ...   # missing context param",
            "Declare 'generate' with the full signature:\n" +
            "class MyGen(SourceGenerator):\n    @override\n    def generate(self, context: GeneratorContext) -> GeneratorOutput:\n        return GeneratorOutput(\"\")");

        Add(dict, DiagnosticCodes.Validation.AbstractGenerator,
            "Source generator class cannot be abstract",
            "Validation",
            "Source generator classes are instantiated by the compiler at compile time, so they must be " +
            "concrete. An @abstract class cannot be invoked as a generator.",
            "@abstract\nclass MyGen(SourceGenerator):\n    @override\n    def generate(self, context: GeneratorContext) -> GeneratorOutput: ...",
            "Remove the @abstract decorator, or move the abstract logic to a regular base class and have " +
            "the generator extend it concretely.");

        Add(dict, DiagnosticCodes.Validation.GeneratorOnInvalidTarget,
            "Source generator decorator applied to an invalid target",
            "Validation",
            "Bracket attributes that resolve to a source generator may only be applied to class, function, " +
            "or struct declarations. Other declarations (variables, properties, events, etc.) cannot be " +
            "generator targets.",
            "@[GenerateEquals]\nx: int = 0   # SPY0447 — generator on a variable declaration",
            "Apply the generator attribute to a class, function, or struct declaration instead.");

        // ── @test decorator validation (SPY0448-SPY0449) ──────────────

        Add(dict, DiagnosticCodes.Validation.TestDecoratorInvalidTarget,
            "@test decorator applied to invalid target",
            "Validation",
            "The @test decorator is only valid on function and method declarations. " +
            "It cannot be applied to classes, structs, interfaces, enums, properties, events, or dunder methods.",
            "@test\nclass MyClass:\n    pass  # SPY0448 — @test on a class",
            "Move @test to a function or method declaration.");

        Add(dict, DiagnosticCodes.Validation.TestDecoratorInvalidCombination,
            "@test combined with incompatible decorator",
            "Validation",
            "The @test decorator cannot be combined with @abstract, @virtual, or @static. " +
            "Test methods must be concrete instance methods so xUnit can discover and run them.",
            "@test\n@static\ndef test_something():\n    pass  # SPY0449",
            "Remove the incompatible decorator. Test functions should be regular (non-static, non-abstract) methods.");

        // ── @test decorator argument validation (SPY0469) ──────────────

        Add(dict, DiagnosticCodes.Validation.TestDecoratorInvalidArgument,
            "@test decorator has invalid argument",
            "Validation",
            "The @test decorator accepts at most one positional string argument (the test description). " +
            "Non-string arguments and keyword arguments are not supported.",
            "@test(42)\ndef test_something():\n    pass  # SPY0469 — argument must be a string",
            "Use a string literal: @test(\"my test description\") or omit the argument: @test");

        // ── Validation warnings: Deprecation (SPY0464) ─────────────────

        Add(dict, DiagnosticCodes.Validation.DeprecatedBodylessSyntax,
            "Deprecated body-less abstract method syntax",
            "Validation",
            "An abstract method uses the deprecated body-less syntax (no body at all). " +
            "The preferred syntax uses '...' (ellipsis) as the method body to indicate an abstract method.",
            "@abstract\nclass Shape:\n    def area(self) -> float  # deprecated: no body",
            "Use ellipsis as the body:\n@abstract\nclass Shape:\n    def area(self) -> float: ...");

        // ── Validation warnings: Identity operator (SPY0465) ──────────────

        Add(dict, DiagnosticCodes.Validation.IsWithValueTypes,
            "Identity operator used with value types",
            "Validation",
            "The 'is' operator (identity/reference equality) is used with a value type. " +
            "Value types are compared by value, not by reference, so 'is' may not behave as expected. " +
            "Use '==' for value comparison instead. An enum operand is exempt: enum members are " +
            "singletons, so 'is' on an enum compares the members by value and never draws this warning.",
            "x: int = 42\nif x is 42: ...",
            "Use '==' instead of 'is' for value types:\nif x == 42: ...");
        // ── Validation warnings: Deprecated usage (SPY0466) ──────────────

        Add(dict, DiagnosticCodes.Validation.DeprecatedUsage,
            "Usage of deprecated symbol",
            "Validation",
            "A function, method, class, or property marked with @deprecated is being used. " +
            "The deprecation message explains why and what to use instead.",
            "@deprecated(\"Use bar() instead\")\ndef foo(): ...\n\nfoo()  # SPY0466 warning",
            "Follow the deprecation message and migrate to the suggested alternative.");

        // ── Validation warnings: Readonly property assignment (SPY0467) ────

        Add(dict, DiagnosticCodes.Validation.ReadonlyPropertyAssignment,
            "Assignment to readonly property",
            "Validation",
            "A property marked with @readonly cannot be assigned to after construction. " +
            "@readonly properties can only be set in __init__.",
            "@readonly\nproperty name: str\n\ndef change(self):\n    self.name = \"new\"  # SPY0467 error",
            "Remove the assignment or change the property to not be @readonly.");

        // ── Validation warnings: Constant pattern shadow (SPY0468) ─────

        Add(dict, DiagnosticCodes.Validation.ConstantPatternShadow,
            "Pattern capture shadows constant",
            "Validation",
            "A capture variable in a match pattern has the same name as a module-level constant. " +
            "The identifier is treated as a constant pattern (matching its value), not a capture binding. " +
            "Use a different name if you intended to capture the matched value.",
            "MAX: Final[int] = 100\nmatch x:\n    case MAX:  # matches value 100, does NOT capture into MAX",
            "Rename the capture variable to avoid ambiguity with the constant.");

        // ── Validation transition hints (SPY0470-SPY0479) ──────────────
        // Hint-severity advisories about behavioral differences from Python/C#.
        // Suppressible like warnings, but never promoted to errors under -Werror.

        Add(dict, DiagnosticCodes.Validation.Utf16StringLengthHint,
            "len(str) returns UTF-16 code units, not Unicode code points",
            "Validation",
            "In Sharpy, len(s) on a string returns the number of UTF-16 code units (matching .NET's String.Length), " +
            "not the number of Unicode code points (as Python does). Strings outside the BMP (e.g., emoji, " +
            "supplementary plane characters) are encoded as surrogate pairs and count as 2 code units. This is a " +
            "deliberate Axiom 1 (.NET first) decision; helper methods in the str module provide code-point counts.",
            "len(\"\\U0001F600\")  # Sharpy: 2 (UTF-16 surrogate pair); Python: 1 (1 code point)",
            "If you need Unicode code-point counts, use the explicit helper (e.g., str.code_point_count(s)).");

        Add(dict, DiagnosticCodes.Validation.StructValueSemanticsHint,
            "Struct assignment copies the value (value semantics)",
            "Validation",
            "Sharpy structs follow .NET value semantics: assigning a struct or passing it to a function copies the " +
            "entire value, so mutations on the copy do not affect the original. This differs from Python (where " +
            "everything is a reference) and from Sharpy classes. Mark a parameter as `ref` (or use a class) if you " +
            "want shared mutation.",
            "@struct\nclass Point:\n    x: int = 0\n\np = Point()\nq = p          # copy — q.x = 5 won't change p.x\nq.x = 5",
            "Use `ref` parameters for in-place mutation, or model the type as a class if reference semantics are required.");

        Add(dict, DiagnosticCodes.Validation.HomogeneousVariadicHint,
            "Variadic parameters in Sharpy are homogeneous and statically typed",
            "Validation",
            "Sharpy's `*args` declares a typed, homogeneous list (`list[T]`), not Python's heterogeneous tuple of " +
            "`Any`. Every argument forwarded through `*args` must satisfy the declared element type. This enforces " +
            "Axiom 3 (type safety) — there is no `Any` escape hatch.",
            "def log(*args: int) -> None: ...\nlog(1, 2, \"three\")  # SPY0220 — \"three\" violates int element type",
            "Annotate the variadic with the broadest concrete type your callers need (e.g., `*args: object`), or define overloads.");

        Add(dict, DiagnosticCodes.Validation.NoClassmethodHint,
            "@classmethod is not supported — use @staticmethod or a factory",
            "Validation",
            "Sharpy intentionally omits Python's @classmethod decorator. .NET's type system does not pass the class " +
            "object as a first parameter, and the feature would require a runtime indirection that conflicts with " +
            "Axiom 1. Use @staticmethod for type-independent helpers, or define a regular factory method.",
            "@classmethod\ndef from_string(cls, s: str) -> Self: ...   # not supported",
            "Use @staticmethod and reference the type by name, or use a factory function on the module.");

        // SPY0474 is RETIRED (#998). It was a transition hint emitted when async comprehensions
        // were unsupported; they are now supported, so the diagnostic is no longer emitted. The
        // code constant is kept reserved (see DiagnosticCodes.cs) so the number is never reused,
        // and a retired-worded explanation is retained so `explain SPY0474` stays helpful and the
        // "every code has an explanation" invariant holds.
        Add(dict, DiagnosticCodes.Validation.NoAsyncComprehensionHint,
            "Async comprehensions are supported (SPY0474 retired)",
            "Validation",
            "SPY0474 was a transition hint emitted while async comprehensions were unsupported. " +
            "As of #998, Sharpy supports async comprehensions — `async for` clauses and `await` " +
            "expressions inside list/set/dict comprehensions — when used inside `async def` " +
            "functions, so this diagnostic is no longer emitted. The code is retained as a " +
            "retired, reserved number and is never reused.",
            "results = [x async for x in stream()]   # now supported inside 'async def'",
            "No action needed — async comprehensions are supported inside 'async def' functions.");

        Add(dict, DiagnosticCodes.Validation.SingleIsinstanceTypeHint,
            "isinstance() takes exactly one type argument (retired — see SPY0344)",
            "Validation",
            "This hint was retired when isinstance's second argument became a type position (#1532). "
            + "`(A, B)` now denotes `tuple[A, B]` and is classified as a structural tuple type test. "
            + "Non-type expressions in the second argument draw SPY0344. The code is retained as a "
            + "retired, reserved number and is never reused.",
            "if isinstance(x, (int, str)):  # now tests tuple[int, str]\n    ...",
            "For an any-of check: `if isinstance(x, int) or isinstance(x, str): ...`");

        Add(dict, DiagnosticCodes.Validation.NegativeTupleIndexHint,
            "Negative tuple indices are rejected at compile time",
            "Validation",
            "Tuples in Sharpy have a fixed, statically known length, so negative indexing (Python's t[-1] for the " +
            "last element) is rejected at compile time as SPY0259 — you should use the positive index of the " +
            "corresponding element. This is a transition hint that explains the diagnostic for Python users.",
            "t = (1, 2, 3)\nlast = t[-1]  # SPY0259 — use t[2] instead",
            "Use the explicit positive index, or convert to a list if dynamic indexing is needed.");

        Add(dict, DiagnosticCodes.Validation.UnnecessaryStaticDecoratorHint,
            "@static / @staticmethod is unnecessary on a method without 'self'",
            "Validation",
            "Sharpy infers static methods automatically: a method declared inside a class, struct, or interface " +
            "is treated as static when its first parameter is not the implicit 'self' (an untyped first " +
            "parameter named 'self'). The '@static' decorator is therefore optional, and the Python " +
            "'@staticmethod' decorator is rejected outright (DecoratorValidator). This hint flags the redundant " +
            "case so users transitioning from Python or C# learn the convention and can simplify their code.",
            "class Math:\n    @static                     # redundant — already static\n    def square(x: int) -> int:\n        return x * x",
            "Drop the '@static' / '@staticmethod' decorator. The method remains static because it has no 'self' parameter.");

        // ── Validation warnings — overflow (SPY0480-SPY0489) ───────────
        // Warnings that overflow the fully-allocated SPY0450-0469 sub-band.
        // Severity is Warning at emission, never inferred from the code range.

        Add(dict, DiagnosticCodes.Validation.MustUseValueDiscarded,
            "Must-use value discarded",
            "Validation",
            "A 'Result[T, E]' or 'Optional[T]' value (or the result of a '@must_use' function or type) was " +
            "produced as a bare expression statement and silently thrown away. These carriers exist to make " +
            "failure and absence explicit, so discarding one usually hides an unhandled error or a forgotten " +
            "result. Binding, propagating with '?', or discarding explicitly with '_ = ...' all clear the warning.",
            "json.loads[Config](text)   # the Result is discarded\n\n# instead:\n_ = json.loads[Config](text)   # explicit throw-away\ncfg = json.loads[Config](text)  # or bind it\nvalue = json.loads[Config](text)?  # or propagate",
            "Bind the value to a name, propagate it with '?', or discard it explicitly with '_ = <expr>'.");

        Add(dict, DiagnosticCodes.Validation.UnusedSuppression,
            "Unused @suppress",
            "Validation",
            "A '@suppress' decorator lists one or more diagnostic codes, but none of those codes was " +
            "actually emitted within the annotated scope (the decorated declaration or statement and its " +
            "body). The suppression has no effect and can be removed. Unused suppressions are not reported " +
            "when the file already has errors, so a broken build never nags about them.",
            "@suppress(\"SPY0451\")   # nothing is unused here, so SPY0451 never fires\ndef f() -> None:\n    x: int = compute()\n    print(x)",
            "Remove the '@suppress' decorator, or correct the code list if you meant to silence a different diagnostic.");

        Add(dict, DiagnosticCodes.Validation.InvalidSuppressionCode,
            "Invalid @suppress code",
            "Validation",
            "A code passed to '@suppress' cannot be suppressed. Either it is not a valid 'SPYxxxx' code, it " +
            "is not a recognized diagnostic, or it names an error-severity diagnostic. Only Warning, Hint, " +
            "and Info diagnostics can be suppressed — errors are never silenceable and must be fixed.",
            "@suppress(\"SPY0201\")   # SPY0201 is an error; errors cannot be suppressed\ndef f() -> None:\n    ...",
            "Pass a valid warning/hint/info code (e.g. \"SPY0451\"). Fix errors at the source instead of suppressing them.");

        Add(dict, DiagnosticCodes.Validation.BuiltinNameShadowedInValuePosition,
            "Builtin name shadowed",
            "Validation",
            "A binding in value position — a variable, parameter, for-target (including a " +
            "comprehension's), walrus (':=') target, inline 'out' declaration, or a function " +
            "declaration — spells the name of a builtin type or builtin " +
            "function. This is legal and it is honored: the binding shadows the builtin exactly as any " +
            "inner binding shadows an outer one, which is why 'def double(x: int) -> int' and " +
            "'def __init__(self, id: int)' compile and do what they say. It is warned because something " +
            "real happens — for the rest of that scope the builtin is no longer reachable by its bare " +
            "spelling, so a later 'id(x)' or 'len(xs)' in the same scope means your binding, not the " +
            "builtin. Note that a TYPE declaration with a builtin type name is a different matter and is " +
            "refused outright (SPY0212), because a type declaration enters the namespace annotations " +
            "resolve through.",
            "def double(x: int) -> int:  # warning: 'double' is a builtin name\n    return x * 2\n\ndef main():\n    print(double(21))  # 42 — the user function, as written",
            "Nothing is required — the code compiles and behaves as written. To silence it and keep both " +
            "names usable, backtick-escape the declaration; the bare spelling then stays the builtin and " +
            "the escaped one is yours:\ndef `double`(x: int) -> int:\n    return x * 2\n\ndef main():\n    print(`double`(21))  # 42\n\nOr rename the binding, or add @suppress(\"SPY0483\").");

        Add(dict, DiagnosticCodes.Validation.AmbiguousGlobImportOfBuiltin,
            "Ambiguous reference to a star-imported builtin name",
            "Validation",
            "A name used here was bound both by a 'from M import *' and by the builtin namespace, " +
            "so the reference is ambiguous. This mirrors C# CS0104, where two 'using' directives " +
            "supplying the same name make an unqualified reference an error while the directives " +
            "themselves are fine. The error is reported at the USE and not at the import on " +
            "purpose: 'from numpy import *' in a file that never calls 'sum' is harmless, and " +
            "refusing it would be both louder and less precise. Without this, a dependency adding " +
            "a function in a later version could silently change what 'len' or 'sum' means in " +
            "your file, with a correct-looking result and no diagnostic anywhere.",
            "from numpy import *\n\ndef main() -> None:\n    xs: list[int] = [1, 2, 3]\n    print(len(xs))  # fine \u2014 no collision on this name\n    print(sum(xs))  # SPY0492: ambiguous between numpy.sum and the builtin",
            "State which one you mean. Import the module qualified:\n    import numpy\n    " +
            "print(numpy.sum(xs))\n\nOr name the import explicitly, which is the statement of " +
            "intent that resolves the ambiguity:\n    from numpy import sum\n\nOr reach the " +
            "builtin:\n    import builtins\n    print(builtins.sum(xs))");

        Add(dict, DiagnosticCodes.Validation.BuiltinRebornByExplicitImport,
            "An explicit import rebinds a builtin name in this file",
            "Validation",
            "A 'from M import name' names something that is also a builtin, so within this file the " +
            "bare spelling now means the imported symbol. That is legal and honoured — naming the " +
            "import is the statement of intent the star-import form lacks, which is why that form " +
            "is refused at the use site (SPY0492) and this one is only a warning. It is said here, " +
            "at the import, rather than only at the declaration (SPY0483), because the declaration " +
            "lives in the LIBRARY's file: a library and its consumer are by definition two files, " +
            "and the consumer is the one whose 'len(xs)' now calls something else. The same warning " +
            "covers 'import M as print' (the bare spelling then names the module) and a plain " +
            "'from M import double' whose library name spells a builtin TYPE; an alias the importer " +
            "chose that spells a builtin TYPE name ('import math as str') is refused instead " +
            "(SPY0212). A name imported out of 'builtins' is the builtin itself and draws nothing.",
            "from shadowlib import len\n\ndef main() -> None:\n    xs: list[int] = [1, 2, 3]\n    print(len(xs))  # shadowlib.len, not the builtin",
            "If the rebinding is what you want, nothing needs to change — this is a warning, not a " +
            "refusal. To keep both names, import under an alias:\n    from shadowlib import len as " +
            "list_len\n\nOr reach the builtin explicitly, which needs the module in scope:\n    " +
            "import builtins\n    print(builtins.len(xs))");

        Add(dict, DiagnosticCodes.Validation.VariantPatternShadowsConstant,
            "Union variant pattern shadows a constant of the same name",
            "Validation",
            "A bare name in a match pattern resolves as a union variant of the scrutinee type " +
            "rather than as a capture or constant match. When a reachable constant shares the same " +
            "name, the variant wins (it is scrutinee-scoped, the most local scope), but this " +
            "warning alerts you to the shadowing. This matches how C# and Rust scope enum members " +
            "inside pattern matching.",
            "union Status:\n    case Idle\n    case Busy(task: str)\n\nconst Idle = 0  # collides with the variant name\n\n" +
            "def check(s: Status) -> None:\n    match s:\n        case Idle:   # resolves as Status.Idle, not the constant\n            pass\n        case Busy(_):\n            pass",
            "Rename the constant to avoid ambiguity, or use the qualified spelling 'Status.Idle' " +
            "in the pattern to make the intent explicit.");

        Add(dict, DiagnosticCodes.Validation.DefaultsErasedByConversion,
            "Default parameters erased by function type conversion",
            "Validation",
            "When a function or lambda with default parameters is converted to a function type, " +
            "the defaults are lost. .NET delegates do not carry default parameter values, so " +
            "callers through the function-typed value must supply all arguments.",
            "def add(a: int, b: int = 10) -> int:\n    return a + b\n\nf: (int, int) -> int = add  # warning: defaults erased",
            "If defaults are needed, call the function directly rather than through the delegate, " +
            "or ensure all callers pass every argument.");

        // SPY0487 removed (#1634) — was never emitted

        Add(dict, DiagnosticCodes.Validation.UnreachableArm,
            "Unreachable except handler",
            "Validation",
            "An 'except' handler can never run because an earlier handler of the same 'try' already " +
            "catches every exception type it names: handlers are tried in order and the first match " +
            "wins, so an 'except LookupError:' before an 'except KeyError:' takes every KeyError. " +
            "Python accepts this and never runs the later handler; Sharpy does the same and leaves " +
            "the unreachable handler out of the compiled program. One type of a tuple handler that an " +
            "earlier handler catches is left out the same way, without a warning, when the tuple's " +
            "other types are still reachable. One case differs from Python: Sharpy has no " +
            "BaseException, so 'except Exception:' also catches SystemExit, and a later bare " +
            "'except:' never runs in Sharpy although Python still runs it for SystemExit; the warning " +
            "says so. A later handler that names SystemExit is refused instead (SPY0709).",
            "try:\n    load()\nexcept LookupError:\n    print(\"lookup\")\nexcept KeyError:      # warning: never runs\n    print(\"key\")",
            "Put the more specific handler first, or delete the unreachable one:\n  try:\n      load()\n  except KeyError:\n      print(\"key\")\n  except LookupError:\n      print(\"lookup\")");

        // ── Property observer validation (SPY0490-SPY0491, #416) ──────────

        Add(dict, DiagnosticCodes.Validation.PropertyObserverInvalidTarget,
            "Property observer on an invalid target",
            "Validation",
            "A 'before_set' / 'after_set' observer is only valid on a settable auto-property — one " +
            "declared as 'property name: type' (optionally with a default). Observers cannot be attached " +
            "to function-style properties (which already have custom accessors), @readonly / get-only or " +
            "init-only properties (no setter to wrap), @abstract or @override properties, or interface " +
            "members. This is the experimental property_observers feature (#416).",
            "property health: int\n    before_set(new_value):    # OK — settable auto-property\n        assert new_value >= 0",
            "Attach the observer to a settable auto-property, or use a function-style setter body directly " +
            "if you need custom accessor logic.");

        Add(dict, DiagnosticCodes.Validation.DuplicatePropertyObserver,
            "Duplicate property observer",
            "Validation",
            "The same observer kind ('before_set' or 'after_set') is declared more than once on a single " +
            "property. Each kind may appear at most once so the expanded setter has one unambiguous " +
            "before-store and one after-store body.",
            "property health: int\n    before_set(a):\n        pass\n    before_set(b):    # SPY0491 — second before_set\n        pass",
            "Merge the two clauses into a single 'before_set' (or 'after_set') suite.");

        Add(dict, DiagnosticCodes.Validation.EventAccessorAbstractnessDisagreement,
            "Event accessors disagree about abstractness",
            "Validation",
            "A function-style event's 'add' and 'remove' accessors are one C# event between them, so " +
            "they cannot differ in abstractness: either both are abstract stubs or both have bodies. " +
            "An accessor counts as abstract when it carries @abstract, or when it is an ellipsis stub " +
            "inside an @abstract class. Mixing them produces C# that never compiles — CS8712 when the " +
            "event is abstract but an accessor has a body, CS0073 when it is not abstract but an " +
            "accessor has none — and which of the two you get depends only on where the decorator sits.",
            "@abstract\nclass Button:\n    @abstract\n    event add on_click(self, handler: Handler):\n        ...\n\n    event remove on_click(self, handler: Handler):   # SPY0424 — concrete half\n        self._handlers.remove(handler)",
            "Make both accessors abstract stubs (ellipsis body, or @abstract on the event), or give " +
            "both real bodies.");

        Add(dict, DiagnosticCodes.Validation.AbstractMemberInNonAbstractClass,
            "@abstract member in a class that is not abstract",
            "Validation",
            "An @abstract method, property or event declares that the containing type does not supply " +
            "an implementation — which only means something if the type itself cannot be instantiated. " +
            "C# refuses the combination outright (CS0513), so a class that keeps an abstract member " +
            "without being abstract emits code that does not build. Sharpy refuses it here instead, " +
            "and refuses rather than silently making the class abstract: a member decorator that " +
            "changes its container's kind would be exactly the kind of action-at-a-distance the " +
            "language avoids.",
            "class Shape:            # SPY0493 — 'area' is abstract, 'Shape' is not\n    @abstract\n    def area(self) -> float:\n        ...",
            "Declare the container abstract:\n@abstract\nclass Shape:\n    @abstract\n    def area(self) -> float:\n        ...\n\nOr give the member a real implementation and drop @abstract.");

        // SPY0494 (assert_raises outside a @test function) has no entry: the diagnostic is retired
        // (#1413) and the form it refused now compiles anywhere.

        Add(dict, DiagnosticCodes.Validation.UnknownBracketAttribute,
            "Bracket attribute names no type that is in scope",
            "Validation",
            "A bracket attribute '@[...]' is a pass-through to a .NET attribute class: the name is " +
            "mangled to its C# spelling and written into the generated code verbatim, and C# then " +
            "looks for that name with and without an 'Attribute' suffix. When neither spelling " +
            "names a type the file can see, nothing in the program declares the attribute. Sharpy " +
            "refuses the name here so the failure reads as the typo it is — before this check the " +
            "same mistake came back from the C# compiler as SPY0908 'internal compiler error'. " +
            "Note that '@[abstract]' is NOT the '@abstract' decorator: bracket syntax always means " +
            "a .NET attribute, never a Sharpy modifier.",
            "@[no_such_attr]        # SPY0495 — no 'NoSuchAttr' or 'NoSuchAttrAttribute' in scope\nclass Widget: ...",
            "Check the spelling and import the namespace that declares the attribute:\n" +
            "@[system.serializable]\nclass Widget: ...\n\nIf you meant a Sharpy modifier, drop the " +
            "brackets — '@abstract', '@final', '@override' and '@static' are decorators, not attributes.");

        Add(dict, DiagnosticCodes.Validation.AccessorParameterNotExpressible,
            "Accessor signature is not expressible",
            "Validation",
            "A Sharpy accessor's parameter list must be expressible as a C# accessor's: 'self', " +
            "plus exactly one value parameter for a setter or init accessor and none for a getter. " +
            "A property or event accessor does not take an argument list — it receives exactly the " +
            "one value C# hands it. A setter, an init accessor and an event add/remove accessor " +
            "each receive the implicit 'value'; a getter receives nothing at all. That shape is " +
            "fixed by construction: there is no C# accessor that takes a variable number of " +
            "arguments, and none that takes a second one. A variadic parameter here is not merely unused — it " +
            "used to bind as its ELEMENT type, so a body treating it as a sequence was refused " +
            "with a type error about the element ('Type 'int' does not support len()') that said " +
            "nothing about the real mistake. Wrapping it as an array instead would have type-checked " +
            "and then emitted a length call against a single value, so refusing the declaration is " +
            "the honest resolution. The same rule covers a setter's return: a setter returns nothing " +
            "to C#, so its return annotation can only be 'None' (or be left off). The property's type " +
            "is the setter's VALUE parameter's, never its return annotation's — '-> int' on a setter " +
            "names a value that is never returned, and is refused rather than ignored.",
            "class Reading:\n"
            + "    property set samples(self, *values: int):   # SPY0496 — no variadic accessor exists\n"
            + "        print(len(values))\n\n"
            + "    property get scale(self, factor: int) -> int:   # SPY0496 — a getter takes only self\n"
            + "        return factor\n\n"
            + "    property set level(self, v: int) -> int:   # SPY0496 — a setter returns nothing\n"
            + "        print(v)",
            "Take a single value and let the caller pass a collection:\n"
            + "property set samples(self, values: list[int]):\n"
            + "    print(len(values))\n\n"
            + "A setter's return annotation is 'None' or nothing; its value parameter types the property:\n"
            + "property set level(self, v: int) -> None:\n"
            + "    print(v)\n\n"
            + "For a getter that needs an argument, write a method instead — that is what a method is:\n"
            + "def scaled(self, factor: int) -> int:\n"
            + "    return factor\n\n"
            + "Variadics remain available everywhere an argument list genuinely exists: function and "
            + "method signatures, delegate declarations, and interface method declarations.");

        Add(dict, DiagnosticCodes.Validation.SelfInVariantInterfacePosition,
            "'Self' in a variant interface position",
            "Validation",
            "'Self' in an interface member means 'the implementing type'. A TOP-LEVEL 'Self' return " +
            "or parameter is bridged: the compiler emits an explicit-interface implementation that " +
            "forwards to the class's own member, resolving 'Self' to the interface on the contract " +
            "side and to the class on the implementation side. There is no such bridge for a 'Self' " +
            "NESTED inside a generic type argument (list[Self]), a tuple element, or an " +
            "optional/nullable wrapper (Self?), because C# generics are invariant: List<Box> is not " +
            "List<IGroupable>, so no forwarding cast can turn the class's list into the interface's " +
            "list without copying every element. Rather than emit code that fails to compile " +
            "(CS0535/CS0738 behind a compiler-bug report), the declaration is refused. This applies " +
            "only to interface members — a class-local method may still return list[Self].",
            "interface IGroupable:\n"
            + "    def siblings(self) -> list[Self]:   # SPY0497 — Self nested in list[...]\n"
            + "        ...",
            "Name the interface as the element type — that is the type the contract can actually "
            + "promise:\n"
            + "interface IGroupable:\n"
            + "    def siblings(self) -> list[IGroupable]:\n"
            + "        ...\n\n"
            + "A top-level 'Self' return or parameter stays fully supported:\n"
            + "interface IBuilder:\n"
            + "    def with_item(self, item: int) -> Self:\n"
            + "        ...");

        Add(dict, DiagnosticCodes.Validation.PayloadTypePatternOverUnion,
            "Payload type pattern over a tagged union",
            "Validation",
            "Optional (T?) and Result (T !E) are tagged unions, and both match through their " +
            "constructor cases: 'case Some(v):' / 'case None():' for an Optional, 'case Ok(v):' / " +
            "'case Err(e):' for a Result. A bare payload TYPE pattern — 'case str():' over a 'str?', " +
            "or 'case int():' over an 'int !E' — is a SECOND spelling of the same thing, and it is " +
            "refused so there is one way to match a union. (It was also unsound: the Optional form " +
            "reached code generation as a CS8121 error behind a compiler-bug report, because the " +
            "scrutinee emits as Optional<T> and the pattern as T, a pairing C# rejects.) If you have " +
            "already narrowed the scrutinee to its payload — 'if x is not None:' — then x's type is " +
            "the payload, not the union, and an ordinary type pattern applies there as usual.",
            "x: str? = get()\n"
            + "match x:\n"
            + "    case str():        # SPY0498 — payload type pattern over an Optional\n"
            + "        print(\"str\")\n"
            + "    case None:\n"
            + "        print(\"none\")",
            "Match through the constructor cases:\n"
            + "match x:\n"
            + "    case Some(v):\n"
            + "        print(v)\n"
            + "    case None():\n"
            + "        print(\"none\")\n\n"
            + "Or narrow first, then match the payload:\n"
            + "if x is not None:\n"
            + "    match x:\n"
            + "        case str() as s:\n"
            + "            print(s)");

        Add(dict, DiagnosticCodes.Validation.ImpossibleTupleTypeTest,
            "isinstance tuple type test is statically impossible",
            "Validation",
            "isinstance()'s second argument is a type position. `(A, B)` denotes the tuple type "
            + "`tuple[A, B]` — a structural ValueTuple runtime test. When the scrutinee's static type "
            + "is neither `object`, `Unknown`, nor a tuple type, the test can never succeed. This is "
            + "almost always ported union-intent from Python's `isinstance(x, (A, B))`, which checks "
            + "any-of. For an any-of check, write `isinstance(x, A) or isinstance(x, B)`. "
            + "See docs/deviations.yaml, entry isinstance-tuple-is-a-tuple-type.",
            "class Animal:\n    pass\n\na: Animal = Animal()\n"
            + "if isinstance(a, (int, str)):  # SPY0499 — Animal is never a tuple\n"
            + "    ...",
            "For an any-of check, write separate isinstance calls joined with `or`:\n"
            + "  if isinstance(a, int) or isinstance(a, str): ...");

        // ── Validation overflow (SPY0700-SPY0799) ────────────────────────

        Add(dict, DiagnosticCodes.ValidationOverflow.IrrefutablePatternNotLast,
            "Irrefutable pattern is not the last case", "Validation",
            "An earlier unguarded arm already matches every value the later arm could. Three shapes " +
            "trigger this: (1) an irrefutable pattern — a wildcard or a name capture — matches all " +
            "values; (2) a class-pattern head that is TOTAL for the scrutinee's static type — " +
            "`case int():` over an `int` — matches everything of that type (totality is a fact of the " +
            "static type, not the spelling: `case int():`, `case int(n):` and `case int() as n:` are " +
            "the same); (3) SUBSUMPTION — a head that matches every value of its OWN type, including " +
            "the positional `case Box(a, b):` and keyword `case Box(a=x):` forms whose every " +
            "sub-pattern is total, shadows a later arm whose type is contained in it (a later " +
            "`case Box(a=1):`), even when the earlier arm is not total for the scrutinee. A literal " +
            "sub-pattern refutes on a value, so `case Box(a=1):` first leaves a later `case Box(a=x):` " +
            "reachable. Move the shadowing arm later, or add a guard.",
            "match x:\n    case y:        # SPY0700 — captures everything\n        print(y)\n    case 42:\n        print(\"specific\")",
            "Move the irrefutable/total/subsuming arm last, or add a guard: `case y if y != 42:`.");

        Add(dict, DiagnosticCodes.ValidationOverflow.DuplicateDunderSignature,
            "Duplicate CLR-mapped dunder signature", "Validation",
            "Two overloads of the same dunder method produce identical C# parameter types " +
            "after CLR mapping, which would emit duplicate indexers or operator overloads " +
            "that the .NET runtime cannot distinguish.",
            "class MyMap:\n    def __getitem__(self, key: int) -> str:\n        ...\n    def __getitem__(self, key: int) -> int:  # SPY0701\n        ...",
            "Use different parameter types for each overload, or merge the overloads into one.");

        Add(dict, DiagnosticCodes.ValidationOverflow.FinallyControlTransfer,
            "Control transfer out of finally body", "Semantic",
            "A `return`, `break` or `continue` inside a `finally` block would bypass the " +
            "exception-propagation guarantee that `finally` provides. Sharpy refuses the transfer " +
            "because C# does not allow it (CS0157) and the behavior is undefined in Python too " +
            "(it silently swallows the pending exception).",
            "try:\n    raise ValueError(\"oops\")\nfinally:\n    return 0  # SPY0702",
            "Move the control transfer outside the `finally` block.");

        Add(dict, DiagnosticCodes.ValidationOverflow.YieldInSuppressingWith,
            "Yield inside a suppression-capable with", "Validation",
            "A `yield` inside a `with` block whose `__exit__` is suppression-capable — the " +
            "`__exit__(self, exc_type, exc_val, exc_tb) -> bool` form — would require the " +
            "iterator to hold the suppression state across resumption points. C# does not allow " +
            "`yield` inside a `try` with a `catch` (CS1626). Use the non-suppressing form " +
            "`__exit__(self) -> None`, or collect the values before yielding.",
            "class CM:\n    def __exit__(self, t: object?, v: Exception?, tb: object?) -> bool:\n        return False\ndef gen() -> Iterator[int]:\n    with CM():\n        yield 1  # SPY0703",
            "Use the non-suppressing form `__exit__(self) -> None` if suppression is not " +
            "needed, or collect values into a list and yield from it outside the `with` block.");

        Add(dict, DiagnosticCodes.ValidationOverflow.WalrusInProhibitedPosition,
            "Walrus operator in a prohibited position", "Validation",
            "A walrus (`:=`) is refused in a comprehension's iterable, as in Python (PEP 572). A " +
            "`(let x := e)` or `(var x := e)` is refused where its name has no block or construct to " +
            "live in: a module-level value, a class-body value, and a parameter or property default. " +
            "Inside a lambda, a comprehension or a `match` of such a value it is accepted.",
            "def main():\n    print([x for x in (y := range(5))])  # SPY0704: walrus in an iterable\n\n" +
            "limit: int = (let n := 3) + n  # SPY0704: 'n' has no block to live in",
            "Assign before the comprehension, or compute the value in a function:\n" +
            "def make_limit() -> int:\n    let n = 3\n    return n + n\n\nlimit: int = make_limit()");

        Add(dict, DiagnosticCodes.ValidationOverflow.MemberTypeParametersNotEmittable,
            "Member cannot carry its own type parameters", "Validation",
            "`__init__` is emitted as a C# constructor and every operator dunder (`__add__`, " +
            "`__eq__`, `__neg__`, `__implicit__`, \u2026) is emitted as a C# `operator`. Neither " +
            "may be generic (C# \u00a715.11, \u00a715.10), so a type parameter list written on " +
            "one of them names nothing in the generated code. Every other member kind \u2014 " +
            "module function, method, static method, `__call__` \u2014 carries its own type " +
            "parameters normally.",
            "class Box:\n    def __init__[V](self, v: V) -> None:  # SPY0705\n        pass",
            "Move the type parameters to the type, where they are emitted:\n" +
            "class Box[V]:\n    def __init__(self, v: V) -> None:\n        pass");

        Add(dict, DiagnosticCodes.ValidationOverflow.FrozenFieldReassignment,
            "Cannot reassign a frozen dataclass field", "Validation",
            "A `@dataclass(frozen=True)` field is emitted as a C# init-only property, which C# " +
            "allows to be set only inside an object initializer or directly in the declaring " +
            "class's own constructor body. A `self.<field> = ...` assignment anywhere else \u2014 most " +
            "commonly `__post_init__`, which runs as a separate method the synthesized constructor " +
            "calls rather than as a statement inside its own body \u2014 is refused by name (python3's " +
            "analog is `FrozenInstanceError`) instead of reaching Roslyn as CS8852.",
            "@dataclass(frozen=True)\nclass Point:\n    x: int\n\n    def __post_init__(self) -> None:\n        self.x = 0  # SPY0706",
            "Remove `frozen=True` if the field must change after construction, or compute the " +
            "value before construction and pass it to the constructor instead of assigning it in " +
            "__post_init__.");

        Add(dict, DiagnosticCodes.ValidationOverflow.InterfaceMemberUnderscoreName,
            "Interface member named like a protected or private member", "Validation",
            "Interface members are public in .NET, so the underscore convention cannot apply to " +
            "them: a `_m` member would be protected and a `__m` member private on the implementing " +
            "class or struct, which C# refuses (CS0737/CS0621). The name is refused at the interface " +
            "declaration, for methods, properties and events alike. A backtick-escaped name is a " +
            "literal: `` `_m` `` declares a PUBLIC member spelled `_m` on every host, and the " +
            "implementer must use the same escaped spelling.",
            "interface Shape:\n    def _area(self) -> float: ...  # SPY0707",
            "Drop the underscore (`def area(self) -> float: ...`), or backtick-escape the name to keep " +
            "the spelling as a public member (`def `_area`(self) -> float: ...`, implemented as " +
            "`def `_area`(self) -> float:` in the class).");

        Add(dict, DiagnosticCodes.ValidationOverflow.BaseExceptionHandlerAfterException,
            "SystemExit handler after 'except Exception:'", "Validation",
            "Python roots SystemExit at BaseException, not Exception, so 'except Exception:' does not " +
            "catch it there and a later 'except SystemExit:' (or a tuple handler naming SystemExit) " +
            "runs. Sharpy has no BaseException: every exception, SystemExit included, derives from " +
            "Exception, so the 'except Exception:' handler catches it first and the SystemExit " +
            "handler could never run. It was written to run, so it is refused rather than silently " +
            "left out (#2363; docs/deviations.yaml except-exception-catches-systemexit). A handler " +
            "naming only SystemExit can be moved before 'except Exception:'. A tuple that also names " +
            "other types must not be moved whole, or those types would leave the 'Exception' handler: " +
            "handle SystemExit in a handler of its own before 'except Exception:' instead.",
            "try:\n    run()\nexcept Exception:\n    print(\"failed\")\nexcept SystemExit:   # SPY0709\n    print(\"exit\")",
            "Move the SystemExit handler before 'except Exception:'; it then runs as in Python:\n  try:\n      run()\n  except SystemExit:\n      print(\"exit\")\n  except Exception:\n      print(\"failed\")");

        Add(dict, DiagnosticCodes.ValidationOverflow.DeclarationOutsideDeclaringPosition,
            "Declaration outside a declaring position", "Validation",
            "Types are declared at module level or inside another type, and imports at module " +
            "level. A class, struct, interface, union, delegate or enum written inside a function " +
            "body or inside a block (`if`, `for`, `while`, `try`, `with`, `match`) is refused because " +
            "C# has no local types: the definition would have no symbol of its own. An `import` or " +
            "`from ... import` anywhere but the module body \u2014 a function, a block, or a class " +
            "body \u2014 is refused because an import is a fact about the whole module, not a binding " +
            "of the scope it is written in. Python allows both; Sharpy follows C# here (#2063). " +
            "A member declaration is refused the same way (#2362): a `property` (field-style, an " +
            "accessor, or the observer form) or an `event` written in a function body or a block " +
            "belongs to no host. Properties are also legal at module level; events only in a class, " +
            "struct or interface body.",
            "def f() -> None:\n    class A:  # SPY0708\n        pass",
            "Move the type definition to module level, or nest it directly in a class body " +
            "(`class Outer:` / `    class A:`), and move the import to the top of the file. Declare " +
            "a property or an event in the class it belongs to (a property may also live at module level).");
    }
}
