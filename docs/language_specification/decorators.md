# Decorators

Decorators modify the behavior of functions, members, methods, and classes.

**Decorator Ordering:**

When multiple decorators are applied, they are processed bottom-up (closest to the definition first), matching Python semantics:

<!-- spec-sweep: fragment -->
```python
@A
@B
def foo():
    ...
# Equivalent to: foo = A(B(foo))
```

For Sharpy's built-in decorators (`@virtual`, `@override`, `@abstract`, `@final`, etc.), the order typically doesn't matter since they're metadata flags rather than transforming decorators. However, it's conventional to place them in a consistent order:

<!-- spec-sweep: fragment -->
```python
# Recommended ordering (when applicable)
@virtual         # Inheritance behavior
@static
@override
@final
@public          # Access modifiers last
@protected
@private
@internal
```

Note that Sharpy does not support any version of class methods equating to Python's `@classmethod` decorator. However, it does support something like Python's `@staticmethod`, which is named `@static` in Sharpy. See [static_methods.md](static_methods.md) and [class_methods.md](class_methods.md) respectively for details.

## Access Modifiers

| Decorator | C# Equivalent | Visibility |
|-----------|---------------|------------|
| `@public` (can be omitted, it is the default) | `public` | Everyone |
| `@protected` or `_name` | `protected` | Class and derived |
| `@private` or `__name` | `private` | Declaring class only |
| `@internal` | `internal` | Same assembly |

