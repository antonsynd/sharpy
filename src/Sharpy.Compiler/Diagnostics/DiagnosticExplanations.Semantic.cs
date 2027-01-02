namespace Sharpy.Compiler.Diagnostics;

/// <summary>
/// DiagnosticExplanations partial: Semantic diagnostic entries (SPY0200-SPY0399)
/// </summary>
public static partial class DiagnosticExplanations
{
    private static void AddSemanticEntries(Dictionary<string, DiagnosticExplanation> dict)
    {
        // ── Semantic errors: Name resolution (SPY0200-SPY0219) ──────────

        Add(dict, DiagnosticCodes.Semantic.UndefinedVariable, "Undefined variable", "Semantic",
            "A variable was referenced that has not been declared in the current scope or any enclosing scope. Variables must be declared with a type annotation before use. "
            + "The code also refuses, for now, a bare store (plain, augmented or ':=') from a function to a module variable of the same module declared below the function: the variable is declared, "
            + "but such a store is refused until bare stores to module variables get their rule (N6, #2424). Declare the variable above the function, or use a local of another name.",
            "def main():\n    print(x)  # x is not defined",
            "Declare the variable before using it:\ndef main():\n    x: int = 42\n    print(x)");

        Add(dict, DiagnosticCodes.Semantic.UndefinedFunction, "Undefined function", "Semantic",
            "A function was called that has not been defined or imported. Check for typos in the function name and ensure the module containing the function has been imported.",
            "def main():\n    result = calculate(1, 2)  # calculate not defined",
            "Define the function or import it:\ndef calculate(a: int, b: int) -> int:\n    return a + b");

        Add(dict, DiagnosticCodes.Semantic.UndefinedType, "Undefined type", "Semantic",
            "A type was referenced in an annotation or expression that has not been defined or imported. This includes class names, struct names, enum names, and type aliases.",
            "x: Widget = Widget()  # Widget not defined",
            "Define the type or import it:\nclass Widget:\n    name: str");

        Add(dict, DiagnosticCodes.Semantic.UndefinedMember, "Undefined member", "Semantic",
            "An attribute or method was accessed on a type that does not define it. This can occur with field access, method calls, or property access. "
            + "A Sharpy builtin receiver (list, dict, set, frozenset, frozendict, array, str, bytes) exposes its Sharpy names only: a PascalCase .NET spelling of a wrapper member — xs.Count, s.Length, d.Keys, xs.Add(4) — is refused here rather than binding the wrapper's C# member and printing a System.Func or an internal view. The diagnostic steers to the Sharpy spelling (len(xs), d.keys(), xs.append(...)). The backtick escape (xs.`Length`) deliberately reaches the wrapper's CLR member, and the reverse-mangled snake spelling (s.length, s.to_upper()) stays typed.",
            "class Point:\n    x: int\n    y: int\n\np = Point(1, 2)\nprint(p.z)  # Point has no member 'z'",
            "Check the type definition for available members. Fix the member name or add the missing member to the type. On a Sharpy builtin, use the Sharpy spelling the diagnostic steers to.");

        Add(dict, DiagnosticCodes.Semantic.DuplicateDefinition, "Duplicate definition", "Semantic",
            "A name was defined more than once in the same scope. A name has one meaning per scope (function, block, class body or module). "
            + "In a class, struct, interface or union body, any two members of one name are refused at the later declaration, in either order, whatever their kinds: method, field, const, property, event, nested type, type alias or union case. "
            + "Only the parts of one member share a name: a function-style getter and setter, an auto-property beside a function-style accessor, split auto halves, and method overloads. "
            + "An explicit interface implementation ('property IShape.area') claims no bare name: it may stand beside a member named 'area', and is refused only beside another 'IShape.area'. "
            + "A union case claims its name like every member, so a second case of the name, or a case named like one of the union's type parameters, is refused at the case. "
            + "In a module, an import binds a module-level name and collides like every other module binding: two imports that bind different symbols under one name (two from-imports of one module included), "
            + "an import beside a class, def, type alias, const or module property of that name, and a module variable beside a def, a module property or an import are refused. "
            + "Two module variables or constants of one name are refused at the second one in the text, whichever of 'let', 'var', 'const' and the keywordless form declares each (SPY0225 where a variable would take the name of a constant above it); in a function, a second declaration is a new variable. "
            + "A star import never displaces a declaration of the importing module, but an explicit import of a different source that spells a star-exported name is refused at the explicit import, in either order.",
            "class Widget:\n    size: int = 0\n\n    def size(self) -> int:  # 'size' is already declared in 'Widget' as a field\n        return 1",
            "Use a different name or remove the duplicate definition. For an import that collides, import the symbol under another name ('from math import e as euler'); beside a star import, write the qualified name ('math.pi') or drop the star import.");

        Add(dict, DiagnosticCodes.Semantic.DuplicateParameter, "Duplicate parameter", "Semantic",
            "A function or method has two parameters with the same name.",
            "def add(x: int, x: int) -> int:\n    return x + x",
            "Give each parameter a unique name:\ndef add(x: int, y: int) -> int:\n    return x + y");

        Add(dict, DiagnosticCodes.Semantic.InvalidTypeAlias, "Invalid type alias", "Semantic",
            "A type alias definition is invalid. The target type may not be a valid type expression.",
            "type Bad = 42",
            "Use a valid type expression:\n  type IntList = list[int]\n  type Callback = Callable[[int], str]");

        Add(dict, DiagnosticCodes.Semantic.QuestionMarkInFinally, "'?' operator in finally block", "Semantic",
            "The '?' operator (early return on Result/Optional) cannot be used inside a 'finally' block because finally blocks must always complete normally — they cannot return early.",
            "def process() -> int !str:\n    try:\n        pass\n    finally:\n        val: int = get_value()?  # error",
            "Move the '?' expression outside the finally block:\ndef process() -> int !str:\n    val: int = get_value()?\n    try:\n        pass\n    finally:\n        cleanup()");

        Add(dict, DiagnosticCodes.Semantic.NumericLiteralOutOfRange, "Numeric literal out of range", "Semantic",
            "A numeric literal exceeds the range of its own type. Sharpy numeric types are fixed-width: int is 32-bit and long is 64-bit, an unsuffixed integer literal is int or, when too large for int, int64, and a suffix (L, U, UL) names the type outright. A float literal is float64, or float32 with 'f', or decimal with 'm'; its value must be finite in that type — float64 tops out near 1.8e308, float32 near 3.4e38 and decimal near 7.9e28. A literal outside its type's range is refused at compile time, never carried as an overflowed or infinite value (Python reads 1e400 as inf; Sharpy refuses it). A non-zero decimal literal below decimal's smallest non-zero value (1e-28) is refused too, because its value would be zero; float32 and float64 literals that small are IEEE zero, as in Python.",
            "x = 99999999999999999999999  # too large for any integer type\ny = 1e400                     # too large for 'double'\nz = 1e29m                     # too large for 'decimal'\nw = 1e-30m                    # too small for 'decimal': its value would be zero",
            "Use a value inside the type's range, or a wider type: the 'UL' suffix for an integer up to 18446744073709551615, an unsuffixed float64 literal instead of 'f' or 'm' for a large or tiny magnitude, or float('inf') when infinity is the intent; write 0m when zero is the intent.");

        Add(dict, DiagnosticCodes.Semantic.BuiltinNameShadowed, "Builtin name shadowed", "Semantic",
            "A TYPE declaration used the bare spelling of a builtin type name. A type declaration enters the type namespace, so after it two different things answer to that name in annotation position and 'x: double' becomes genuinely ambiguous — Sharpy resolves annotations statically, so it cannot leave that unresolved. This extends the rule hard keywords already follow: bare 'class' is the keyword, '`class`' is your symbol. Only type declarations are affected. Bindings in VALUE position — variables, parameters, for-targets, and function declarations — may shadow a builtin freely, because they never enter the type namespace and so cannot make an annotation ambiguous; those draw a warning instead. Python differs here — CPython allows the rebinding, because annotations are not a static resolution surface there.",
            "class double:  # error: 'double' is a builtin type name\n    v: int",
            "Backtick-escape the name to declare a user type with that spelling; an escaped type is fully usable, including constructible:\nclass `double`:\n    v: int\n\n    def __init__(self, v: int):\n        self.v = v\n\ndef main():\n    print(`double`(3).v)  # 3\n\nOr pick a different name. Note that a FUNCTION or variable named 'double' is allowed — only type declarations are refused.");

        // ── Semantic errors: Type checking (SPY0220-SPY0259) ────────────

        Add(dict, DiagnosticCodes.Semantic.TypeMismatch, "Type mismatch", "Semantic",
            "The actual type of an expression does not match the expected type. This can occur in assignments, function arguments, return statements, and other contexts where a specific type is required. This code also covers a truthiness-position refusal (if/elif/while/assert/not/and/or/ternary): a fixed-arity tuple has no falsy case to test — every value of a given tuple[...] type has the same, statically-known truthiness — so it is refused by name rather than silently answered.",
            "x: int = \"hello\"  # str assigned to int",
            "Ensure the types match. Either change the value, add a type conversion, or change the type annotation. For a tuple in a truthiness position, test len(t) or a specific element instead.");

        Add(dict, DiagnosticCodes.Semantic.IncompatibleTypes, "Incompatible types", "Semantic",
            "Two types are incompatible in the given context. This is similar to a type mismatch but may involve more complex type relationships such as generic constraints or inheritance hierarchies.",
            "items: list[int] = [1, 2, 3]\nitems = \"hello\"  # list[int] and str are incompatible",
            "Ensure the types are compatible. Use explicit conversions if needed.");

        Add(dict, DiagnosticCodes.Semantic.InvalidBinaryOperation, "Invalid binary operation", "Semantic",
            "A binary operator was used with operand types that do not support it. For example, using + between an int and a bool, or - with strings. Comparing a value type or an Optional 'T?' against the None literal with == or != is also rejected: use the identity operators 'is None' / 'is not None' instead (a reference type, .NET or Sharpy, compares against None through its own ==). Two numeric operands are also refused when binary numeric promotion (C# ECMA-334 §12.4.7) has no common type for them: uint64 mixed with any signed integer type has no predefined operator in any family — arithmetic, comparison or bitwise — and decimal never mixes with float32/float64. The message names the cast that fixes it.",
            "x: str = \"hello\" - \"world\"  # str doesn't support -\na: uint64 = 5\nb: int32 = 4\nprint(a + b)  # SPY0222: no common type for uint64 and int32",
            "Use an operator that is supported for the given types, or convert the operands to compatible types. To check for None, use 'x is None' or 'x is not None' rather than 'x == None' / 'x != None'. For a refused numeric pair, cast one operand to a type both share: 'int64(a) + b' or 'a + uint64(b)' for uint64 with a signed operand, 'decimal(f) < d' or 'float64(d) < f' for decimal with a float.");

        Add(dict, DiagnosticCodes.Semantic.InvalidUnaryOperation, "Invalid unary operation", "Semantic",
            "A unary operator was used with an operand type that does not support it. For example, using the negation operator (-) on a string.",
            "x: str = -\"hello\"",
            "Use an operator that is supported for the given type.");

        Add(dict, DiagnosticCodes.Semantic.WrongArgumentCount, "Wrong argument count", "Semantic",
            "A function or method was called with the wrong number of arguments. The error message indicates how many arguments were expected and how many were provided.",
            "def greet(name: str) -> str:\n    return f\"Hello, {name}\"\n\ngreet()  # expected 1 argument",
            "Provide the correct number of arguments:\ngreet(\"Alice\")");

        Add(dict, DiagnosticCodes.Semantic.InvalidAssignmentTarget, "Invalid assignment target", "Semantic",
            "The left-hand side of an assignment is not a valid target. Assignments can only target variables, fields, and subscript expressions. "
            + "A 'let' binding and a constant are assigned once, where they are declared: every later store to one (an assignment, an augmented assignment, "
            + "an unpacking, loop or 'with' target, a walrus, an 'out' or 'ref' argument) is refused, in its own function, in another one, and from a module that imports it.",
            "let total = 0\ntotal = total + 1  # a 'let' binding is assigned once",
            "Declare the variable with 'var' if it is assigned again:\nvar total = 0\ntotal = total + 1\n\n"
            + "Or give the new value a name of its own:\nlet total = 0\nlet next_total = total + 1");

        Add(dict, DiagnosticCodes.Semantic.MissingTypeAnnotation, "Missing type annotation", "Semantic",
            "A variable declaration is missing a type annotation. Sharpy requires explicit type annotations for all variable declarations to ensure static type safety.",
            "x = 42  # missing type annotation",
            "Add a type annotation:\nx: int = 42");

        Add(dict, DiagnosticCodes.Semantic.CannotInferType, "Cannot infer type", "Semantic",
            "The compiler cannot determine the type of an expression. Common cases: a bare None binding "
            + "(None has no type on its own — use 'x: T | None = None' or 'x: T? = None()'), a literal "
            + "with elements of unrelated types (annotate the target: 'xs: list[object] = [1, \"a\"]'), "
            + "or a conditional whose branches have no best common type.",
            "x = None",
            "Annotate the binding with the type it will hold:\n  x: str | None = None\n  xs: list[object] = [1, \"a\"]\n  a: Animal = Dog() if c else Cat()");

        Add(dict, DiagnosticCodes.Semantic.InvalidCast, "Invalid cast", "Semantic",
            "RETIRED (#1713): folded into SPY0610 (impossible coercion), which now refuses every " +
            "statically-impossible as?/as! by name — including the two arms this code used to carry " +
            "(a non-string primitive to str, and unrelated user classes). No site emits SPY0228 any " +
            "longer; this explanation is retained only for historical lookups. "
            + "A type cast is invalid because the source and target types are not compatible. Only related types can be cast to each other.",
            "x: int = int(\"not_a_number\")  # runtime error potential",
            "Ensure the cast is between compatible types or use a conversion function.");

        Add(dict, DiagnosticCodes.Semantic.NullabilityViolation, "Nullability violation", "Semantic",
            "The bare None literal was assigned to a non-nullable slot — a slot that admits None must be declared 'T | None' (loose nullable) or 'T?' (strict Optional). This is an ASSIGNMENT-only check; member access and calls on the strict family are refused with SPY0326 (OptionalRequiresNarrowing) instead, naming narrowing/unwrapping as the remedy.",
            "x: str = None  # None into a non-nullable str",
            "Declare the slot as nullable:\nx: str | None = None\nprint(x)");

        Add(dict, DiagnosticCodes.Semantic.NotCallable, "Type is not callable", "Semantic",
            "An expression was called like a function but its type does not support being called. Only functions, methods, and types with __call__ can be called.",
            "x: int = 42\ny: int = x()  # int is not callable",
            "Ensure you are calling a function or method, not a value.");

        Add(dict, DiagnosticCodes.Semantic.GenericFunctionReferenceNotCalled, "Generic function reference must be called", "Semantic",
            "A generic function reference with explicit type arguments (e.g. identity[int]) is not a first-class value. It must be called immediately; it cannot be assigned, passed as an argument, stored in a collection, or returned.",
            "f = identity[int]  # cannot be used as a value",
            "Call it directly: `identity[int](value)`, or assign the result of a call.");

        Add(dict, DiagnosticCodes.Semantic.GenericTypeReferenceNotConstructed,
            "Generic type reference must be constructed", "Semantic",
            "A generic type reference with explicit type arguments (e.g. Box[int], Outer.Inner[str]) names a "
            + "TYPE. Sharpy accepts it where a type is expected — an annotation, a type argument, a type "
            + "test — and as the thing being constructed, Box[int](5). The PARAMETERIZED spelling has no "
            + "value form: nothing carries the written type arguments, so assigning, passing, storing or "
            + "returning one has no meaning and used to reach codegen as C# element access on a type name. "
            + "This is the type-side counterpart of the generic function reference rule (SPY0335).\n\n"
            + "The BARE class name is a different thing and IS a value (#1211): it is a constructor "
            + "reference, and like the builtin collections it takes its type arguments from the target "
            + "rather than from the reference — which is why `make: (int) -> Box[int] = Box` binds where "
            + "`make = Box[int]` cannot.",
            "b = Box[int]  # names a type; there is nothing to bind\nprint(Outer.Inner[str])",
            "Construct it (`b = Box[int](5)`), or write it where a type is expected:\n"
            + "  b: Box[int] = Box[int](5)\n"
            + "To pass construction around, bind the bare class name against a function type, which\n"
            + "supplies the type arguments:\n"
            + "  make: (int) -> Box[int] = Box\n"
            + "or wrap it in a lambda: `make = lambda v: Box[int](v)`");

        Add(dict, DiagnosticCodes.Semantic.UnpinnedConstructorReference,
            "Constructor reference has no single signature", "Semantic",
            "A bare type name used as a value (`f = int`, `f = dict`, `f = Point`) is a CONSTRUCTOR "
            + "REFERENCE — Sharpy's equivalent of a C# method group. It is a legitimate value, but "
            + "like a method group it has no natural type of its own: `int`, `str`, `float` and "
            + "`bool` each name an overload set, `list`, `dict` and `set` are generic, and a user "
            + "class or struct may declare several constructors or be generic itself, so nothing "
            + "in the reference itself says which signature was meant. Sharpy accepts one wherever a "
            + "signature is available — an annotated target, a declared return type, or the "
            + "parameter it is passed to. This diagnostic means none was available at the "
            + "reference, so there is no signature to give it. For a builtin the message lists the "
            + "overload set; for a user class or struct it lists the DECLARED constructor "
            + "signatures. "
            + "A plain binding (`f = int`) is the most common way to hit this: it used to make a "
            + "call-only alias, which was retired because it had no runtime value and was resolved "
            + "where it was read rather than where it was written. Use a lambda when the factory "
            + "has to be a value that varies at run time. "
            + "Related: SPY0346 (a type that has no construction at all, so no position could pin "
            + "it), SPY0336 (an overloaded callable referenced with no target type) and SPY0339 (a "
            + "generic type reference used as a value).",
            "f = int          # a plain binding supplies no target type\n"
            + "xs = [int, str]  # nothing here says which int(...) signature was meant\n"
            + "def pick() -> object:\n    return dict\n"
            + "g: (str, str) -> Point = Point  # no declared __init__ matches (str, str)",
            "Annotate the target with a function type so one signature is selected:\n"
            + "  g: (str) -> int = int\n"
            + "  make: () -> dict[str, int] = dict\n"
            + "  mk: (int) -> Point = Point\n"
            + "Or call the type directly (`int(\"42\")`), or wrap the construction in a lambda to fix\n"
            + "the signature yourself:\n"
            + "  g: (str) -> int = lambda s: int(s)\n"
            + "  make: (int) -> Point = lambda v: Point(v)");

        Add(dict, DiagnosticCodes.Semantic.NonConstructibleTypeReference,
            "Type cannot be constructed, so its name is not a value", "Semantic",
            "A bare type name used as a value is a CONSTRUCTOR REFERENCE — it stands for the "
            + "construction of that type. An interface, an enum, a union type name, a delegate type "
            + "and an abstract class have no construction, so there is nothing for the name to refer "
            + "to. (A Sharpy delegate is a named function TYPE: you assign a compatible function or "
            + "lambda to it, `cb: Cb = handler`; there is no `Cb(handler)` spelling.) This is a "
            + "different failure from SPY0342: that one means the position supplies no signature to "
            + "select among the ones the type offers, which presumes the type offers some; here no "
            + "position could ever pin the name, because the type is not constructible at all. "
            + "Only VALUE positions are affected. The same names go on working everywhere a type "
            + "name belongs — annotations (`x: IShape`), type tests (`isinstance(x, IShape)`), type "
            + "arguments (`list[IShape]`), and enum member access (`Color.RED`). A union VARIANT "
            + "(`Shape.Circle`) is call syntax rather than a value and draws SPY0337 instead. "
            + "Related: SPY0342 (a constructor reference with no signature to pin) and SPY0280 "
            + "(constructing an abstract class or a union type name directly).",
            "interface IShape:\n    def area(self) -> float: ...\n\n"
            + "enum Color:\n    RED = 1\n\n"
            + "@abstract\nclass Base:\n    def run(self) -> None: ...\n\n"
            + "def main():\n"
            + "    f = IShape   # an interface has no constructor\n"
            + "    g = Color    # an enum has no constructor\n"
            + "    h = Base     # an abstract class has no constructor",
            "Name a concrete implementing type, whose constructor IS a value:\n"
            + "  f: (float) -> Circle = Circle\n"
            + "Or wrap the construction you actually mean in a lambda:\n"
            + "  g: () -> IShape = lambda: Circle(1.0)\n"
            + "For an enum, a member is the value you want, not the type:\n"
            + "  c: Color = Color.RED");

        Add(dict, DiagnosticCodes.Semantic.UnresolvedLambdaParameterType,
            "Lambda parameter type cannot be inferred", "Semantic",
            "A lambda bound directly to a name gives its parameters no types, none of them are "
            + "annotated, and the binding supplies no expected type to take them from. Sharpy infers "
            + "lambda parameter types from the context that consumes the lambda — an annotated "
            + "target, a variable that already has a function type, the parameter it is passed to — "
            + "and, failing that, from bodies whose shape pins a parameter (`lambda x: x * 2`, "
            + "`lambda x: f(x)`). When none of those apply the parameter type is genuinely unknown: "
            + "`len(s)` accepts every sized type, so nothing in `lambda s: len(s) + 100` says whether "
            + "`s` is a str, a list, or a dict. Sharpy refuses rather than guessing, because the "
            + "alternative is emitting C# that cannot compile. Related: SPY0227 (a value whose type "
            + "cannot be inferred) and SPY0237 (a generic type argument that cannot be inferred).",
            "g = lambda s: len(s) + 100  # nothing here says what 's' is",
            "Annotate the parameter:\n  g = lambda s: str: len(s) + 100\n"
            + "Or give the target a function type, which flows into the lambda:\n"
            + "  g: (str) -> int = lambda s: len(s) + 100\n"
            + "Lambdas passed directly as arguments are unaffected — the parameter they are passed "
            + "to supplies the types.");

        Add(dict, DiagnosticCodes.Semantic.MultiTypeTypeTest,
            "isinstance second argument is not a type expression", "Semantic",
            "isinstance()'s second argument is a type position: it must name a type that the value "
            + "can be tested against and narrowed to. In Sharpy, `(A, B)` denotes the tuple type "
            + "`tuple[A, B]`, not Python's any-of check. Non-type expressions — including "
            + "`int or str` (which Python evaluates to `int` via short-circuit) — are refused because "
            + "a type test whose operand is not a type cannot narrow. For an any-of check, write "
            + "`isinstance(x, A) or isinstance(x, B)`. See docs/deviations.yaml, entry "
            + "isinstance-tuple-is-a-tuple-type.",
            "x: object = 5\nif isinstance(x, int or str):  # SPY0344 — not a type\n    ...",
            "For an any-of check, write separate isinstance calls joined with `or`:\n"
            + "  if isinstance(x, int) or isinstance(x, str): ...\n"
            + "To narrow, test one type at a time (`if isinstance(x, int): ... elif isinstance(x, str): ...`), "
            + "or model the alternatives as a tagged union and use `match`.");

        Add(dict, DiagnosticCodes.Semantic.OpenGenericTypeTest,
            "Type test needs a closed generic type", "Semantic",
            "A generic type name on its own — `Box` for `class Box[T]`, or a bare `list`/`dict`/`set` — "
            + "does not name a type that can be tested for. .NET reifies generics, so `Box<int>` and "
            + "`Box<str>` (and `List<int>` and `List<object>`) are different runtime types with no single "
            + "'Box' or 'list' to check against; and a successful test would have to narrow the value to "
            + "`Box[T]` for an unknown T, which is not spellable. Python accepts the open form because its "
            + "generics are erased; Sharpy diverges here deliberately (Axiom 1 and Axiom 3 over Axiom 2 — "
            + "see docs/deviations.yaml).\n"
            + "Every runtime type test names ONE closed CLR type, decided in three arms:\n"
            + "  1. FILL — when the SUBJECT's own static type determines the arguments, Sharpy fills them "
            + "in for you (testing a `Box[int]` against `Box`, or matching a `list[int]` scrutinee with "
            + "`case list(xs):`, checks the closed type);\n"
            + "  2. EXPLICIT — write the arguments yourself (`isinstance(x, list[int])`, `case Box[int]():`, "
            + "`x as? Box[int]`); .NET reifies them, so the test is exact and matches only that "
            + "instantiation;\n"
            + "  3. REFUSE — when neither the subject nor the spelling determines the arguments (an "
            + "`object` subject, an open type parameter), the test is refused, because it could not name a "
            + "runtime type to check.\n"
            + "One rule covers every position that names a type to test against — `isinstance(x, T)`, "
            + "`x as? T` / `x as! T`, a match class pattern `case T():`, a sequence pattern, and an "
            + "`except T:` clause — so the spellings cannot disagree about what a bare name means. "
            + "(`x is T` is not one of them: `is` compares references and never types, and that spelling "
            + "draws SPY0349.) An `except` clause has no subject at all — it tests whatever was thrown — so "
            + "a bare generic exception name can never fill and is always rejected.",
            "def describe(x: object) -> None:\n"
            + "    if isinstance(x, list):  # which list? list[int]? list[str]?\n"
            + "        print(\"never\")",
            "Name the arguments the test needs, in the spelling that fits the site:\n"
            + "  * isinstance — `isinstance(x, list[object])`. `list[object]` matches what json.loads and "
            + "other object-typed producers build; a `list[int]` matches only a value constructed as "
            + "`list[int]`.\n"
            + "  * a class pattern — `case list[int](xs):` (or `case Box[int]():`). Explicit type arguments "
            + "in a pattern head are accepted.\n"
            + "  * a sequence pattern — `case list[int]([1, 2]):`, which tests the element type and then "
            + "matches the sequence.\n"
            + "  * a cast / except — `x as? Box[int]`, `except MyError[int]:`.\n"
            + "Or give the value a static type that determines the arguments — `b: Box[int] = ...` makes "
            + "`isinstance(b, Box)` and `case Box():` fill by themselves. Failing that, test against a "
            + "non-generic base class or interface all the parameterizations share, or model the cases as a "
            + "tagged union and use `match`.");

        Add(dict, DiagnosticCodes.Semantic.CallSyntaxOnlyReference, "Form must be called, not referenced", "Semantic",
            "Some forms exist only as call syntax and have no first-class value: 'isinstance' is a compile-time narrowing construct rather than a function, and a union variant constructor (Shape.Circle) names a case rather than a callable. Referencing one as a value is rejected deliberately, like Ok/Some (SPY0230) and generic function references (SPY0335). Python permits `g = isinstance`; Sharpy does not — see docs/deviations.yaml. A bare builtin type constructor reference (`f = dict`) looks similar but is NOT rejected: it is a value with no natural type, handled by the constructor-reference rules (SPY0342).",
            "g = isinstance  # cannot be used as a value\nmk = Shape.Circle",
            "Call the form directly (`isinstance(x, Circle)`, `Shape.Circle(5.0)`), "
            + "or wrap it in a lambda to pass it around:\n  g = lambda v: isinstance(v, Circle)\n"
            + "  mk = lambda r: Shape.Circle(r)");

        Add(dict, DiagnosticCodes.Semantic.AmbiguousCallableReference, "Ambiguous callable reference", "Semantic",
            "A function or method whose overloads take different numbers of arguments was referenced as a value, and nothing at the reference site says which overload was meant. Sharpy will not pick one for you: binding an arbitrary overload makes every later call through the binding fail an arity check against a signature you never chose. Sharpy overload sets that all take the same number of arguments (int, str, len) are unaffected. "
            + "A reflected .NET method group on a TYPE or INSTANCE receiver is refused in value position whatever its shape, same arity included: Math.abs is Abs(int), Abs(long), Abs(double) and six more, and a CLR method group has no Sharpy type to give the binding, so there is nothing to select without the call's arguments. Parentheses around a callee are not a value position — (Math.abs)(-1) is the call Math.abs(-1), and it runs. "
            + "This refusal is reached on every route, including extension methods: an EXTENSION method group referenced through a Sharpy receiver (xs.first_or_default, xs.select) or a static class (Enumerable.count) in value position is refused here too, the same as an instance or static method group — before this it leaked SPY0908/CS8917 (#1858). Call it, or wrap it in a lambda, which is the same cure this refusal steers to.",
            "xs: list[int] = [1, 2, 3]\ng = xs.pop  # pop() and pop(index) both exist\n\nfrom system import Math\nh = Math.abs  # a CLR method group; every overload takes one argument",
            "Call it directly (`xs.pop(0)`, `Math.abs(-1)`), annotate the target so one overload is "
            + "selected (`g: (int) -> int = xs.pop`), or wrap it in a lambda that pins the signature "
            + "(`g = lambda i: xs.pop(i)`, `h = lambda v: Math.abs(v)`).");

        Add(dict, DiagnosticCodes.Semantic.UnsupportedVariableArityTuple,
            "Variable-length tuple(iterable) is not supported", "Semantic",
            "Python's tuple(iterable) builds a tuple as long as the iterable. A Sharpy tuple's arity is "
            + "part of its type — tuple[int, str] lowers to a .NET ValueTuple with exactly two fields — "
            + "so a value whose length is only known at runtime has no tuple type to be given (Axiom 1 "
            + "over Axiom 2). This is a deliberate model limitation, not a missing annotation: no "
            + "explicit type argument makes the form work. Only this single-iterable-argument form is "
            + "rejected; tuple literals, explicitly parameterized construction, and tuple unpacking are "
            + "unaffected. When the argument is already a tuple, the conversion is simply redundant.",
            "def main() -> None:\n    xs: list[int] = [1, 2, 3]\n    t = tuple(xs)  # length of xs is a runtime value",
            "Use list(...) when the length is a runtime value, or a tuple literal when the arity is "
            + "known:\n  xs: list[int] = [1, 2, 3]\n  t: tuple[int, int, int] = (xs[0], xs[1], xs[2])\n"
            + "If the argument is already a tuple, drop the tuple(...) call.");

        Add(dict, DiagnosticCodes.Semantic.InvalidPipeTarget, "Invalid pipe target", "Semantic",
            "The right-hand side of a pipe operator (|>) is not a valid pipe target. The target must be a callable that accepts the piped value as its first argument.",
            "42 |> \"hello\"  # str is not a valid pipe target",
            "Pipe into a function:\n  42 |> str\n  items |> len");

        Add(dict, DiagnosticCodes.Semantic.InvalidSelfUsage, "Invalid 'self' usage", "Semantic",
            "'self' was used outside of an instance method or in an invalid context. 'self' is only available inside instance methods of a class.",
            "def free_function():\n    print(self.x)  # no self outside a class",
            "Move the code into a class method or pass the object as a parameter.");

        Add(dict, DiagnosticCodes.Semantic.InvalidNothingUsage, "Invalid 'Nothing' usage", "Semantic",
            "'Nothing' was used in an invalid context. Nothing is the bottom type and can only be used in specific type-level contexts.",
            "x: Nothing = 42",
            "Nothing is typically used as a return type for functions that never return:\ndef fail(msg: str) -> Nothing:\n    raise Error(msg)");

        Add(dict, DiagnosticCodes.Semantic.UnknownKeywordArgument, "Unknown keyword argument", "Semantic",
            "A keyword argument was passed to a function using a name that does not match any parameter. Check the function signature for the correct parameter names. When the callee declares a steer (a Core SharpyKeywordSteer fact), the message ends with it: str.format takes positional fields only, so \"{name}\".format(name=1) is steered to an f-string (f\"{name}\") or format_map({\"name\": 1}).",
            "def greet(name: str):\n    print(name)\n\ngreet(nme=\"Alice\")  # typo in 'name'",
            "Use the correct parameter name:\n  greet(name=\"Alice\")");

        Add(dict, DiagnosticCodes.Semantic.DuplicateArgument, "Duplicate argument", "Semantic",
            "The same argument was provided more than once in a function call, either as a duplicate keyword argument or as both a positional and keyword argument.",
            "greet(\"Alice\", name=\"Bob\")  # name supplied twice",
            "Remove the duplicate argument:\n  greet(name=\"Alice\")");

        Add(dict, DiagnosticCodes.Semantic.InvalidNullConditional, "Invalid null-conditional access", "Semantic",
            "The null-conditional operator (?.) was used on a type that is not nullable. This operator is only meaningful on Optional[T] types.",
            "x: int = 42\ny = x?.to_string()  # int is never null",
            "Use regular member access for non-nullable types:\n  y = x.to_string()");

        Add(dict, DiagnosticCodes.Semantic.CannotInferGenericType, "Cannot infer generic type argument", "Semantic",
            "The compiler cannot infer the type arguments for a generic type or function. Provide explicit type arguments.\n\n"
            + "This is also reported for an extension method whose written type arguments do not determine the "
            + "rest (#1163). An extension method's full type-argument vector includes the ones the receiver "
            + "supplies: lst.select[str] on a list[int] means Select<int, str>. When the written arguments "
            + "cannot be reconciled with the receiver — a contradicting argument, a count that does not add "
            + "up, or two candidate methods that disagree — the vector cannot be computed.",
            "items = []  # can't infer element type\nlst.where[str](lambda x: x > 1)  # receiver says int, not str",
            "Specify the type:\n  items: list[int] = []\n"
            + "For an extension method, write every type argument the method declares, or drop them all and "
            + "let them be inferred from the arguments:\n  lst.where(lambda x: x > 1)");

        Add(dict, DiagnosticCodes.Semantic.InvalidComprehension, "Invalid comprehension", "Semantic",
            "A list, set, or dict comprehension contains invalid syntax or type mismatches in its clauses.",
            "result: list[int] = [x for x in \"hello\"]  # str elements, not int",
            "Ensure the comprehension expression type matches the target type.");

        Add(dict, DiagnosticCodes.Semantic.InvalidTupleUnpacking, "Invalid tuple unpacking", "Semantic",
            "A tuple unpacking assignment has a mismatch between the number of variables and the number of tuple elements.",
            "a, b = (1, 2, 3)  # 2 targets, 3 values",
            "Match the number of variables to the tuple size:\n  a, b, c = (1, 2, 3)");

        Add(dict, DiagnosticCodes.Semantic.InvalidAutoVariable, "Invalid auto variable", "Semantic",
            "A variable declared with 'auto' type cannot have its type inferred from the initializer. The initializer expression's type is ambiguous or unresolvable.",
            null,
            "Add an explicit type annotation instead of using 'auto'.");

        Add(dict, DiagnosticCodes.Semantic.ConditionNotBoolean, "Condition is not boolean", "Semantic",
            "An expression used as a condition in an if, while, or similar statement does not evaluate to a boolean type. Conditions must be explicitly boolean in Sharpy. A comprehension filter or match guard reports this same code for a fixed-arity tuple: it has no falsy case to test, since every value of a given tuple[...] type has the same, statically-known truthiness.",
            "x: int = 42\nif x:  # int is not bool\n    print(\"truthy\")",
            "Use an explicit comparison:\nif x != 0:\n    print(\"non-zero\")\nFor a tuple, test len(t) or a specific element instead.");

        Add(dict, DiagnosticCodes.Semantic.InvalidRaise, "Invalid raise statement", "Semantic",
            "A raise statement is used incorrectly. Bare 'raise' can only be used inside an except block, and 'raise X' requires X to be an exception type. The same rules apply to 'raise X' as a match-expression arm body, and a match expression whose every arm raises is refused: it has no value to give.",
            "def foo():\n    raise  # bare raise outside except block",
            "Raise a specific exception:\n  raise ValueError(\"something went wrong\")\n\nOr use bare raise inside an except block:\n  try:\n      ...\n  except Exception as e:\n      raise");

        Add(dict, DiagnosticCodes.Semantic.InvalidMaybeExpression, "Invalid Maybe expression", "Semantic",
            "A Maybe expression is used incorrectly. Maybe wraps optional values and must be used with compatible types.",
            null,
            "Ensure the expression is compatible with the Maybe/Optional type pattern.");

        Add(dict, DiagnosticCodes.Semantic.InvalidNoneConstructor, "Invalid None constructor usage", "Semantic",
            "None was used in a context that requires a specific type. None can only be used where an Optional[T] type is expected.",
            "x: int = None  # int is not nullable",
            "Use Optional[T] for nullable types:\n  x: Optional[int] = None");

        Add(dict, DiagnosticCodes.Semantic.InvalidSomeConstructor, "Invalid Some constructor usage", "Semantic",
            "The Some() constructor for Optional types was used incorrectly. Some wraps a non-null value into an Optional.",
            "x: Optional[int] = Some(None)  # Some cannot wrap None",
            "Pass a non-null value to Some:\n  x: Optional[int] = Some(42)");

        Add(dict, DiagnosticCodes.Semantic.InvalidOkErrConstructor, "Invalid Ok/Err constructor usage", "Semantic",
            "An Ok() or Err() constructor for Result types was used incorrectly. Ok wraps a success value and Err wraps an error value.",
            null,
            "Ensure Ok/Err is used with compatible Result[T, E] types.");

        Add(dict, DiagnosticCodes.Semantic.MissingMethodBody, "Missing method body", "Semantic",
            "A non-abstract method in a class or struct is missing its body. Only abstract methods and interface methods can omit the body.",
            "class Foo:\n    def bar(self) -> int:",
            "Add a method body:\nclass Foo:\n    def bar(self) -> int:\n        return 42\n\nOr mark the method as abstract:\nabstract class Foo:\n    def bar(self) -> int: ...");

        Add(dict, DiagnosticCodes.Semantic.InvalidOverride, "Invalid override", "Semantic",
            "A method override is invalid. The overriding method must match the signature of the base class method in parameter types and return type.",
            "class Base:\n    def foo(self) -> int:\n        return 1\n\nclass Sub(Base):\n    def foo(self) -> str:  # return type mismatch\n        return \"hello\"",
            "Match the base class method signature:\nclass Sub(Base):\n    def foo(self) -> int:\n        return 2");

        Add(dict, DiagnosticCodes.Semantic.MissingParameterAnnotation, "Missing parameter type annotation", "Semantic",
            "A function parameter is missing its type annotation. All parameters in Sharpy must have explicit type annotations.",
            "def add(a, b) -> int:\n    return a + b",
            "Add type annotations to all parameters:\ndef add(a: int, b: int) -> int:\n    return a + b");

        Add(dict, DiagnosticCodes.Semantic.InvalidDefaultValue, "Invalid default value", "Semantic",
            "A parameter's default value is not compatible with its declared type.",
            "def greet(name: int = \"hello\"):\n    print(name)",
            "Ensure the default value matches the parameter type:\ndef greet(name: str = \"hello\"):\n    print(name)");

        Add(dict, DiagnosticCodes.Semantic.InterfaceMethodBody, "Interface method has body", "Semantic",
            "An interface method was defined with a body. Interface methods must be abstract (no implementation).",
            "interface Printable:\n    def display(self) -> str:\n        return \"hello\"  # not allowed",
            "Remove the body and use ... (ellipsis) for abstract methods:\ninterface Printable:\n    def display(self) -> str: ...");

        Add(dict, DiagnosticCodes.Semantic.UninitializedStructField, "Uninitialized struct field", "Semantic",
            "A struct field does not have a default value and is not initialized in the constructor. Struct fields must be initialized.",
            "struct Point:\n    x: int\n    y: int\n    z: int  # no default, not set in __init__",
            "Provide a default value or ensure all fields are set in the constructor:\nstruct Point:\n    x: int = 0\n    y: int = 0\n    z: int = 0");

        Add(dict, DiagnosticCodes.Semantic.InvalidEnumValue, "Invalid enum value", "Semantic",
            "An enum member has an invalid value. Enum values must be constant expressions of the correct type.",
            "enum Status:\n    ACTIVE = some_function()  # not a constant",
            "Use a constant value:\nenum Status:\n    ACTIVE = 1\n    INACTIVE = 0");

        Add(dict, DiagnosticCodes.Semantic.InvalidFunctionType, "Invalid function type", "Semantic",
            "A function type annotation is invalid. Function types must use the Callable syntax with proper parameter and return types.",
            "f: int -> str = ...  # invalid syntax",
            "Use Callable syntax:\n  f: Callable[[int], str] = my_func");

        Add(dict, DiagnosticCodes.Semantic.UnrecognizedStatementType, "Unrecognized statement type in type checker", "Semantic",
            "The type checker encountered a statement type that it does not have a handler for. " +
            "This is a compiler bug — the type checker is missing a case for this AST node type, " +
            "which means the statement was not type-checked.",
            null,
            "Report this error at https://github.com/antonsynd/sharpy/issues with the .spy file that triggered it.");

        Add(dict, DiagnosticCodes.Semantic.UnrecognizedExpressionType, "Unrecognized expression type in type checker", "Semantic",
            "The type checker encountered an expression type that it does not have a handler for. " +
            "The expression was assigned the Unknown type, which passes all type checks and may mask errors. " +
            "This is a compiler bug — the type checker is missing a case for this AST node type.",
            null,
            "Report this error at https://github.com/antonsynd/sharpy/issues with the .spy file that triggered it.");

        Add(dict, DiagnosticCodes.Semantic.TuplePatternLengthMismatch, "Tuple pattern length mismatch", "Semantic",
            "A tuple pattern in a match statement has a different number of elements than the scrutinee tuple type. The pattern must have exactly the same number of elements as the tuple being matched.",
            "def main():\n    t = (1, 2, 3)\n    match t:\n        case (a, b):  # 2 elements vs 3\n            pass",
            "Ensure the pattern has the same number of elements as the tuple:\nmatch t:\n    case (a, b, c):\n        print(a, b, c)");

        Add(dict, DiagnosticCodes.Semantic.TupleIndexOutOfRange, "Tuple index out of range", "Semantic",
            "A tuple was indexed with a constant integer that is greater than or equal to the number of elements in the tuple. Tuple indices are zero-based, so for a tuple with N elements, valid indices are 0 through N-1.",
            "def main():\n    t = (1, 2, 3)\n    print(t[3])  # only indices 0, 1, 2 are valid",
            "Use a valid index within range:\ndef main():\n    t = (1, 2, 3)\n    print(t[2])  # last element");

        Add(dict, DiagnosticCodes.Semantic.TupleNegativeIndex, "Negative tuple index", "Semantic",
            "A tuple was indexed with a negative integer. Unlike Python lists, Sharpy tuples do not support negative indexing because tuple access is resolved at compile time to specific .ItemN fields.",
            "def main():\n    t = (1, 2, 3)\n    print(t[-1])  # negative index not supported",
            "Use a positive index instead:\ndef main():\n    t = (1, 2, 3)\n    print(t[2])  # last element");

        // ── Semantic errors: Return and control flow (SPY0260-SPY0279) ──

        Add(dict, DiagnosticCodes.Semantic.MissingReturnValue, "Missing return value", "Semantic",
            "A return statement in a function with a non-void return type is missing the return value. Functions that declare a return type must return a value of that type.",
            "def square(x: int) -> int:\n    return  # missing value",
            "Return a value matching the declared type:\ndef square(x: int) -> int:\n    return x * x");

        Add(dict, DiagnosticCodes.Semantic.MissingReturnType, "Missing return type annotation", "Semantic",
            "A function definition is missing its return type annotation. Sharpy requires explicit return types on all functions. Use -> None for functions that don't return a value.",
            "def greet(name: str):\n    print(f\"Hello, {name}\")",
            "Add a return type:\ndef greet(name: str) -> None:\n    print(f\"Hello, {name}\")");

        Add(dict, DiagnosticCodes.Semantic.ReturnOutsideFunction, "Return outside function", "Semantic",
            "A return statement was used outside of a function body. Return can only be used inside functions and methods.",
            "return 42  # at module level",
            "Move the return inside a function:\ndef main():\n    return 42");

        Add(dict, DiagnosticCodes.Semantic.BreakOutsideLoop, "Break outside loop", "Semantic",
            "A break statement was used outside of a for or while loop. Break can only be used inside loop bodies.",
            "def main():\n    break  # not inside a loop",
            "Move the break inside a loop, or use return to exit a function.");

        Add(dict, DiagnosticCodes.Semantic.ContinueOutsideLoop, "Continue outside loop", "Semantic",
            "A continue statement was used outside of a for or while loop. Continue can only be used inside loop bodies.",
            "def main():\n    continue  # not inside a loop",
            "Move the continue inside a loop.");

        Add(dict, DiagnosticCodes.Semantic.YieldOutsideFunction, "Yield outside function", "Semantic",
            "A yield statement was used outside of a function body. Yield can only be used inside function definitions to create generator functions.",
            "yield 42  # not inside a function",
            "Move the yield inside a function definition:\ndef gen():\n    yield 42");

        Add(dict, DiagnosticCodes.Semantic.NotAllPathsReturn, "Not all paths return a value", "Semantic",
            "A function declared with a non-void return type has execution paths that do not return a value. All possible paths through the function must end with a return statement.",
            "def abs_val(x: int) -> int:\n    if x >= 0:\n        return x\n    # missing return for x < 0",
            "Ensure all paths return a value:\ndef abs_val(x: int) -> int:\n    if x >= 0:\n        return x\n    return -x");

        Add(dict, DiagnosticCodes.Semantic.YieldWithReturn, "Yield with return value in generator", "Semantic",
            "A generator function (one that uses yield) cannot also use 'return' with a value. Use yield to produce values and bare 'return' to stop the generator.",
            "def gen() -> int:\n    yield 1\n    return 42  # cannot return a value",
            "Use bare return to stop the generator:\ndef gen() -> int:\n    yield 1\n    return  # stops iteration");

        Add(dict, DiagnosticCodes.Semantic.YieldInNext, "Yield in __next__ method", "Semantic",
            "The __next__ method cannot contain yield statements. Use __iter__ for generator-based iteration, or implement __next__ as an explicit iterator (with return).",
            "class MyIter:\n    def __next__(self) -> int:\n        yield 1  # not allowed",
            "Use __iter__ for generators:\nclass MyIter:\n    def __iter__(self) -> int:\n        yield 1\n        yield 2");

        Add(dict, DiagnosticCodes.Semantic.GeneratorIterConflict, "Generator __iter__ conflicts with __next__", "Semantic",
            "A class cannot have both a generator __iter__ (using yield) and a __next__ method. Choose either the generator pattern (yield in __iter__) or the explicit iterator pattern (__next__ with return).",
            "class Bad:\n    def __iter__(self) -> int:\n        yield 1\n    def __next__(self) -> int:\n        return 0",
            "Choose one pattern:\nclass GenIter:\n    def __iter__(self) -> int:\n        yield 1\n        yield 2");

        Add(dict, DiagnosticCodes.Semantic.YieldInTryExcept,
            "Yield in try/except block", "Semantic",
            "A 'yield' statement cannot appear inside a 'try' block that has 'except' handlers. " +
            "This is a .NET restriction: the CLR does not support yield return inside try-catch. " +
            "Move the yield outside the try/except block or use try/finally instead.",
            "def gen() -> int:\n    try:\n        yield 1  # not allowed\n    except Exception as e:\n        pass",
            "Move yield outside try/except:\ndef gen() -> int:\n    yield 1\n    try:\n        risky_operation()\n    except Exception as e:\n        handle_error(e)");

        Add(dict, DiagnosticCodes.Semantic.YieldInCatchHandler,
            "Yield in except handler", "Semantic",
            "A 'yield' statement cannot appear inside an 'except' handler. " +
            "This is a .NET restriction: the CLR does not support yield return inside catch blocks (CS1631). " +
            "Move the yield outside the except handler.",
            "def gen() -> int:\n    try:\n        pass\n    except Exception as e:\n        yield 1  # not allowed",
            "Move yield outside the except handler:\ndef gen() -> int:\n    try:\n        risky_operation()\n    except Exception as e:\n        handle_error(e)\n    yield 1");

        Add(dict, DiagnosticCodes.Semantic.YieldInFinallyBlock,
            "Yield in finally block", "Semantic",
            "A 'yield' statement cannot appear inside a 'finally' block. " +
            "This is a .NET restriction: the CLR does not support yield return inside finally blocks (CS1625). " +
            "Move the yield outside the finally block.",
            "def gen() -> int:\n    try:\n        pass\n    finally:\n        yield 1  # not allowed",
            "Move yield outside the finally block:\ndef gen() -> int:\n    yield 1\n    try:\n        risky_operation()\n    finally:\n        cleanup()");

        Add(dict, DiagnosticCodes.Semantic.AwaitOutsideAsync,
            "Await outside async function", "Semantic",
            "The 'await' keyword can only be used inside functions declared with 'async def'. " +
            "Regular functions and lambdas cannot use 'await'.",
            "def fetch() -> str:\n    return await get_data()  # not async",
            "Declare the function as async:\nasync def fetch() -> str:\n    return await get_data()");

        Add(dict, DiagnosticCodes.Semantic.InvalidAwaitOperand,
            "Cannot await non-Task type", "Semantic",
            "The 'await' keyword can only be used with expressions that return a Task type. " +
            "The operand must be a call to an async function or an expression that produces a Task.",
            "async def run():\n    x: int = await 42  # int is not awaitable",
            "Await an async function call:\nasync def run():\n    x: int = await get_value()");

        // ── Semantic errors: Class and inheritance (SPY0280-SPY0299) ────

        Add(dict, DiagnosticCodes.Semantic.AbstractInstantiation, "Cannot instantiate a type that has no construction", "Semantic",
            "An attempt was made to construct a type that has none. Five kinds have no construction: "
            + "an abstract class and a union type name (both of which can only be subclassed or "
            + "constructed through a variant), an interface, an enum, and a delegate type. A Sharpy "
            + "delegate is a named function TYPE — you assign a compatible function or lambda to it "
            + "(`cb: Cb = handler`), there is no `Cb(handler)` spelling. The message names which "
            + "kind it found. This is the same constructibility rule SPY0346 applies to the type's "
            + "NAME used as a value; a kind cannot be refused at a reference and accepted at a call.",
            "@abstract\nclass Shape:\n    def area(self) -> float: ...\n\n"
            + "interface IDrawable:\n    def draw(self) -> None: ...\n\n"
            + "enum Color:\n    RED = 1\n\n"
            + "def main():\n"
            + "    s = Shape()      # abstract\n"
            + "    d = IDrawable()  # an interface has no constructor\n"
            + "    c = Color()      # an enum names its members",
            "Construct a concrete type instead:\n"
            + "  class Circle(Shape):\n"
            + "      def __init__(self):\n          pass\n"
            + "      @override\n      def area(self) -> float:\n          return 3.0\n"
            + "For an enum, a member is the value you want: `c: Color = Color.RED`.\n"
            + "For a union, construct one of its variants: `s: Shape = Shape.Circle(2.0)`.\n"
            + "For a delegate, assign a compatible callable: `cb: Cb = handler`.");

        Add(dict, DiagnosticCodes.Semantic.InvalidInheritance, "Invalid inheritance", "Semantic",
            "A class attempted to inherit from a type that cannot be used as a base class. For example, inheriting from a struct, enum, or sealed class.",
            "struct Point:\n    x: int\n    y: int\n\nclass Point3D(Point):  # cannot inherit from struct\n    z: int",
            "Use class inheritance only with other classes, or use composition instead.");

        Add(dict, DiagnosticCodes.Semantic.IncompatibleOverride, "Incompatible method override", "Semantic",
            "A method in a subclass overrides a base class method but with an incompatible signature. The parameter types and return type must be compatible with the base method.",
            "class Base:\n    def process(self, x: int) -> str:\n        return str(x)\n\nclass Sub(Base):\n    def process(self, x: str) -> int:  # incompatible\n        return 0",
            "Match the base method's signature:\nclass Sub(Base):\n    def process(self, x: int) -> str:\n        return f\"value: {x}\"");

        Add(dict, DiagnosticCodes.Semantic.AccessViolation, "Access violation", "Semantic",
            "Code attempted to access a member that is not accessible from the current context. Members prefixed with _ are protected (accessible in subclasses), and members prefixed with __ are private (accessible only within the defining class).",
            "class Secret:\n    __key: str = \"hidden\"\n\ns = Secret()\nprint(s.__key)  # private access",
            "Use a public method to expose the value, or change the access level.");

        Add(dict, DiagnosticCodes.Semantic.SuperOutsideClass, "super() outside class", "Semantic",
            "The super() call was used outside of a class method. super() is only valid inside instance methods of a class that has a base class.",
            "def foo():\n    super().__init__()  # not in a class",
            "Use super() only inside a class method:\nclass Sub(Base):\n    def __init__(self):\n        super().__init__()");

        Add(dict, DiagnosticCodes.Semantic.SuperNoParent, "super() in class without parent", "Semantic",
            "super() was called in a class that does not have a base class. super() is only meaningful in classes that inherit from another class.",
            "class Root:\n    def __init__(self):\n        super().__init__()  # Root has no parent",
            "Remove the super() call or add a base class:\nclass Root(Base):\n    def __init__(self):\n        super().__init__()");

        Add(dict, DiagnosticCodes.Semantic.DuplicateClass, "Duplicate class definition", "Semantic",
            "A class name was defined more than once in the same scope. Each class name must be unique.",
            "class Foo:\n    x: int\n\nclass Foo:  # duplicate\n    y: str",
            "Rename one of the classes or merge them into a single definition.");

        Add(dict, DiagnosticCodes.Semantic.InvalidSuperUsage, "Invalid super() usage", "Semantic",
            "super() was used in an invalid way. super() must be called as a function and used to access base class methods.",
            "class Sub(Base):\n    def foo(self):\n        x = super  # not called as a function",
            "Call super() as a function:\nclass Sub(Base):\n    def foo(self):\n        super().foo()");

        Add(dict, DiagnosticCodes.Semantic.ConstructorInitializerNotFirst, "Constructor chaining call is not the first statement", "Semantic",
            "A constructor's chaining call, super().__init__(...) or self.__init__(...), runs as the C# "
            + "constructor initializer (': base(...)' / ': this(...)'), before every statement of the body. "
            + "A statement written ahead of the call would therefore run after it, so the call must be the "
            + "first statement of the constructor (a docstring may precede it), written once, as a statement of "
            + "its own: not inside control flow and not inside an expression (a lambda, a conditional "
            + "expression, an assignment). The rule and the code are the same for super().__init__(...) and "
            + "self.__init__(...). Moving the call first keeps the program's meaning when the statements ahead "
            + "of it do not touch what the chained constructor reads or writes; when they do (both write the same "
            + "field, say), the write that wins changes, so decide which one you mean. If an argument needs a value "
            + "computed ahead of the call, compute it inside the argument expression (or in a @static helper).",
            "class Base:\n    size: int\n    def __init__(self, size: int):\n        self.size = size\n\n"
            + "class Child(Base):\n    label: str\n    def __init__(self, items: list[int], label: str):\n"
            + "        self.label = label\n        n = len(items)\n        super().__init__(n)  # two statements precede the call",
            "Move the call first and compute its argument in place:\nclass Child(Base):\n    label: str\n"
            + "    def __init__(self, items: list[int], label: str):\n        super().__init__(len(items))\n"
            + "        self.label = label");

        Add(dict, DiagnosticCodes.Semantic.CircularInheritance, "Circular inheritance detected", "Semantic",
            "A class or interface inherits from itself through its inheritance chain, creating a cycle. " +
            "For example, class A extends B and class B extends A, or interface IA extends IB and IB extends IA.",
            "class A(B):\n    pass\n\nclass B(A):\n    pass",
            "Break the cycle by removing one of the inheritance relationships or restructuring the type hierarchy.");

        Add(dict, DiagnosticCodes.Semantic.InstanceFieldViaTypeName,
            "Instance member accessed via type name",
            "Semantic",
            "An instance member — a field, a property or a method — is being accessed through the type name " +
            "(e.g., ClassName.field) rather than through an instance. Only static and const members can be " +
            "accessed via the type name. Every spelling of the type is refused alike: the bare name, a " +
            "constructed generic reference (G[int].field), a nested type under one (G[int].Inner.field), and " +
            "a type alias for one (type A = G[int] then A.field).",
            "class Config:\n    timeout: int = 30\n\ndef main():\n    t = Config.timeout  # error: timeout is an instance field",
            "Mark the field as @static if it should be shared across instances:\nclass Config:\n    @static\n    timeout: int = 30\n\n" +
            "Or use an instance:\ndef main():\n    c = Config()\n    t = c.timeout");

        Add(dict, DiagnosticCodes.Semantic.MaybeOnUnconstrainedTypeParameter,
            "'maybe' on unconstrained generic type parameter",
            "Semantic",
            "The 'maybe' operator cannot be used with an unconstrained generic type parameter because " +
            "Optional.From<T> has separate overloads for reference types (where T : class) and value types " +
            "(where T : struct). When T is unconstrained, the compiler cannot determine which overload to use.",
            "def wrap[T](value: T | None) -> T?:\n    return maybe value  # error: T is unconstrained",
            "Constrain the type parameter or use a different pattern to handle the optional value.");

        // ── Semantic errors: Import (SPY0300-SPY0319) ───────────────────

        Add(dict, DiagnosticCodes.Semantic.ModuleNotFound, "Module not found", "Semantic",
            "An import statement references a module that could not be found. The compiler searches the current directory, configured module paths, and standard library paths.",
            "from utils import helper  # utils.spy not found",
            "Ensure the module file exists and is in a searchable path. Use --module-path to add search directories.");

        Add(dict, DiagnosticCodes.Semantic.ImportError, "Import error", "Semantic",
            "A symbol requested in a from-import statement was not found in the target module. The module exists but does not export the specified name.",
            "from math_utils import nonexistent_func",
            "Check the module's exported symbols. Make sure the name is spelled correctly and is public (not prefixed with _ or __).");

        Add(dict, DiagnosticCodes.Semantic.CircularImport, "Circular import", "Semantic",
            "Two or more modules import each other, creating a cycle. Module A imports from B, and B (directly or indirectly) imports from A.",
            "# a.spy\nfrom b import foo\n\n# b.spy\nfrom a import bar",
            "Break the cycle by:\n  1. Moving shared code to a third module\n  2. Restructuring the dependency graph\n  3. Using lazy imports where possible");

        Add(dict, DiagnosticCodes.Semantic.CircularImportStubError, "Circular import stub error", "Semantic",
            "Only type declarations (class, struct, interface, enum) can be imported from modules involved in a circular dependency. Non-type symbols like functions or variables require the full module to be loaded, which is impossible during a cycle.",
            "# a.spy\nfrom b import some_function  # Error: some_function is not a type\n\n# b.spy\nfrom a import MyClass  # OK: MyClass is a type declaration",
            "Move the non-type symbol to a third module that both can import, or restructure to break the cycle.");

        Add(dict, DiagnosticCodes.Semantic.CircularImportRuntimeUsage, "Circular import runtime usage", "Semantic",
            "A type imported from a circular dependency can only be used in type annotations, not at runtime. Constructor calls, static method access, and other runtime usage require the full type definition, which is not available during a cycle.",
            "from other import MyType\n\nx: MyType  # OK: type annotation\ny = MyType()  # Error: runtime usage",
            "Move the type to a non-circular import, or restructure your modules to break the dependency cycle.");

        Add(dict, DiagnosticCodes.Semantic.CircularImportBaseClass, "Circular import base class", "Semantic",
            "A type from a circular import cannot be used as a base class. Base types require full type information (fields, methods, layout) at compile time, which is not available for types from circular dependencies.",
            "from other import Base\n\nclass Child(Base):  # Error: Base is from a circular import\n    pass",
            "Move the base class to a module that does not participate in the cycle, or restructure the dependency graph.");

        Add(dict, DiagnosticCodes.Semantic.ModuleLoadError, "Module load error", "Semantic",
            "A module was found but could not be loaded, typically due to syntax errors in the module's source file.",
            null,
            "Fix the errors in the imported module first, then retry the compilation.");

        Add(dict, DiagnosticCodes.Semantic.ImportOutsideCompilation, "Imported module is not a project source", "Semantic",
            "An import resolved to a .spy file that the compilation does not compile. A .spyproj compiles only the files its <SpyFile> items list, " +
            "but an import is also resolved through the importing file's directory, the module root, each <ModulePath> or -m search path, and the project directory, " +
            "so it can name a file outside that list. The error names the file the import resolved to.",
            "# app.spyproj lists <SpyFile Include=\"main.spy\" /> and <ModulePath Include=\"mods\" />\n" +
            "from helper import answer  # resolves to mods/helper.spy, which is not a source",
            "List the file as a source of the project (<SpyFile Include=\"mods/helper.spy\" />, or a glob that covers it), or remove the import.");

        Add(dict, DiagnosticCodes.Semantic.AssemblyNotFound, "Assembly not found", "Semantic",
            "A .NET assembly referenced in an import could not be found. The compiler searches configured assembly paths.",
            "import SomeLibrary  # .NET assembly not found",
            "Ensure the assembly DLL is available and the assembly search path is configured correctly.");

        Add(dict, DiagnosticCodes.Semantic.AssemblyLoadError, "Assembly load error", "Semantic",
            "A .NET assembly was found but could not be loaded, typically due to version incompatibility or missing dependencies.",
            null,
            "Check the assembly's target framework compatibility and ensure all dependencies are available.");

        // ── Semantic errors: Protocol and operator (SPY0320-SPY0339) ────

        Add(dict, DiagnosticCodes.Semantic.ProtocolMissingMethod, "Protocol method not implemented", "Semantic",
            "Reported in two situations. (1) A class claims to implement an interface (protocol) but is missing one or more required methods — all interface methods must be implemented. "
            + "(2) A protocol operation is applied to a type that does not support it: iterating a non-iterable (missing __iter__), indexing a type without __getitem__, "
            + "or slicing a type that does not support slicing. Slicing is supported by list, str, bytes, array, ndarray and tuple (with constant bounds); dict/set have no slice protocol. "
            + "A loose `T | None` receiver answers every protocol operation its payload answers, so it is never the reason for this error; a strict `T?` is refused with SPY0326 instead, which names narrowing and unwrapping as the remedies.",
            "interface Printable:\n    def display(self) -> str: ...\n\nclass Foo(Printable):  # missing display()\n    x: int\n\n# Protocol-operation face:\nd: dict[str, int] = {\"a\": 1}\nfirst = d[0:2]  # dict does not support slicing",
            "Implement all required methods:\nclass Foo(Printable):\n    x: int\n    def display(self) -> str:\n        return str(self.x)\n\nFor a protocol operation, use a type that supports it — e.g. slice a list of the dict's items:\nfirst = list(d.items())[0:2]");

        Add(dict, DiagnosticCodes.Semantic.InvalidOperatorSignature, "Invalid operator signature", "Semantic",
            "An operator overload method has an incorrect signature. Operator methods must follow specific parameter and return type conventions.",
            "class Vec:\n    def __add__(self) -> Vec:  # missing 'other' parameter\n        return self",
            "Use the correct operator signature:\nclass Vec:\n    def __add__(self, other: Vec) -> Vec:\n        return Vec()");

        Add(dict, DiagnosticCodes.Semantic.InvalidDecoratorUsage, "Invalid decorator usage", "Semantic",
            "A decorator was used in an invalid context or with invalid arguments. Check that the decorator is appropriate for the target (function, method, or class). "
            + "The most common instance is @staticmethod or @classmethod: Sharpy has no such decorators, because a method without a 'self' parameter is already static (#821). "
            + "'@static' is the optional marker for such a member, and it is refused on a method, property accessor or event accessor whose first parameter is 'self' — 'self' makes it an instance member (#2026).",
            "class Counter:\n    @staticmethod  # not supported: dropping 'self' is what makes it static\n    def zero() -> int:\n        return 0",
            "Remove the decorator (and the 'self' parameter, if the method has one):\nclass Counter:\n    def zero() -> int:\n        return 0\n\n'@static' may mark a member without 'self' but is optional; never combine it with 'self'.");

        // SPY0323 RETIRED (#1717): superseded by SPY0607 (InterfaceInstantiationGate).
        Add(dict, DiagnosticCodes.Semantic.ConflictingSynthesizedInterface,
            "Conflicting synthesized interface (retired)",
            "Semantic",
            "This diagnostic is retired. Conflicting generic interface instantiations — whether " +
            "from explicit declarations, inherited interfaces, or dunder-synthesized interfaces — " +
            "are now detected by SPY0607 (InterfaceInstantiationGate), which walks the full " +
            "interface closure before materialization. SPY0323 is reserved and never reused.",
            "class Base:\n    def __eq__(self, other: str) -> bool:\n        return False\n\n" +
            "class Derived(Base):\n    def __eq__(self, other: int) -> bool:  # now SPY0607\n        return False",
            "No action needed — this diagnostic is no longer emitted. See SPY0607.");

        Add(dict, DiagnosticCodes.Semantic.WithNotDisposable,
            "Type not usable in with statement",
            "Semantic",
            "The expression used in a 'with' statement must either implement IDisposable (for .NET types) " +
            "or define __enter__/__exit__ methods (for Sharpy context manager protocol). " +
            "For 'async with', the type must implement IAsyncDisposable or define __aenter__/__aexit__ methods.",
            "class Foo:\n    pass\n\ndef main():\n    with Foo() as f:\n        print(f)",
            "Either implement IDisposable on the class, or add __enter__ and __exit__ methods for the context manager protocol.");

        Add(dict, DiagnosticCodes.Semantic.InterfaceMethodNotImplemented,
            "Interface method not implemented",
            "Semantic",
            "A class or struct declares that it implements an interface but does not provide an implementation " +
            "for one or more of the interface's abstract methods. All abstract methods from all implemented " +
            "interfaces (including base interfaces) must be implemented unless the class is abstract.",
            "interface Drawable:\n    def draw(self) -> str:\n        ...\n\nclass Circle(Drawable):\n    pass",
            "Add the missing method implementation:\nclass Circle(Drawable):\n    def draw(self) -> str:\n        return \"circle\"");

        Add(dict, DiagnosticCodes.Semantic.OptionalRequiresNarrowing,
            "Optional requires narrowing",
            "Semantic",
            "A strict Optional value (T?) was used directly in a protocol operation such as len(), " +
            "membership testing (in), indexing, iteration, slicing, MEMBER ACCESS, or CALLING it " +
            "directly (#1855: member access and calls report this same code, replacing their own " +
            "prior vocabularies — SPY0229/SPY0230 — for the identical mistake). An Optional may be " +
            "None, so it must be narrowed (if x is not None:) or unwrapped (x.unwrap()) before the " +
            "underlying value's protocol, member, or call is available. This is distinct from a " +
            "genuinely missing protocol/member (SPY0320/SPY0203).",
            "def main() -> None:\n    s: str? = Some(\"hello\")\n    print(len(s))  # s may be None",
            "Narrow or unwrap the Optional first:\n    if s is not None:\n        print(len(s))");

        Add(dict, DiagnosticCodes.Semantic.TupleNonConstantIndex,
            "Tuple index must be a constant",
            "Semantic",
            "A tuple was indexed with a non-constant value (e.g. a variable). Tuples are " +
            "heterogeneous — each position can hold a different type — so the element type must be " +
            "known at compile time. A C# ValueTuple also has no runtime indexer; indexing is lowered " +
            "to .ItemN, which requires a literal index.",
            "def main() -> None:\n    t: tuple[int, str] = (1, \"a\")\n    i: int = 0\n    print(t[i])  # i is not a constant",
            "Use a literal index (print(t[0])), unpack the tuple (a, b = t), or use a list[T] " +
            "if you genuinely need dynamic indexing.");

        Add(dict, DiagnosticCodes.Semantic.IntegerPowerOverflow,
            "Integer exponentiation overflows a 64-bit integer",
            "Semantic",
            "A constant integer power (base ** exponent) was constant-folded at compile time and its " +
            "result does not fit a 64-bit integer. Per Axiom 1, Sharpy integers are fixed-width (.NET " +
            "int/long) rather than Python's arbitrary precision, so the overflow is reported at compile " +
            "time instead of silently producing a truncated or lossy value.",
            "def main() -> None:\n    x = 10 ** 50  # exceeds the range of long",
            "Use a floating-point base to get an (approximate) double result (10.0 ** 50), or " +
            "restructure the computation so intermediate values stay within long range.");

        Add(dict, DiagnosticCodes.Semantic.ConstantIntegerOverflow,
            "Constant integer arithmetic overflows its result type",
            "Semantic",
            "A constant integer +, - or * expression was evaluated at compile time and its exact " +
            "result does not fit the type the expression has. Per Axiom 1, Sharpy integers are " +
            "fixed-width (.NET int/long) rather than Python's arbitrary precision. The type is not " +
            "widened to fit: 'int * int' is 'int' whether its operands are literals or variables, " +
            "so a constant never types differently from the same expression written with " +
            "variables. Note the deliberate asymmetry with the runtime: with variable operands the " +
            "same overflow wraps silently under .NET's unchecked default, exactly as in C#, where " +
            "constant overflow is an error (CS0220) while the runtime wraps.",
            "def main() -> None:\n    print(3794 * 1973 * 948)  # 7096312776 does not fit int",
            "Annotate an operand as 'long' so the whole expression is computed as 'long':\n" +
            "    print(3794L * 1973 * 948)  # 7096312776\nOr bind one operand to a 'long' first " +
            "(a: long = 3794; print(a * 1973 * 948)). If the value genuinely exceeds 64 bits, " +
            "restructure the computation.");

        Add(dict, DiagnosticCodes.Semantic.NegativeConstantShiftCount,
            "Shift count is a negative constant",
            "Semantic",
            "A '<<' or '>>' was written with a constant negative count. The two languages disagree " +
            "about what that means and neither answer is the obvious one: CPython raises " +
            "ValueError, while .NET masks the count to the left operand's width — 5 bits for int, " +
            "6 for long — so '1 << -1' is really '1 << 31' and evaluates to -2147483648, and " +
            "'256 >> -1' is 0. Because the count is a constant, the compiler can see the mistake " +
            "and says so instead of emitting a silently different computation. A count that is only " +
            "known at runtime keeps .NET's masking (Axiom 1) and is catalogued in " +
            "docs/deviations.yaml.",
            "def main() -> None:\n    print(1 << -1)  # masks to '1 << 31' -> -2147483648",
            "Shift the other way with a positive count: '256 >> 1' instead of '256 << -1'. If the " +
            "count is computed, check its sign before shifting.");

        Add(dict, DiagnosticCodes.Semantic.BuiltinsNoneLiteral,
            "'None' is a literal, not a member of builtins",
            "Semantic",
            "'None' is a language literal — it is not callable, subscribable, or importable " +
            "from the builtins module. CPython raises a SyntaxError for 'builtins.None' because " +
            "None is a keyword, not a module attribute. Use the bare 'None' literal instead.",
            "import builtins\nx = builtins.None  # error: None is a literal",
            "Use the bare literal:\nx: int? = None");

        Add(dict, DiagnosticCodes.Semantic.BuiltinExceptionClrMemberRefused,
            "CLR-only member refused on a builtin exception",
            "Semantic",
            "Builtin exception types (ValueError, KeyError, TypeError, etc.) present Python's " +
            "exception surface — members inherited from System.Exception and other .NET base " +
            "classes are not part of it and do not resolve. For the exception message, use " +
            "str(e). Types that are not builtin exceptions (imported CLR types, user classes) " +
            "are unaffected.",
            "try:\n    raise ValueError(\"boom\")\nexcept ValueError as e:\n    print(e.message)  # error: not part of the Python surface",
            "Use str(e) to get the message:\ntry:\n    raise ValueError(\"boom\")\nexcept ValueError as e:\n    print(str(e))");

        Add(dict, DiagnosticCodes.Semantic.IsTypeTestRetired,
            "'is' used as a type test (retired)",
            "Semantic",
            "'is' compares references (identity), not types. In CPython, 'a is Dog' is False " +
            "(identity comparison), not a type test — Sharpy's previous type-test reading was a " +
            "silent Python divergence. To test whether a value has a given type, use isinstance: " +
            "'isinstance(x, Dog)'. The negated form 'x is not TypeName' was never a type test in " +
            "Sharpy (it is parsed as an identity comparison against a bare type reference, which " +
            "draws its own diagnostic). 'x is None' and 'x is not None' are unaffected — None is " +
            "not a type name. Neither is an enum member: 'x is Color.RED' is an identity comparison " +
            "against the member and compiles, while 'x is Color' names the enum type and is this error.",
            "if x is Dog:  # error: 'is' compares references, not types\n    print(x.name)",
            "Use isinstance to test types:\nif isinstance(x, Dog):\n    print(x.name)");

        Add(dict, DiagnosticCodes.Semantic.VoidComparisonOperand,
            "Void-returning call used as a comparison operand",
            "Semantic",
            "A call to a function that returns None was used as an operand of == or !=. The call " +
            "has no value to compare, so the comparison is almost certainly a bug. Python would " +
            "evaluate the call and compare its None result, but per Axiom 3 Sharpy rejects this at " +
            "compile time instead of silently comparing against nothing (the None literal itself " +
            "remains valid: x == None is a null check).",
            "def f() -> None:\n    print(\"side effect\")\n\ndef main() -> None:\n    s: str = \"hello\"\n    if s == f():  # f() has no value\n        pass",
            "Call the function as a statement, then compare separately:\n    f()\n    if s == None:\n        pass");

        Add(dict, DiagnosticCodes.Semantic.VoidMatchScrutinee,
            "Void-returning call used as a match scrutinee",
            "Semantic",
            "A call to a function that returns None was used as the scrutinee of a match statement " +
            "or match expression. The call has no value to match on, so this is almost certainly a " +
            "bug. The None literal itself is valid as a scrutinee (it is lowered to a typed null), " +
            "but a void-returning call produces nothing to switch on.",
            "def f() -> None:\n    print(\"side effect\")\n\ndef main() -> None:\n    match f():  # f() has no value\n        case _:\n            pass",
            "Call the function as a statement, then match on None explicitly:\n    f()\n    match None:\n        case None:\n            print(\"matched\")");

        Add(dict, DiagnosticCodes.Semantic.NarrowedReceiverAugAssign,
            "Cannot use augmented assignment on isinstance-narrowed receiver",
            "Semantic",
            "When a variable is narrowed via isinstance(), the narrowed type is a protocol interface " +
            "that does not support mutation methods. Augmented assignment on such a receiver would " +
            "produce invalid C# code. Rebind the value through a typed local variable to use " +
            "augmented assignment.",
            "def process(x: object):\n    if isinstance(x, list):\n        x += [4]  # error: x is narrowed, not a concrete list",
            "Rebind through a typed local:\n    if isinstance(x, list):\n        items: list[int] = x\n        items += [4]");

        Add(dict, DiagnosticCodes.Semantic.DelegateErasedDefaults,
            "Defaults not available through function-typed value",
            "Semantic",
            "When a function with default parameters is stored in a function-typed variable " +
            "(delegate), the defaults are erased — .NET delegates do not carry default values. " +
            "Call the function directly or pass all arguments explicitly.",
            "def add(a: int, b: int = 10) -> int:\n    return a + b\n\nf: (int, int) -> int = add\nprint(f(1))  # error: defaults lost",
            "Call directly or pass all arguments:\n    print(add(1))    # direct call, default applies\n    print(f(1, 10))  # explicit argument");

        Add(dict, DiagnosticCodes.Semantic.KeywordArgOnFunctionType,
            "Keyword arguments not supported on function-typed values",
            "Semantic",
            "Function-typed values (lambdas, variables with a function type, aliased defs, " +
            "and parameters typed as (T) -> R) do not carry parameter names — .NET delegates " +
            "have no named-parameter metadata. Pass all arguments positionally.",
            "def apply(f: (int, int) -> int, x: int) -> int:\n    return f(a=x, b=x)  # error: keyword arguments not supported",
            "Pass arguments positionally:\n    return f(x, x)");

        Add(dict, DiagnosticCodes.Semantic.CircularConstantReference,
            "Circular constant reference",
            "Semantic",
            "Two or more const declarations reference each other, forming a cycle that cannot " +
            "be evaluated. Unlike Python (which raises NameError at runtime), Sharpy requires " +
            "const values to be statically resolvable. Break the cycle by computing one of the " +
            "values independently. The same holds of any module or '@static' value (rule N3, " +
            "plan-775c50 D8): a value whose initializer reads it back on every run — itself, or " +
            "through other values, in a place evaluated whenever the initializer is — can never be " +
            "given a value, and is refused here. A read in a branch that may not run (an 'if' arm, " +
            "the right of 'and' / 'or', a lambda's body) or a cycle through a value some plain store " +
            "in the module names is no compile error; if it closes at run time it raises NameError.",
            "const A: int = B\nconst B: int = A  # error: circular reference",
            "Break the cycle:\n    const A: int = 42\n    const B: int = A");

        Add(dict, DiagnosticCodes.Semantic.UnknownFutureFeature,
            "Unknown or mis-scoped '__future__' feature",
            "Semantic",
            "A 'from __future__ import <feature>' statement named a feature that is not a known " +
            "experimental feature, or named a parser-scoped feature. Import resolution runs after " +
            "parsing, so parser-scoped features (those that change syntax) cannot be enabled this " +
            "way — enable them with --enable-feature or a <Features> entry in the .spyproj instead. " +
            "Unknown names are rejected rather than silently ignored so a typo cannot quietly " +
            "disable a feature.",
            "from __future__ import nonsense  # not a known feature",
            "Import a known semantic/codegen feature, or enable parser-scoped features via " +
            "--enable-feature / <Features>.");

        Add(dict, DiagnosticCodes.Semantic.FeatureNotEnabled,
            "Use of a construct behind a disabled experimental feature",
            "Semantic",
            "A syntactic construct was used that is gated behind an experimental feature which " +
            "is not enabled. Experimental features ship disabled by default and must be turned on " +
            "explicitly. Enable the feature compilation-wide with --enable-feature=<name> or a " +
            "<Features> entry in the .spyproj. Semantic- and codegen-scoped features may also be " +
            "enabled per-file with 'from __future__ import <name>'; parser-scoped features (those " +
            "that change syntax) can only be enabled compilation-wide, because import resolution " +
            "runs after parsing.",
            "x = a @ b  # '@' is gated behind the 'matmul' experimental feature",
            "Enable the feature: pass --enable-feature=matmul, add <Features>matmul</Features> to " +
            "the .spyproj, or (for semantic/codegen features) add 'from __future__ import <name>'.");

        Add(dict, DiagnosticCodes.Semantic.DeferOutsideFunction,
            "defer statement outside a function body",
            "Semantic",
            "A defer statement was used outside a function or method body. Deferred statements " +
            "run when the enclosing block exits, so defer only makes sense inside a function or " +
            "method; there is no exit point to attach to at module or class level.",
            "defer print(\"cleanup\")  # at module level",
            "Move the defer statement into a function or method body:\ndef main():\n    defer print(\"cleanup\")");

        Add(dict, DiagnosticCodes.Semantic.DeferControlFlowEscape,
            "Control flow escapes a deferred statement",
            "Semantic",
            "A return, break, continue, or yield appears inside a deferred statement or block. " +
            "Deferred code runs during block exit (it lowers to a finally block), so transferring " +
            "control out of it is not allowed — the enclosing function or loop is already exiting.",
            "def main():\n    defer:\n        return  # cannot return from cleanup code",
            "Remove the control-flow statement from the deferred block; deferred code should only " +
            "perform cleanup side effects.");

        Add(dict, DiagnosticCodes.Semantic.RedundantNullableCastTarget,
            "Redundant nullable target on 'as?'/'as!'",
            "Semantic",
            "The 'as?' / 'as!' failable-cast operators already determine the failure mode: 'as?' " +
            "yields None on failure (result type T?) and 'as!' throws. The target type must therefore " +
            "be written non-nullable; a '?' on the target is redundant and would double up the " +
            "optionality.",
            "dog = animal as? Dog?  # redundant '?' — as? already yields Dog?",
            "Drop the '?' on the target type:\n  dog = animal as? Dog");

        // ── Semantic errors: Module level (SPY0340-SPY0349) ─────────────

        Add(dict, DiagnosticCodes.Semantic.ModuleLevelExecutableStatement, "Statement in a declaration-only position", "Semantic",
            "A statement that is not a declaration was found where only declarations are allowed. "
            + "At module level, only declarations (functions, classes, typed variables, constants, imports) "
            + "are allowed; executable code (a function call, an expression, a bare assignment, control flow) "
            + "must be inside the main() function. A module-level `let` or `var` needs a type, and so does a field declared with "
            + "`var`. A class, struct or interface body takes no `let`: members are fields ('x: T = ...') or constants ('const X = ...').",
            "let limit = 10  # at module level: a let needs a type\n\ndef main():\n    print(\"hello\")",
            "Give a module-level let or var a type, and move executable code into main():\n"
            + "let limit: int = 10\n\ndef main():\n    print(limit)\n\n"
            + "In a class body, declare a field or a constant instead of a let:\n"
            + "class Counter:\n    count: int = 0\n    const STEP: int = 1");

        Add(dict, DiagnosticCodes.Semantic.ModuleLevelNoTypeAnnotation, "Module-level variable without type annotation", "Semantic",
            "A variable at module level is missing its type annotation. Module-level variables must always have explicit type annotations.",
            "x = 42  # missing type annotation at module level",
            "Add a type annotation:\n  x: int = 42");

        // ── Semantic errors: Additional (SPY0350-SPY0399) ───────────────

        Add(dict, DiagnosticCodes.Semantic.SelfInitOutsideConstructor, "self.__init__() outside constructor", "Semantic",
            "A call to self.__init__() was found outside of an __init__ method. Constructor chaining via self.__init__() is only valid inside a constructor.",
            "def method(self):\n    self.__init__(42)  # not allowed here",
            "Move self.__init__() calls into an __init__ method for constructor chaining.");

        Add(dict, DiagnosticCodes.Semantic.ConflictingConstructorInitializers, "Conflicting constructor initializers", "Semantic",
            "A constructor has both super().__init__() and self.__init__() calls. A constructor can chain to either a base constructor or another constructor of the same class, but not both.",
            "def __init__(self, x: int):\n    super().__init__()\n    self.__init__(x, 0)",
            "Remove one of the chaining calls — use either super().__init__() or self.__init__(), not both.");

        Add(dict, DiagnosticCodes.Semantic.TypeAliasArityMismatch, "Type alias arity mismatch", "Semantic",
            "A generic type alias was used with the wrong number of type arguments.",
            "type Pair[T] = tuple[T, T]\nx: Pair[int, str] = (1, \"a\")  # Pair takes 1 type argument, got 2",
            "Provide the correct number of type arguments matching the alias definition.");

        Add(dict, DiagnosticCodes.Semantic.AmbiguousOverload, "Ambiguous method overload", "Semantic",
            "A function, method, or constructor call matches multiple overloads equally well and the "
            + "compiler cannot determine which to use. This applies to calls with positional arguments, "
            + "keyword arguments, or a mix of both — keyword-argument types participate in the "
            + "betterness comparison the same way positional ones do.",
            // EXECUTED verbatim (sharpyc run, 2026-09-11): this snippet reports
            // "error[SPY0353] ... at 5:1". The former example — `bar(x: int)` / `bar(x: float)`
            // called as `foo.bar(42)` — does NOT: the argument's type IS int32, so criterion 1
            // (identity match) gives a unique winner, and the program compiles and prints "int".
            // The cure line is executed too: `foo.bar(1, 2.0)` compiles and prints "int,float",
            // i.e. it selects the (int, float) overload.
            "class Foo:\n    def bar(self, x: int, y: float) -> None: ...\n"
            + "    def bar(self, x: float, y: int) -> None: ...\n"
            + "foo: Foo = Foo()\nfoo.bar(1, 2)",
            "Annotate or convert an argument so one candidate is better at every position: "
            + "`foo.bar(1, 2.0)` makes the second argument float64, which the (int, float) "
            + "overload matches identically.");

        Add(dict, DiagnosticCodes.Semantic.NoMatchingOverload, "No matching method overload", "Semantic",
            "A function, method, or constructor call matches no overload, and the candidates disagree "
            + "about why: either the argument COUNT fits none of them, they reject different arguments, "
            + "or every generic candidate's type inference failed (a conflict between two arguments "
            + "binding different concrete types to the same type parameter). When every candidate "
            + "rejects the SAME argument for a type reason there is nothing to choose between them, "
            + "and the call reports that argument's own type mismatch (SPY0220) instead.",
            "class Foo:\n    def bar(self, x: int, y: str): ...\n    def bar(self, x: str, y: int): ...\nfoo.bar(\"a\", \"b\")",
            "Check the argument count first, then the types: the example's first overload rejects "
            + "argument 1 and the second rejects argument 2, so neither is the one you meant.");

        Add(dict, DiagnosticCodes.Semantic.DuplicateMethodSignature, "Duplicate method signature", "Semantic",
            "Two method overloads have identical parameter signatures. Overloads must differ in parameter count or types.",
            "class Foo:\n    def bar(self, x: int): ...\n    def bar(self, y: int): ...",
            "Change the parameter types or count to differentiate overloads.");

        Add(dict, DiagnosticCodes.Semantic.MultipleStarExpressions, "Multiple star expressions in unpacking", "Semantic",
            "More than one starred expression (*rest) was found in an unpacking target. Only one starred expression is allowed per unpacking.",
            "first, *middle, *end = items",
            "Use only one starred expression:\nfirst, *rest = items");

        Add(dict, DiagnosticCodes.Semantic.SpreadIntoNonVariadic, "Spread into non-variadic parameter", "Semantic",
            "A spread argument (*args) was used in a call to a function that does not have a variadic parameter.",
            "def foo(a: int, b: int): ...\nitems: list[int] = [1, 2]\nfoo(*items)",
            "Use a function with variadic parameters (*args) or pass arguments individually.");

        Add(dict, DiagnosticCodes.Semantic.UnsupportedFeature, "Unsupported feature", "Semantic",
            "A language feature was used that is recognized by the parser but not yet supported in semantic analysis or code generation.",
            "match x:\n    case [1, 2, 3]:  # list patterns not yet supported\n        print(x)",
            "Use a supported pattern type such as literal patterns, binding patterns, wildcard patterns, tuple patterns, or member access patterns.");
        Add(dict, DiagnosticCodes.Semantic.BindingInOrPattern, "Binding pattern in or-pattern", "Semantic",
            "An alternative of an or-pattern (|) binds a name. C# cannot declare a variable inside an 'or' pattern, "
            + "because the variable would be assigned on only one alternative, so no alternative kind may capture: "
            + "a bare name (case y | 2), a class pattern (case Point(v) | Circle(v)), a reified head "
            + "(case list[int](xs) | set[int](xs)), a sequence element (case [v] | [v, _]), a *rest capture, a tuple "
            + "element, a union-case payload, and an 'as' nested inside an alternative all fall under the rule. "
            + "It also applies when the alternatives bind DIFFERENT names: CPython refuses that shape outright "
            + "(\"alternative patterns bind different names\").",
            "match x:\n    case Point(v) | Circle(v):  # 'v' is bound by an alternative\n        print(v)",
            "Split the alternatives into separate cases, each with its own capture:\nmatch x:\n    case Point(v):\n        print(v)\n    case Circle(v):\n        print(v)\n"
            + "\nOr, when the whole subject is what you want, bind it with 'as' on EVERY alternative under the same name — "
            + "that one shape lowers to a single binding outside the or:\nmatch x:\n    case (int() as v) | (str() as v):\n        print(v)");

        Add(dict, DiagnosticCodes.Semantic.RelationalPatternTypeMismatch, "Relational pattern type mismatch", "Semantic",
            "A relational pattern (>, <, >=, <=) was used with a non-numeric scrutinee type. Relational patterns require a numeric type.",
            "match name:\n    case > 0:  # name is str, not numeric\n        print(name)",
            "Use relational patterns only with numeric types (int, float, etc.).");

        Add(dict, DiagnosticCodes.Semantic.TypePatternIncompatible, "Incompatible type pattern", "Semantic",
            "A type pattern was used with a type that is incompatible with the scrutinee type.",
            "x: int = 42\nmatch x:\n    case str() as s:  # int cannot be str\n        print(s)",
            "Use a type pattern that is compatible with the scrutinee type.");

        Add(dict, DiagnosticCodes.Semantic.PropertyPatternUnknownField, "Unknown field in property pattern", "Semantic",
            "A property pattern referenced a field that does not exist on the matched type.",
            "class Point:\n    x: int\n    y: int\nmatch p:\n    case Point(z=0):  # Point has no field 'z'\n        ...",
            "Use field names that exist on the type being matched.");

        Add(dict, DiagnosticCodes.Semantic.PositionalPatternCountMismatch, "Positional pattern count mismatch", "Semantic",
            "A positional pattern has a different number of elements than the fields of the matched type.",
            "class Point:\n    x: int\n    y: int\nmatch p:\n    case Point(1, 2, 3):  # Point has 2 fields, got 3\n        ...",
            "Provide the correct number of positional elements matching the type's fields.");

        Add(dict, DiagnosticCodes.Semantic.UnsupportedPatternInMemberAccessOr, "Unsupported pattern mixed with member access in or-pattern", "Semantic",
            "An or-pattern that contains a member access pattern also contains a pattern type that cannot be combined with it. Only literal, member access, and wildcard patterns can be mixed with member access patterns in or-patterns.",
            "match x:\n    case int() | Color.RED:  # type pattern cannot mix with member access\n        ...",
            "Use only literal values, member access, or wildcard patterns alongside member access patterns:\nmatch x:\n    case 1 | Color.RED:\n        ...");

        Add(dict, DiagnosticCodes.Semantic.DuplicateUnionCase, "Duplicate union case", "Semantic",
            "RETIRED (P21h D6, #2390): folded into SPY0204 (duplicate definition). A union case claims its name in "
            + "the union body through the member-declaration seam like every member, so a second case of one name — "
            + "adjacent or after a method — or a case named like one of the union's type parameters is SPY0204 at the "
            + "later case's 'case' keyword. No site emits SPY0365 any longer; this explanation is retained only for "
            + "old build logs.",
            "union Shape:\n    case Circle(radius: float)\n    case Circle(diameter: float)  # SPY0204",
            "Give each union case a unique name, distinct from the union's type parameters:\nunion Shape:\n    case Circle(radius: float)\n    case Square(side: float)");

        Add(dict, DiagnosticCodes.Semantic.UnionCaseNameConflict, "Union case name conflicts with union type", "Semantic",
            "A union case has the same name as its enclosing union type. This would produce a C# nested class with the same name as its parent, which is invalid.",
            "union Shape:\n    case Shape(radius: float)  # case name collides with union name",
            "Give the union case a different name:\nunion Shape:\n    case Circle(radius: float)");

        Add(dict, DiagnosticCodes.Semantic.UnionCaseNotFound, "Unknown union case in pattern", "Semantic",
            "A pattern references a case name that does not exist on the union type being matched.",
            "union Result:\n    case Ok(value: int)\n    case Err(msg: str)\nmatch r:\n    case Unknown(v):  # no case 'Unknown' on Result\n        ...",
            "Use a case name that exists on the union type:\nmatch r:\n    case Ok(v):\n        print(v)");

        Add(dict, DiagnosticCodes.Semantic.UnionCaseFieldMismatch, "Wrong number of fields in union case pattern", "Semantic",
            "A union case pattern has a different number of field bindings than the union case declares.",
            "union Result:\n    case Ok(value: int)\nmatch r:\n    case Ok(a, b):  # Ok has 1 field, got 2\n        ...",
            "Provide the correct number of field bindings matching the union case definition:\nmatch r:\n    case Ok(v):\n        print(v)");

        Add(dict, DiagnosticCodes.Semantic.PositionalPatternNoDeconstruct, "Positional pattern without Deconstruct", "Semantic",
            "A positional pattern was used on a type that does not support it. The type has no Deconstruct method and the number of pattern elements does not match the type's field count.",
            "class Point:\n    x: int\n    y: int\nmatch p:\n    case Point(a, b, c):  # Point has 2 fields, not 3\n        ...",
            "Use the correct number of positional elements matching the type's fields, or use a property pattern:\nmatch p:\n    case Point(a, b):\n        print(a, b)");

        Add(dict, DiagnosticCodes.Semantic.PositionalOnlyPassedByKeyword, "Positional-only parameter passed by keyword", "Semantic",
            "A parameter that is declared as positional-only (before '/') was passed as a keyword argument. Positional-only parameters cannot be referred to by name at call sites.",
            "def foo(x: int, /) -> int:\n    return x\nfoo(x=1)  # error: 'x' is positional-only",
            "Pass the argument positionally:\nfoo(1)");

        Add(dict, DiagnosticCodes.Semantic.KeywordOnlyPassedPositionally, "Keyword-only parameter passed positionally", "Semantic",
            "A parameter that is declared as keyword-only (after '*' or '*args') was passed positionally. Keyword-only parameters must be passed by name.",
            "def foo(*, key: int) -> int:\n    return key\nfoo(1)  # error: 'key' is keyword-only",
            "Pass the argument by name:\nfoo(key=1)");

        Add(dict, DiagnosticCodes.Semantic.DuplicateCaptureInPattern, "Duplicate capture in and-pattern", "Semantic",
            "The same capture name is bound on both sides of an 'and' pattern. A name may be captured only once across the combined pattern.",
            "match items:\n    case [x, y] and [x, z]:\n        ...",
            "Use distinct capture names on each side:\nmatch items:\n    case [a, b] and whole:\n        ...");


        // ── Semantic errors: Events (SPY0373-SPY0379) ──────────────────────

        Add(dict, DiagnosticCodes.Semantic.EventTypeNotDelegate, "Event type is not a delegate", "Semantic",
            "An event declaration specifies a type that is not a delegate. Events must be declared with a delegate type that specifies the handler signature.",
            "event on_click: int  # error: int is not a delegate type",
            "Use a delegate type for the event — the builtin CLR EventHandler or a custom delegate:\nevent on_click: EventHandler  # builtin CLR delegate\n# or:\ndelegate ClickHandler(sender: object) -> None\nevent on_click: ClickHandler");

        Add(dict, DiagnosticCodes.Semantic.EventAccessorParamMismatch, "Event accessor parameter mismatch", "Semantic",
            "A function-style event accessor has parameters that don't match the event's delegate type. The handler parameter must be assignable to the delegate type.",
            "delegate ClickHandler(self) -> None\nevent add on_click(self, handler: int):  # error: int != ClickHandler\n    pass",
            "Use the correct delegate type as the handler parameter:\nevent add on_click(self, handler: ClickHandler):\n    pass");

        Add(dict, DiagnosticCodes.Semantic.DirectEventAssignment, "Direct event assignment not allowed", "Semantic",
            "An event was assigned to directly using '=' instead of using '+=' to add a handler or '-=' to remove a handler. Events cannot be overwritten; handlers must be added or removed.",
            "btn.on_click = my_handler  # error: direct assignment",
            "Use += to add a handler or -= to remove one:\nbtn.on_click += my_handler");

        Add(dict, DiagnosticCodes.Semantic.EventHandlerTypeMismatch, "Event handler type mismatch", "Semantic",
            "A handler being added to or removed from an event is not compatible with the event's delegate type. The handler type must be assignable to the delegate type.",
            "delegate ClickHandler(self) -> None\nevent on_click: ClickHandler\ndef invalid_handler(x: int) -> None: pass\nbtn.on_click += invalid_handler  # error: signature mismatch",
            "Use a handler with the correct signature:\ndef valid_handler(self) -> None: pass\nbtn.on_click += valid_handler");

        Add(dict, DiagnosticCodes.Semantic.RaiseEventOutsideClass, "Event raise outside class", "Semantic",
            "An event is being raised (invoked) from outside the class that declares it. Events are protected and can only be raised from within their declaring class.",
            "btn.on_click()  # error: cannot raise from outside Button class",
            "Only call the event from within its declaring class, or provide a public method to raise it:\n# Inside Button class:\ndef do_click(self):\n    self.on_click()  # OK: inside the class");

        Add(dict, DiagnosticCodes.Semantic.EventUnsupportedOperator, "Unsupported event operator", "Semantic",
            "An augmented operator other than '+=' or '-=' was used on an event. Events only support adding handlers with '+=' and removing handlers with '-='.",
            "btn.on_click *= handler  # error: *= not supported",
            "Use '+=' to add a handler or '-=' to remove one:\nbtn.on_click += handler\nbtn.on_click -= handler");

        // ── Semantic errors: Dataclass (SPY0380-SPY0383) ────────────────────

        Add(dict, DiagnosticCodes.Semantic.DataclassOnNonClass, "@dataclass on non-class type", "Semantic",
            "The @dataclass decorator can only be applied to class definitions. Structs and interfaces do not support @dataclass.",
            "@dataclass\nstruct Point:\n    x: int\n    y: int",
            "Use a class instead:\n@dataclass\nclass Point:\n    x: int\n    y: int");

        Add(dict, DiagnosticCodes.Semantic.DataclassFieldOrdering, "Dataclass field ordering error", "Semantic",
            "A field without a default value follows a field with a default value in a @dataclass. Fields without defaults must come before fields with defaults.",
            "@dataclass\nclass Bad:\n    x: int = 10\n    y: int  # error: no default after default",
            "Reorder fields so non-default fields come first:\n@dataclass\nclass Good:\n    y: int\n    x: int = 10");

        Add(dict, DiagnosticCodes.Semantic.DataclassFieldNoType, "Dataclass field missing type annotation", "Semantic",
            "A field in a @dataclass does not have a type annotation. All dataclass fields must have explicit type annotations.",
            "@dataclass\nclass Bad:\n    x = 10  # error: no type annotation",
            "Add a type annotation:\n@dataclass\nclass Good:\n    x: int = 10");

        Add(dict, DiagnosticCodes.Semantic.DataclassInvalidOption, "Invalid @dataclass option", "Semantic",
            "An unrecognized or invalid option was passed to @dataclass. Valid options are frozen, eq, and repr, all of which must be boolean values.",
            "@dataclass(frozen=\"yes\")  # error: must be True/False\nclass Bad:\n    x: int",
            "Use boolean values for @dataclass options:\n@dataclass(frozen=True)\nclass Good:\n    x: int");

        // ── Semantic errors: Self type (SPY0384-SPY0385) ────────────────────

        Add(dict, DiagnosticCodes.Semantic.SelfOutsideClass, "Self type outside class", "Semantic",
            "'Self' can only be used inside a class, struct, or interface definition. It refers to the enclosing type and has no meaning at module level or in standalone functions.",
            "def make() -> Self:\n    ...",
            "Use Self only inside a class:\nclass Builder:\n    def make(self) -> Self:\n        return self");

        Add(dict, DiagnosticCodes.Semantic.SelfInStaticMethod, "Self type in static method", "Semantic",
            "'Self' cannot be used in static methods because there is no instance type to refer to.",
            "class Foo:\n    @static\n    def create() -> Self:\n        ...",
            "Use the concrete class name instead:\nclass Foo:\n    @static\n    def create() -> Foo:\n        return Foo()");

        // ── Semantic errors: Builtin call errors (SPY0386+) ─────────────

        Add(dict, DiagnosticCodes.Semantic.UnsupportedTypeNone, "type(None) is not supported", "Semantic",
            "Python's type(None) returns <class 'NoneType'>, but NoneType has no Sharpy equivalent. None in Sharpy is a null literal, not an instance of a type.",
            "x = type(None)",
            "Use a type annotation or isinstance() check instead of type(None).");

        // ── Semantic errors: Parameter modifier errors (SPY0387-SPY0391) ─

        Add(dict, DiagnosticCodes.Semantic.ModifierWithDefault, "ref/out/in parameter cannot have a default value", "Semantic",
            "Parameters with ref, out, or in modifiers require the caller to explicitly pass the argument at the call site. A default value would bypass this requirement, which is semantically invalid.",
            "def foo(x: ref int = 5): ...",
            "Remove the default value: def foo(x: ref int): ...");

        Add(dict, DiagnosticCodes.Semantic.ModifierWithVariadic, "variadic parameter cannot have a modifier", "Semantic",
            "Variadic parameters (*args) collect multiple arguments into a list. ref/out/in modifiers require pass-by-reference semantics which are incompatible with variadic collection.",
            "def foo(*args: ref int): ...",
            "Remove the modifier or use individual parameters: def foo(a: ref int, b: ref int): ...");

        Add(dict, DiagnosticCodes.Semantic.ModifierRequiresVariable, "ref/out/in argument must be a variable", "Semantic",
            "A ref, out or in argument passes a storage location, so the checker decides by what the operand resolves to, never by how it is spelled: a bare, qualified or aliased name of one value gets one verdict. A variable or field (module, @static or instance) is admitted under every modifier. A property is refused under ref, out and in, at module level, @static or on an instance, with a default or not: it is a pair of accessors, not a storage location. A const is refused under ref and out, because the callee may write through them; a computed const may be passed with in. Under ref and out a literal or any other expression result is refused too: it has no storage location.",
            "property limit: int = 3\n\ndef bump(a: ref int) -> None:\n    a = a + 1\n\ndef main() -> None:\n    bump(ref limit)  # Error: 'limit' is a property",
            "Pass a variable instead, and store it back if the property must change: current = limit; bump(ref current); limit = current");

        Add(dict, DiagnosticCodes.Semantic.InParameterReassignment, "cannot reassign 'in' parameter", "Semantic",
            "Parameters declared with the 'in' modifier are passed by readonly reference. They cannot be reassigned to prevent unintended mutation of the caller's value.",
            "def foo(x: in int):\n    x = 0  # Error",
            "Remove the 'in' modifier if reassignment is needed, or use a local copy: local_x = x");

        // ── Semantic errors: except* (SPY0391-SPY0394) ─────────────────
        Add(dict, DiagnosticCodes.Semantic.ExceptStarCatchesExceptionGroup, "'except*' cannot catch ExceptionGroup", "Semantic",
            "An 'except*' handler cannot catch ExceptionGroup directly. The except* syntax is designed to match individual exception types within an ExceptionGroup, not the group itself. Use a regular 'except' handler to catch ExceptionGroup.",
            "try:\n    ...\nexcept* ExceptionGroup as eg:\n    ...",
            "Use 'except' instead of 'except*':\n  except ExceptionGroup as eg:\n      ...");

        Add(dict, DiagnosticCodes.Semantic.BreakInExceptStar, "'break' not allowed in except* handler", "Semantic",
            "'break' statements are not allowed inside 'except*' handlers (PEP 654). This restriction exists because except* handlers may execute for only a subset of exceptions in an ExceptionGroup, and control flow statements would interfere with the exception splitting logic.",
            "for i in range(10):\n    try:\n        ...\n    except* ValueError as eg:\n        break  # Error",
            "Handle the break condition outside the except* handler, for example by setting a flag variable.");

        Add(dict, DiagnosticCodes.Semantic.ContinueInExceptStar, "'continue' not allowed in except* handler", "Semantic",
            "'continue' statements are not allowed inside 'except*' handlers (PEP 654). This restriction exists because except* handlers may execute for only a subset of exceptions in an ExceptionGroup, and control flow statements would interfere with the exception splitting logic.",
            "for i in range(10):\n    try:\n        ...\n    except* ValueError as eg:\n        continue  # Error",
            "Handle the continue condition outside the except* handler, for example by setting a flag variable.");

        Add(dict, DiagnosticCodes.Semantic.ReturnInExceptStar, "'return' not allowed in except* handler", "Semantic",
            "'return' statements are not allowed inside 'except*' handlers (PEP 654). This restriction exists because except* handlers may execute for only a subset of exceptions in an ExceptionGroup, and control flow statements would interfere with the exception splitting logic.",
            "def foo():\n    try:\n        ...\n    except* ValueError as eg:\n        return  # Error",
            "Handle the return condition outside the except* handler, for example by setting a flag variable.");

        // ── Semantic errors: Generic type parameter defaults (SPY0395-SPY0396) ─

        Add(dict, DiagnosticCodes.Semantic.TypeParameterDefaultOrdering,
            "Type parameter without default follows one with default",
            "Semantic",
            "In a type parameter list, once one type parameter has a default, all subsequent type parameters must also have defaults (PEP 696).",
            "class Foo[T = int, U]:  # Error: U has no default but T does",
            "Either add a default to all trailing type parameters or reorder them:\nclass Foo[U, T = int]: ...");

        Add(dict, DiagnosticCodes.Semantic.TypeParameterDefaultViolatesConstraint,
            "Type parameter default violates constraint",
            "Semantic",
            "A type parameter's default type does not satisfy its declared constraints. The default type must conform to all constraints (class, struct, or interface/base type).",
            "class Foo[T: class = int]:  # Error: int is a value type, not a class",
            "Use a default type that satisfies the constraint:\nclass Foo[T: class = str]: ...");

        Add(dict, DiagnosticCodes.Semantic.TypeParameterDefaultForwardReference,
            "Type parameter default references a parameter it cannot see",
            "Semantic",
            "A type parameter default may name only the type parameters declared before it in the same list (PEP 696). Defaults are resolved left to right, so a parameter declared later has no value yet, and a parameter from an enclosing declaration is not in scope for a default even though it is in scope elsewhere in the signature. Referencing the parameter itself is the same rule: it is not yet declared at the point its own default is read.",
            "class Pair[K = V, V = int]:  # Error: V is declared after K",
            "Reorder the parameters so the referenced one comes first:\nclass Pair[V = int, K = V]: ...");

        // ── Semantic errors: Exception filters (SPY0397-SPY0398) ──

        Add(dict, DiagnosticCodes.Semantic.ExceptionFilterNotBoolean,
            "Exception filter must be a boolean expression",
            "Semantic",
            "The 'when' clause in an except handler must evaluate to a boolean value. The filter determines whether the handler matches the exception.",
            "except ValueError as e when \"not a bool\":",
            "Use a boolean expression:\nexcept ValueError as e when e.message == \"expected\":");

        Add(dict, DiagnosticCodes.Semantic.ExceptStarWhenNotSupported,
            "'except*' handlers do not support 'when' filters",
            "Semantic",
            "Exception filters (when clauses) cannot be used with except* handlers. This is a language restriction.",
            "except* ValueError as e when True:",
            "Use a regular except handler with a when filter, or filter inside the except* body.");

        // ── Semantic errors: Try expression (SPY0399) ──

        Add(dict, DiagnosticCodes.Semantic.TryExceptionTypeNotException,
            "Try expression exception type must inherit from Exception",
            "Semantic",
            "Every type listed in a 'try[...]' expression must be a subclass of Exception. Only exception types can be caught at runtime; listing a non-exception type would never match.",
            "result = try[ValueError | NotAnException] foo()",
            "Use exception types in the union, or remove the non-exception entries:\nresult = try[ValueError | KeyError] foo()");

        // ── Semantic overflow (SPY0600+) ─────────────────────────────────────

        Add(dict, DiagnosticCodes.SemanticOverflow.StrictOptionalConstruction,
            "Strict Optional construction",
            "Semantic",
            "A bare value or bare None cannot be stored into an Optional[T] (T?) slot. " +
            "Use Some(value) to wrap a value, or None() to create an empty Optional. " +
            "Bare None belongs to nullable types (T | None), not Optional.",
            "x: int? = 1  # SPY0604: use Some(1)\ny: int? = None  # SPY0604: use None()",
            "x: int? = Some(1)\ny: int? = None()");

        Add(dict, DiagnosticCodes.SemanticOverflow.UseBeforeAssignment,
            "Variable used before being assigned",
            "Semantic",
            "A variable declared without an initializer ('x: int') is read before any assignment " +
            "reaches it on all control-flow paths. Sharpy performs definite-assignment analysis to " +
            "catch this at compile time rather than leaking a C# CS0165 error.",
            "def main() -> None:\n    x: int\n    print(x)  # SPY0600 — x has no value yet",
            "Assign a value before using the variable:\n    x: int = 0\n    print(x)\n\n" +
            "Or assign on all branches:\n    x: int\n    if condition:\n        x = 1\n    else:\n        x = 2\n    print(x)");

        Add(dict, DiagnosticCodes.SemanticOverflow.ConstantPatternNotCompileTime,
            "Constant pattern requires a compile-time constant",
            "Semantic",
            "A match-case pattern resolved to a const variable, but the const is not a compile-time " +
            "constant (its initializer is a function call, a tagged-union constructor, or its type is " +
            "not C#-const-eligible). C# requires constant patterns to be compile-time constants; a " +
            "static readonly field cannot appear in a case label (CS9135). Use a guard instead. " +
            "This is the same fact a parameter default reads, so the message names the same reason, " +
            "and a const declared in a function body is judged exactly as a module const is. A " +
            "QUALIFIED head ('case Holder.A:') lowers to a guarded comparison instead and is never " +
            "refused here.",
            "const FM: float = max(4.0, 1.0)\n\ndef main():\n    v: float = 4.0\n    match v:\n        case FM:  # SPY0605\n            print(\"hit\")",
            "Compare in a guard clause:\n    match v:\n        case _ if v == FM:\n            print(\"hit\")");

        Add(dict, DiagnosticCodes.SemanticOverflow.ClassAttributeBareStore,
            "Cannot assign to class attribute by bare name",
            "Semantic",
            "A bare store inside a method body, where the name is a member of the enclosing class " +
            "or struct — declared in its body or inherited from a base, a field or a property — is " +
            "refused, in every store form: plain, augmented, walrus, tuple-unpacking element and " +
            "'??='. Class-body names are not visible by bare name inside methods; this is Python's " +
            "class-scope rule (the class body is not a closure scope for its methods), and a bare " +
            "store to such a name would otherwise declare a fresh local that never writes the " +
            "member. Write 'self.x' for an instance attribute, 'ClassName.x' for a '@static' " +
            "field (the DECLARING class's name for an inherited one), or declare a shadowing local " +
            "with a type annotation. An instance field reached through the type name is a " +
            "different error (SPY0290), so the diagnostic offers 'ClassName.x' only for a " +
            "type-level member; a 'const' cannot be assigned through any spelling, so only the " +
            "shadowing local is offered for one. An inherited member's refusal says 'inherited " +
            "class attribute' so the reader is not sent looking for a declaration in the body.",
            "class Counter:\n    count: int = 0\n    def increment(self) -> None:\n" +
            "        count = count + 1  # SPY0606 — bare name 'count' is a class attribute",
            "Access through self, or through the class name for a '@static' field:\n" +
            "    self.count = self.count + 1  # instance attribute\n\n" +
            "    @static\n    total: int = 0\n" +
            "    Registry.total = Registry.total + 1  # @static field\n\n" +
            "Or shadow with a typed local:\n" +
            "    count: int = self.count + 1  # new local variable");

        Add(dict, DiagnosticCodes.SemanticOverflow.ConflictingInterfaceInstantiation,
            "Conflicting generic interface instantiation",
            "Semantic",
            "A type implements the same generic interface at two distinct instantiations, either " +
            "directly or through its inheritance chain (base classes, implemented interfaces, or " +
            "synthesized interfaces from dunder methods). C# forbids a type from implementing the " +
            "same generic interface with different type arguments — for example, both IEquatable<int> " +
            "and IEquatable<str> — because method dispatch cannot choose between the two " +
            "implementations. The conflict may arise from explicit declarations, inherited " +
            "interfaces, or interfaces synthesized from dunder methods (e.g. __eq__ synthesizes " +
            "IEquatable<T>).",
            "interface IA[T]:\n    def get(self) -> T: ...\n\n" +
            "class B(IA[int]):\n    def get(self) -> int:\n        return 1\n\n" +
            "class D(B, IA[str]):  # SPY0607: IA[int] via B and IA[str] explicit\n" +
            "    def get(self) -> str:\n        return \"hello\"",
            "Remove one of the conflicting interface implementations, or restructure the " +
            "hierarchy so only one instantiation of the generic interface is present. If the " +
            "conflict comes from a synthesized interface (via a dunder method), remove the " +
            "dunder method from the derived class or ensure the type arguments match.");

        Add(dict, DiagnosticCodes.SemanticOverflow.InterfaceAccessorsMustAgreeOnBody,
            "Interface property mixes an abstract accessor with a bodied one",
            "Semantic",
            "In an interface body an auto half without a default ('property level: int', 'property get " +
            "level: int') and a stub ('property get level(self) -> int: ...') are abstract: the implementing " +
            "type supplies the accessor. A function-style accessor with a body is a default implementation. " +
            "C# interface accessors are all abstract or all default implementations, so a property whose " +
            "halves leave one accessor abstract and the other with a body has no C# shape. It is refused at " +
            "the later half, in either order. An auto half beside a function-style accessor of the SAME " +
            "accessor ('property get level: int' + 'property get level(self) -> int:' with a body) is one " +
            "bodied accessor and stays legal.",
            "interface IGauge:\n    property level: int\n    property get level(self) -> int:  # SPY0617\n        return 0",
            "Give both halves a body, or make both abstract:\n" +
            "  interface IGauge:\n      property get level(self) -> int:\n          return 0\n" +
            "      property set level(self, v: int):\n          print(v)\n\n" +
            "  interface IGauge:\n      property get level(self) -> int: ...\n" +
            "      property set level(self, v: int): ...");

        Add(dict, DiagnosticCodes.SemanticOverflow.StaticInitializerForwardRead,
            "Class-body initializer reads a later 'const' whose name is ambiguous there (retired)",
            "Semantic",
            "RETIRED (plan-777361 D9, #2423): superseded by SPY0619. SPY0618 refused a forward read of a later " +
            "class-body member from a '@static' or 'const' initializer (P75, #2396); rule N3 retired that rule, since " +
            "every value is initialized before its first read, and the one shape it kept, a bare read whose name an " +
            "outer binding also holds, is rule N2's ambiguity, which SPY0619 reports. No site emits SPY0618 any " +
            "longer; this explanation is retained only for old build logs.",
            "k: int = 9\n\nclass Host:\n    @static\n" +
            "    a: int = k + 1  # SPY0619 today: the module 'k' or the later 'Host.k'?\n" +
            "    const k: int = 3",
            "See SPY0619: write 'Host.k' for the member, or rename one of the two.");

        Add(dict, DiagnosticCodes.SemanticOverflow.OrderScopeAmbiguousRead,
            "Name means one thing read top to bottom and another read by scope",
            "Semantic",
            "A read evaluated when the class or module loads (a class-body initializer, a property or parameter " +
            "default, a module-level initializer) names something declared in the same body AT OR AFTER the read, " +
            "while a binding outside that body (a module value, a function, an import, a builtin) holds the same " +
            "name. Read top to bottom, as python does, the name is still the outer binding there, because the body " +
            "has not bound it yet; read by scope (rule N1), it is the later declaration. The two readings give the " +
            "name different meanings, so the program is refused rather than given either one silently (rule N2, " +
            "docs/design/name-resolution.md). The member's kind does not matter (a field, a property, a method, a " +
            "'const', an instance member), nor does the position, and a member read in its own initializer counts " +
            "as read at its declaration. Without the outer binding there is no ambiguity and the forward read runs " +
            "(rule N3).",
            "size: int = 8\n\nclass Box:\n    @static\n" +
            "    area: int = size * size  # SPY0619: python reads the module 'size' (8), scope the later 'Box.size' (2)\n" +
            "    @static\n    size: int = 2",
            "Say which one you mean, or rename one of them:\n" +
            "  class Box:\n      @static\n      area: int = Box.size * Box.size  # the member: 4\n" +
            "      @static\n      size: int = 2\n" +
            "Write a module-qualified name (or rename) to read the outer binding instead.");

        Add(dict, DiagnosticCodes.SemanticOverflow.DeclarationWithoutInitializer,
            "Module or '@static' storage declared without an initializer",
            "Semantic",
            "A module variable, a '@static' field, or a module or '@static' auto-property is declared with a type " +
            "and no value (R-QI, plan-777361 D7). Nothing would assign it before its first read, so the read would " +
            "see a default value nobody wrote, which Sharpy never shows (rule N3). An instance field, a local and a " +
            "property with accessor bodies are not affected: a constructor, a definite assignment or the accessor " +
            "gives them their value. An 'auto' declaration with no initializer is SPY0240 instead.",
            "count: int  # SPY0620\n\ndef main() -> None:\n    print(count)",
            "Give it a value, or make the absence explicit:\n" +
            "  count: int = 0\n" +
            "  count: int | None = None");

        Add(dict, DiagnosticCodes.SemanticOverflow.UndeclaredCrossingStore,
            "Store crosses a function boundary without 'global' or 'nonlocal'",
            "Semantic",
            "A store in a function binds a name of that same function (rule N6, docs/design/name-resolution.md). " +
            "This one names a binding outside the function: a module variable or property, a variable an import " +
            "binds, or a variable or parameter of an enclosing function. Every store form is covered: '=', an " +
            "augmented operator, '??=', a walrus, a tuple or star element, and an 'out' or 'ref' argument. Python " +
            "would make the name a new local of the function here, and Sharpy does not guess which one you meant: " +
            "declare the outer binding to write it, or declare a new local with 'let'. Reading an outer name needs " +
            "no declaration, and a comprehension is not a function: its store is its containing function's. A " +
            "type body's initializer is no function either: a field or '@static' field initializer, a " +
            "comprehension in one, or a property default that stores to a module binding (a walrus, or an 'out' " +
            "or 'ref' argument naming it) has no function to declare 'global' in, and is refused (R-SY): write " +
            "the binding from a method or function that declares 'global'. A lambda in an initializer is a " +
            "function, and its store is refused as any undeclared crossing store is. Where a function between " +
            "declares the name 'global' or 'nonlocal', the store reaches the binding that declaration names, and " +
            "the steer is its keyword.",
            "count: int = 0\n\ndef bump() -> None:\n    count += 1  # SPY0621: 'count' is the module's\n\n" +
            "def main() -> None:\n    bump()\n    print(count)",
            "Declare the outer binding to write it (this prints 1):\n" +
            "  def bump() -> None:\n      global count\n      count += 1\n" +
            "For an enclosing function's variable write 'nonlocal count'; for a new local, 'let count = 1'. " +
            "From a type body ('class C:' / '    y: int = (count := 5)'), move the store into a method that " +
            "declares 'global count'.");

        Add(dict, DiagnosticCodes.SemanticOverflow.StoreToNonVariableName,
            "Store to a name that is not a variable",
            "Semantic",
            "A store, in any form and with or without 'global' / 'nonlocal', names something that is not a " +
            "variable: a function, a class, struct, enum, union or interface, a type alias, an enclosing " +
            "function's nested def, an imported function or class, or an imported module's own name (R-KY). A " +
            "definition is not storage that a value can replace. In a method body a bare '=' over a method's " +
            "name is SPY0606 instead (R-LH).",
            "def answer() -> int:\n    return 42\n\ndef main() -> None:\n    answer = 3  # SPY0622: 'answer' is a function\n" +
            "    print(answer)",
            "Declare the new local with 'let', which binds a fresh name over the definition (this prints 3):\n" +
            "  def main() -> None:\n      let answer = 3\n      print(answer)");

        Add(dict, DiagnosticCodes.SemanticOverflow.InvalidN6Declaration,
            "Invalid 'global' or 'nonlocal' declaration",
            "Semantic",
            "A 'global' or 'nonlocal' declaration gives a name one status for the whole function it is in (rule " +
            "N6, R-RK), and this one is refused. A declaration belongs in a function body: at module level or in " +
            "a type body it is refused. 'global x' names the module's own variable or property, or one an import " +
            "binds, and never creates one; over the module's own def, class or struct it is refused, since none " +
            "is a variable. 'nonlocal x' names the nearest enclosing function that binds 'x' above the nested " +
            "def, and not a 'ref', 'out' or 'in' parameter, which a nested function cannot capture. A bare " +
            "spelling never names a backtick-escaped binding: declare one as 'global `x`'. A name may not be " +
            "declared both ways, be the function's own parameter, be used in the function before a " +
            "declaration of it (a repeat included: a use between two declarations is before the second, and a " +
            "'for x[0]' target uses 'x'), or be bound again in it: by 'let', an annotation, a 'for' / 'with' / 'except' target, " +
            "a match capture, an inline 'out' declaration, a comprehension's target, a nested def, or a local " +
            "'const' or 'type'. Declaring a 'const' or 'let' binding is SPY0225, as any write to it is.",
            "total: int = 0\n\ndef add_all() -> None:\n    global total\n" +
            "    for total in [1, 2, 3]:  # SPY0623: 'total' is declared global here\n        pass\n\n" +
            "def main() -> None:\n    add_all()\n    print(total)",
            "Bind the loop to another name and assign inside the loop (this prints 3):\n" +
            "  def add_all() -> None:\n      global total\n      for t in [1, 2, 3]:\n          total = t");
    }
}