**Host kind:** the table is for a class member. A struct is sealed, so in a **struct** the `_name`
convention means `private` (C# has no protected struct member), and an explicit `@protected` on a
struct member is refused (`SPY0415`, like `@virtual` on a struct method) -- see
[structs.md](structs.md#visibility). At module level (no host type) `_name` means `internal`.

**Backtick escape:** the convention reads the name as written. A backtick-escaped name
(`` `_m` ``, `` `__m` ``) is a literal and carries **no** convention: it is `public` on every
host -- class, struct, interface and module -- unless an access decorator says otherwise. This is
how an interface member keeps an underscore spelling: interface members are public in .NET, so a
bare `_m`/`__m` in an interface is refused (`SPY0707`) -- see
[interfaces.md](interfaces.md#member-names-and-access).

**Assembly Boundaries for `@internal`:**

In Sharpy, an assembly corresponds to a compiled project. Assembly boundaries are defined by:

- A `.spyproj` project file defines a single assembly
- All `.spy` files in the same project compile to the same assembly
- Each referenced project becomes a separate assembly

`@internal` members are accessible from any file within the same project but not from other projects that reference it.

<!-- spec-sweep: fragment -->
```python
# In mylib/internal_utils.spy (part of mylib.spyproj)
@internal
def helper_function() -> None:
    pass

# In mylib/public_api.spy (same project) - OK
from mylib.internal_utils import helper_function  # ✅ Same assembly

# In app/main.spy (different project referencing mylib) - ERROR
from mylib.internal_utils import helper_function  # ❌ Different assembly
```

```python
class Example:
    @private
    def internal_method(self) -> None:
        pass

    # Naming convention also works
    def _protected_method(self) -> None:
        pass

    def __private_method(self) -> None:
        pass
```

> **Note:** When `@public` overrides a naming-convention access level (e.g., `@public __should_be_public`),
> the generated C# member retains the underscore prefix (`public int __ShouldBePublic`). Downstream C#
> analyzers (StyleCop, Roslyn analyzers) may flag this as a naming violation on the generated output.
> These warnings on generated code can be safely ignored.

*Implementation: ✅ Native - Direct mapping to C# access modifiers.*

## Method Modifiers

| Decorator | C# Equivalent | Notes |
|-----------|---------------|-------|
| `@static` | `static` | Class-level method, no `self` parameter. Can be omitted if the first parameter is not `self`. It is a compile-time error to use it on a method with `self` as the first parameter. |
| `@override` | `override` | Override virtual/abstract base method |
| `@virtual` | `virtual` | Method can be overridden by subclasses |
| `@abstract` | `abstract` | Must be overridden, no implementation |
| `@final` (method) | `sealed override` | Prevents further overriding |
| `@final` (class) | `sealed class` | Prevents inheritance |
| `@abstract` (class) | `abstract class` | Cannot be instantiated, may contain abstract members |
| `@test` | `[Fact]` | Marks a test method for xUnit discovery. See [unittest.md](unittest.md) |

```python
class Calculator:
    @static
    def add(x: int, y: int) -> int:
        return x + y

    # Also valid, `@static` is implied when the method
    # does not have `self` as the first parameter.
    def subtract(x: int, y: int) -> int:
        return x - y

    @virtual
    def compute(self, x: int) -> int:
        return x * 2

    @override
    def __str__(self) -> str:
        return "Calculator"

class ScientificCalculator(Calculator):
    @override
    def compute(self, x: int) -> int:
        return x ** 2

    @final
    @override
    def __str__(self) -> str:
        return "ScientificCalculator"

@final
class CannotBeExtended:
    """This class cannot be subclassed."""
    pass

def main() -> None:
    result = Calculator.add(5, 3)        # Static method call
    calc = ScientificCalculator()
    print(result)                        # 8
    print(calc.compute(4))               # 16 (overridden method)
```

It is WRONG to use `@static` on a method that has `self` as the first parameter, as that makes
it an instance method. The compiler refuses it (SPY0322) — on methods, property accessors and
event accessors alike, in classes, structs and interfaces.

<!-- spec-sweep: error SPY0322 -->
```python
class Calculator:
    # WRONG: `self` makes this an instance method
    @static
    def reverse_add(self, x: int, y: int) -> int:
        return x + y
```

**Note:** Sharpy uses `@final` rather than C#'s `sealed` keyword to align with Python's `typing.final` decorator and Java's `final` keyword. The compiled output uses C#'s `sealed` keyword.

**Abstract Classes:**

Classes can be marked `@abstract` to indicate they cannot be instantiated directly and may contain abstract members. A class with any abstract members must be marked `@abstract`.

**Streamlined Abstract Method Syntax:**

Methods in an `@abstract` class with an ellipsis (`...`) body are automatically treated as abstract - no explicit `@abstract` decorator is needed on the method. You can also use the inline ellipsis syntax for maximum brevity:

```python
@abstract
class Shape:
    name: str

    def __init__(self, name: str):
        self.name = name

    # Implicit abstract - ellipsis body in @abstract class
    def area(self) -> float: ...
    def perimeter(self) -> float: ...

    # Non-abstract methods have real implementations
    def describe(self) -> str:
        return f"{self.name} with area {self.area()}"

class Circle(Shape):
    radius: float

    def __init__(self, radius: float):
        super().__init__("Circle")
        self.radius = radius

    @override
    def area(self) -> float:
        return 3.14159 * self.radius ** 2

    @override
    def perimeter(self) -> float:
        return 2 * 3.14159 * self.radius

def main() -> None:
    # shape = Shape("test")    # ERROR: Cannot instantiate abstract class
    circle = Circle(5.0)       # OK
    print(circle.describe())   # "Circle with area 78.53975"
```

The explicit `@abstract` decorator on methods is still supported but optional when using ellipsis body in an `@abstract` class.

**Abstract method body conventions:**
- `...` (ellipsis) = abstract, no implementation — requires `@abstract` class or interface context
- `pass` = concrete empty body (default implementation)
- Body-less (no colon, no body) = **deprecated** (emits SPY0464 warning), use `...` instead

```python
@abstract
class Shape:
    # Preferred forms:
    def area(self) -> float: ...           # Implicit abstract (preferred)

    @abstract
    def perimeter(self) -> float: ...      # Explicit abstract with ellipsis body

    @abstract
    def volume(self) -> float              # DEPRECATED: body-less form (SPY0464 warning)
```

**Note:** Ellipsis body in a *non-abstract* class generates a `NotImplementedException` stub instead of an abstract method:

```python
class TodoService:
    def not_done_yet(self) -> int: ...     # Generates: throw new NotImplementedException()
```

*Implementation: ✅ Native - Direct mapping to C# keywords.*


## Memoization (`@lru_cache`, `@cache`)

`@lru_cache` and `@cache` memoize a function or method: a call whose arguments were seen before
returns the stored result without running the body. They are built-in decorators, so no import is
needed; `from functools import lru_cache` (or `cache`) is also accepted and binds the same decorator,
so Python code that spells the import compiles unchanged.

| Spelling | Capacity |
|----------|----------|
| `@lru_cache` | 128 entries (Python's default), least-recently-used evicted first |
| `@lru_cache(maxsize=N)` / `@lru_cache(N)` | `N` entries, least-recently-used evicted first |
| `@lru_cache(maxsize=None)`, `@cache` | unbounded, nothing is evicted |
| `@lru_cache(maxsize=0)` | nothing is cached: every call runs the body |

<!-- spec-sweep: output -->
```python
from functools import lru_cache

calls: list[int] = []

@lru_cache(maxsize=2)
def square(n: int) -> int:
    calls.append(n)
    return n * n

@lru_cache(maxsize=0)
def ident(n: int) -> int:
    calls.append(n)
    return n

def main():
    square(3)
    square(3)          # hit: the body does not run
    square(4)
    square(5)          # evicts 3, the least recently used
    square(3)          # miss: recomputed
    print(len(calls))  # 4
    ident(1)
    ident(1)           # maxsize=0 caches nothing
    print(len(calls))  # 6
```

**Rules:**
- `maxsize` must be an integer literal or `None` (SPY0442), and not negative (SPY0442 — CPython
  treats a negative `maxsize` as `0`; Sharpy refuses it).
- A `maxsize` past `2147483647` (`int.MaxValue`, the runtime cache's size type) saturates to it: the
  cache is bounded at 2147483647 entries rather than at the literal's value — a documented deviation
  (`docs/deviations.yaml`, `lru-cache-maxsize-saturates`).
- The decorators apply to functions and methods only (SPY0443); `@cache` takes no arguments.
- The import binds the decorator under its own name: `from functools import lru_cache as memo` is
  refused (SPY0301), and the module-qualified spelling `@functools.lru_cache` is not supported
  (SPY0444).

<!-- spec-sweep: error SPY0301 -->
```python
from functools import lru_cache as memo   # ERROR SPY0301: a compiler decorator cannot be aliased

@memo
def f(k: int) -> int:
    return k
```

*Implementation: ✅ Native - the wrapper, its cache field and accessors are emitted by the compiler;
the cache is `Sharpy.LruCache<TKey, TResult>` in the functools module's runtime assembly.*


## Bracket Attribute Syntax (`@[...]`)

C# attributes are applied using bracket syntax: `@[AttributeName]`. This is the **only** way to emit C# `[Attribute]` annotations — regular `@decorator` syntax is reserved for Sharpy language keywords.

### Syntax

```
bracket_attribute ::= '@[' qualified_name [ '(' [ arguments ] ')' ] ']' NEWLINE
```

### Key Rules

- **Automatic name mangling**: Names inside `@[...]` follow the same snake_case → PascalCase mangling as the rest of Sharpy. Write `@[serializable]`, not `@[Serializable]`.
- **Keyword arguments mangled**: `entry_point="Func"` becomes `EntryPoint = "Func"` in the emitted C#.
- **Backtick escape**: Use backticks to bypass mangling for non-obvious names: `` @[`SerializableAttribute`] `` emits `[SerializableAttribute]` verbatim.
- **Unknown `@decorators` are rejected**: `@serializable` is a compile-time error (SPY0444). The error message suggests the bracket equivalent.
- **The bracket name must resolve to a type**: the mangled name is looked up both as written and with C#'s `Attribute` suffix, against the types the program declares and the namespaces the file has in scope. A name that denotes nothing is a compile-time error (SPY0495) naming both spellings it looked for. An attribute outside the always-in-scope namespaces must be written qualified (`@[system.component_model.default_value(42)]`) or reached through an import of its namespace, exactly as the equivalent C# needs a `using`.

### Argument Restrictions

Bracket attribute arguments must be **compile-time constants**, matching C# attribute argument restrictions:
- String, int, float, bool literals
- `None` (maps to `null`)
- Enum member access (e.g., `StringComparison.ordinal`)
- `type(X)` (maps to `typeof(X)` in C#)
- Negative numeric literals (e.g., `-42`, `-3.14`)
- Constant references — a `const` declaration that is itself a compile-time constant, at any host
- Folded constant expressions (`"a" + "b"`, `1 + 2`) and conditionals of constants

A C# attribute argument *is* a constant expression, so this list is the same one a parameter default
reads, decided by the same fact (see
[Function Default Parameters](function_default_parameters.md)). Everything else is rejected at
compile time with SPY0425: variable references, function calls other than `type()`, and operators
that lower to runtime calls.

An attribute on a method of a class, struct or interface has its arguments type-checked in the
type body, each as an expression in the scope the method's declaration stands in. A bare name there
reads the type's members as any class-body position does
([Variable Scoping](variable_scoping.md#the-class-bodys-own-positions-read-every-member-it-declares)):
a sibling `const` declared earlier or later is read, and one that an outer binding also names is
SPY0619. The constants it accepts are a parameter default's (a `const`, an int enum's member and its
`.value`, a referenced type's literal field or enum member, an imported module's literal), except that a
`decimal` constant is never an attribute argument, since C# has no `decimal` attribute argument.
Every other bound name is SPY0425.

An attribute anywhere else — on a module-level function, a type, a field — is not type-checked yet
(#2779). There, the operators whose lowering depends on operand types — `*` (string repetition),
`//`, `%`, `**`, and ordering comparisons — are refused even when their operands are literals;
write the folded value.

```python
const MSG: str = "Use bar() instead"
const LOUD: bool = True

# ✅ A const reference, a fold, and a conditional of constants
@[obsolete(MSG)]
def foo() -> None:
    pass

@[obsolete("a" + "b", DiagnosticId="x" if LOUD else "y")]
def bar() -> None:
    pass

# ❌ A const whose initializer is a call is not compile-time at any position
const DYNAMIC: str = str(max(4, 1))    # emits 'static readonly', not 'const'
# @[obsolete(DYNAMIC)]                 # ERROR SPY0425: 'DYNAMIC' is not a compile-time constant:
#                                      #                its initializer is a call

# ❌ str repetition lowers to a call
# @[obsolete("ab" * 2)]                # ERROR SPY0425
```

### Known Decorators vs. Bracket Attributes

| Category | Syntax | Behavior |
|----------|--------|----------|
| Built-in modifier (`@virtual`, `@static`, etc.) | `@name` | Maps to C# keyword modifier. No arguments allowed. |
| Sharpy keyword (`@deprecated`, `@dataclass`, `@test`, etc.) | `@name(...)` | Special Sharpy semantics |
| C# attribute | `@[name(...)]` | Emitted as C# `[Attribute]` with PascalCase mangling |

**Note:** `@[final]` means the C# attribute `[Final]` — it is NOT the Sharpy `@final` keyword. Bracket attributes and language decorators are completely separate. Since no `Final`/`FinalAttribute` type exists, `@[final]` is refused with SPY0495 and a pointer back to the `@final` decorator; the same holds for `@[abstract]`, `@[override]` and `@[static]`.

> **Source generators** also use `@[Name]` syntax. If a bracket attribute resolves to a class extending `SourceGenerator` (from `sharpy.generators`), the compiler invokes the generator at compile time and merges the produced Sharpy source into the compilation. See [source_generators.md](source_generators.md) for details.

### Examples

```python
# Simple attribute
@[serializable]
class Config:
    pass

# Attribute with argument
@[obsolete("Use bar() instead")]
def foo() -> None:
    pass

# Dotted (qualified) attribute name
@[system.serializable]
class Data:
    pass

# Multiple arguments with keyword.
#
# NOTE: `dll_import` is shown for its ARGUMENT SHAPE only — a positional plus a keyword. The
# attribute itself is not reachable today: `DllImport` is not exported by any importable module,
# so every `@[dll_import(...)]` spelling is refused with SPY0495 ("names no attribute type that is
# in scope"), bodied or not. Sharpy has no `extern` form for a P/Invoke declaration to attach to
# either, so a bodied function carrying it could not produce valid C# even if the name resolved
# (#1430). Read the two arguments, not the attribute.
@[obsolete("Superseded", DiagnosticId = "SPY1")]
def legacy() -> None: ...

# Combining Sharpy modifier with bracket attribute
class Service:
    @virtual
    @[obsolete("Will be removed in v2")]
    def legacy_method(self) -> None:
        pass

# type() maps to typeof() in attribute arguments
@[system.diagnostics.debugger_type_proxy(type(str))]
class MyList:
    pass

# Multiple bracket attributes on same declaration
@[serializable]
@[obsolete("Use NewConfig instead")]
class OldConfig:
    pass

# Bracket attribute on a field
class Widget:
    @[system.component_model.default_value(42)]
    value: int

# Backtick escape for verbatim names
@[`SerializableAttribute`]
class RawName:
    pass
```

*Implementation: ✅ Emitted as C# attributes via Roslyn SyntaxFactory.*

### Custom Attribute Classes

You can define your own .NET attributes by subclassing `System.Attribute`. Custom attributes are regular Sharpy classes — they follow the same syntax for fields, constructors, and inheritance.

#### Defining a Custom Attribute

<!-- spec-sweep: prelude -->
```python
from System import Attribute

class AuthorAttribute(Attribute):
    name: str
    year: int

    def __init__(self, name: str, year: int):
        super().__init__()
        self.name = name
        self.year = year
```

This compiles to a standard C# attribute class:
```csharp
public class AuthorAttribute : System.Attribute
{
    public string Name;
    public int Year;
    public AuthorAttribute(string name, int year) : base()
    {
        this.Name = name;
        this.Year = year;
    }
}
```

#### Applying Custom Attributes

Apply your custom attribute using the same `@[...]` bracket syntax. Name mangling applies — write the snake_case version:

```python
@[author_attribute("Alice", 2026)]
class Library:
    pass

# Keyword arguments work the same way
@[author_attribute("Bob", year=2025)]
class Archive:
    pass
```

Custom attributes can be applied to any target that supports bracket attributes: classes, structs, methods, fields, interfaces, unions, events, and properties.

#### Controlling Attribute Targets and Multiplicity

Use `@[attribute_usage(...)]` on your custom attribute class to restrict where it can be applied and whether it can be applied multiple times:

```python
from System import Attribute

@[attribute_usage(AttributeTargets.method, allow_multiple=True)]
class LogAttribute(Attribute):
    level: str

    def __init__(self, level: str):
        super().__init__()
        self.level = level

class Service:
    @[log_attribute("info")]
    @[log_attribute("debug")]
    def process(self) -> str:
        return "ok"
```

#### Reading Attributes at Runtime

Custom attributes are baked into the .NET assembly as metadata and can be retrieved via reflection:

<!-- spec-sweep: output -->
```python
from System import Attribute

@[author_attribute("Alice", 2026)]
class Library:
    pass

def main():
    lib = Library()
    obj: object = lib
    t = obj.get_type()
    attrs = Attribute.get_custom_attributes(t)
    for a in attrs:
        author = a as? AuthorAttribute
        if author is not None:
            print(author.name)   # Alice
            print(author.year)   # 2026
```

**Note:** Attribute validation (e.g., verifying the attribute class exists, constructor signatures match) is deferred to the C# compiler, consistent with Axiom 1 (.NET compatibility first).

## `@deprecated` Decorator

The `@deprecated` decorator is a Sharpy language keyword that maps to C#'s `[Obsolete]` attribute:

```python
@deprecated("Use new_method instead")
def old_method() -> None:
    pass
```

This is equivalent to `@[obsolete("Use new_method instead")]` but uses the Pythonic `@deprecated` name (PEP 702). Requires exactly one string argument.

### Constructors: `@deprecated` applies, `@must_use` does not

`@deprecated` on an `__init__` overload warns (SPY0466) at every construction that resolves to
that overload — including the single-`__init__` case (#1536):

<!-- spec-sweep: output -->
```python
class Widget:
    value: int

    @deprecated("Use Widget(str, str)")
    def __init__(self, n: int):
        self.value = n

    def __init__(self, a: str, b: str):
        self.value = len(a) + len(b)

def main() -> None:
    w = Widget(5)        # SPY0466: resolves to the deprecated int overload
    v = Widget("a", "b") # no warning
    print(w.value + v.value)   # 7
```

`@must_use` on `__init__` is **not applicable**: must-be-used semantics belongs to the
constructed *type*, and `@must_use` on the class already draws SPY0480 for a discarded
construction through the type channel (verified by the
`decorators/must_use_class_discarded_1536` fixture):

<!-- spec-sweep: output -->
```python
@must_use
class Widget:
    n: int

    def __init__(self, n: int):
        self.n = n

def main() -> None:
    Widget(3)            # SPY0480: value of '@must_use' type 'Widget' is silently discarded
    w = Widget(4)        # no warning
    print(w.n)           # 4
```

## Flexible Argument Decorators

> **Dropped** — `@kwargs` and `@dynamic_kwargs` were removed from the roadmap. Compiler-understood transforming decorators violate the "no magic" principle, and `@dynamic_kwargs` conflicts with Axiom 3 (type safety). Named arguments with default values and user-defined option structs provide equivalent functionality without invisible code generation. See [SRP-0001](../rejected_proposals/SRP-0001-kwargs-decorator.md) and [SRP-0002](../rejected_proposals/SRP-0002-dynamic-kwargs-decorator.md) for full rationale.
