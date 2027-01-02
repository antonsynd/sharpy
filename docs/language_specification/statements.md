# Statements

## Expression Statement

An expression can be a statement; its value, if it has one, is discarded:

<!-- spec-sweep: fragment -->
```python
print("Hello")
obj.method()
list.append(item)
```

Three expression forms are refused as statements with SPY0603. Python evaluates each as a no-op;
none of them has a value the generated C# can discard, so Sharpy reports them at compile time:

- **A non-call expression of type `None`** — in practice a conditional expression whose arms are
  calls to functions returning `None`. It has no value to discard; write the branch as an `if`
  statement. A call (`f()`) or an `await` of type `None` is an ordinary statement.
- **A lambda** — as a statement it builds a function and drops it; call it or bind it to a name.
  A `_` placeholder partial application (`f(_)`) is a lambda too, with the same verdict.
- **A module reference** — `math` alone on a line does nothing.

The `None` literal as a statement is accepted and does nothing, and a bare reference to a function
or method (`obj.method` without the call) is accepted with a warning that the call is missing.

<!-- spec-sweep: error SPY0603 -->
```python
import math

def main() -> None:
    flag = True
    print(1) if flag else print(2)   # error SPY0603: expression statement of type 'None' must be a call; write the branch as an if statement
    lambda: 1                        # error SPY0603: a lambda cannot be an expression statement; call it or bind it to a name
    math                             # error SPY0603: a module reference cannot be an expression statement
```

The `if` statement is the spelling of the branch:

```python
def main() -> None:
    flag = True
    if flag:
        print(1)
    else:
        print(2)
```

The examples in the rest of this page use these declarations:

<!-- spec-sweep: prelude -->
```python
class User:
    name: str = ""

class Config:
    debug: bool = False

def load_config() -> Config:
    return Config()

def generate_data() -> list[int]:
    return [1, 2, 3]

def get_current_time() -> int:
    return 0

def compute() -> int:
    return 42

def my_function() -> None:
    pass
```

## Variable Declaration and Assignment

A variable is declared with `let` or `var`, a constant with `const`, and bare `=` assigns:

| Form | Syntax | Meaning |
|------|--------|---------|
| Immutable declaration | `let x = 5`, `let x: int = 5` | New variable, assigned once; type inferred, or given by the annotation |
| Mutable declaration | `var x = 5`, `var x: int = 5` | New variable that later stores may write |
| Constant | `const NAME[: T] = e` | Assign-once binding (see [Constants](#constants)) |
| Assignment | `x = e` | Writes through to the nearest existing binding of `x` |

`let` and `var` always introduce a **fresh, block-scoped** binding. Each takes a name or a tuple of
names as its target (`let a, b = 1, 2`, `var first, *rest = items`). A declaration of a name that is
already bound — in the same block, an enclosing block, the enclosing function, or the module — is a
new variable that shadows the old one for the rest of its block; it never assigns the old one. In a
function that holds for a `const` of the same block too. In expressions the two keywords introduce a
name as `(let x := e)` and `(var x := e)` (see [Walrus Operator](walrus_operator.md#let-and-var-in-a-walrus)).

The two differ in what may follow:

- A **`let`** binding is assigned once, by its initializer, which it must have (`let x: int` is
  SPY0104). Every later store to it is refused (SPY0225): `=`, an augmented assignment, a tuple or
  star target, a walrus, and passing it as a `ref` or `out` argument. Only the binding is fixed: a
  list bound by `let` can still be appended to.
- A **`var`** binding takes stores, and may be declared with a type and no initializer (`var x: int`)
  as long as it is assigned before it is read (see [Bare Declarations](#bare-declarations)).

At module level both need a type (see [Module-Level Declaration Rules](#module-level-declaration-rules)).

<!-- spec-sweep: output -->
```python
def main() -> None:
    var count = 0                  # Inferred as int
    let name: str = "Alice"        # Annotated
    let a, b = 1, 2                # Tuple target
    let first, *rest = [1, 2, 3]   # Starred target
    count = count + 1              # Bare '=' writes through to 'count'
    print(count, name, a, b, first, rest)   # 1 Alice 1 2 1 [2, 3]
```

<!-- spec-sweep: error SPY0225 -->
```python
def main() -> None:
    let count = 0
    count = count + 1       # ERROR: SPY0225, a 'let' binding is assigned once; declare it with 'var'
    print(count)
```

**Shadowing.** Because a declaration is always fresh, it is how a block introduces its own variable
under a name that is already in use; bare `=` of that name inside the block would instead assign
the outer variable:

<!-- spec-sweep: output -->
```python
def main() -> None:
    var x = 5
    if x > 0:
        let x = 10          # New block-local 'x'; the outer 'x' is untouched
        print(x)            # 10
    print(x)                # 5
    x = 7                   # Bare '=' writes through to the outer 'x'
    print(x)                # 7
```

**Stage 1 transition (#1974).** Sharpy is moving to keyword-only declarations in stages. In Stage 1,
which is the current language, the keywordless forms still declare: bare `x = e` on a name that is
not yet bound declares it, and annotated `x: T = e` declares a new variable, shadowing any existing
one but a `const` of the same block (SPY0225). A variable declared this way takes stores, as a `var`
does. Stage 2 (#1974) makes `let` or `var` required for a new variable and makes bare `=`
write-through only. The keywordless forms are shown below because Stage 1 code still uses them:

<!-- spec-sweep: output -->
```python
def main() -> None:
    count: int = 0         # Annotated declaration (Stage 1)
    name = "Alice"         # Bare '=' on a new name declares it (Stage 1)
    items = [1, 2, 3]      # Inferred as list[int]
    count = count + len(items)
    print(count, name)     # 3 Alice
```

**`auto` (deprecated; use `let` or `var`).** `x: auto = e` is the Stage 1 spelling of `var x = e`;
`auto` is retired in Stage 2 (#1974):

<!-- spec-sweep: output -->
```python
def main() -> None:
    count: auto = 0          # Deprecated: write 'var count = 0'
    items: auto = [1, 2, 3]  # Deprecated: write 'let items = [1, 2, 3]'
    print(count, items)      # 0 [1, 2, 3]
```

## Module-Level Declaration Rules

At module level (outside any function or class), variable declarations have additional constraints.

### `let` and `var` at Module Level

A module declares a variable with `let x: T = e` (assigned once) or `var x: T = e` (mutable; the
keywordless `x: T = e` means the same), and a constant with `const`:

<!-- spec-sweep: output -->
```python
let start: int = compute()
var hits: int = 0

def record() -> None:
    global hits
    hits += 1

def main() -> None:
    record()
    print(start, hits)      # 42 1
```

A store to a module's `let` is refused (SPY0225), in the module and from any module that imports
it, whatever spelling reaches it (`from m import x`, `m.x`, an alias of the module). In the emitted C# it
is a plain `public static` field, so a C# consumer can still write it.

In a class, struct or interface body `var x: T = e` declares a field, as the keywordless `x: T = e`
does, and needs its type (SPY0340 without one). A `let` is refused there (SPY0340, with the steer
"declare a field as 'x: T = ...' or a constant as 'const X = ...'"), and in a union or enum body both
are the body grammar's parser error. **Aim (#1974, B6):** a field is declared with `let` too.

### One Declaration per Name

Two module-level declarations of one variable or constant name are refused at the second one in the
text, whichever of `let`, `var`, `const` and the keywordless form each uses (SPY0204; SPY0225 where a
variable would take the name of a `const` above it):

<!-- spec-sweep: error SPY0204 -->
```python
x: int = 1
x: str = "two"          # ERROR: SPY0204, 'x' is already defined

def main() -> None:
    print(x)
```

### Type Annotation Required

Module-level variables MUST have explicit type annotations. Writing one from a function takes
`global` (see [Variable Scoping](variable_scoping.md#global-and-nonlocal-declarations)):

```python
# ✅ Valid module-level declarations
counter: int = 0
name: str = "default"
items: list[int] = []
data: Config | None = None
```

<!-- spec-sweep: fragment -->
```python
# ❌ Invalid - no type annotation at module level
x = 42                  # ERROR: requires type annotation
name = "hello"          # ERROR: requires type annotation
let limit = 10          # ERROR: a 'let' at module level needs a type
```

**Rationale:** This rule eliminates ambiguity between static field declarations and executable statements, which would otherwise look identical syntactically.

### No Executable Statements

Bare expression statements are not allowed at module level:

<!-- spec-sweep: fragment -->
```python
# ❌ NOT allowed at module level
print("hello")          # ERROR: executable statement not allowed
my_function()           # ERROR: executable statement not allowed
obj.method()            # ERROR: executable statement not allowed
1 + 2                   # ERROR: executable statement not allowed

# ✅ Move into main() or another function
def main():
    print("hello")      # OK inside function
    my_function()       # OK inside function
```

### Function Calls in Initializers

Function calls ARE allowed as part of a variable initializer:

```python
# ✅ Valid - function call is part of initialization
config: Config = load_config()
data: list[int] = generate_data()
timestamp: int = get_current_time()
```

### Inside Functions

Inside functions (including `main()`), `let` and `var` declare with type inference (and, in Stage 1,
so does bare `=` on a new name):

<!-- spec-sweep: output -->
```python
def main():
    let x = 42              # ✅ OK - inferred as int
    let result = compute()  # ✅ OK - inferred from return type
    name = "hello"          # ✅ OK in Stage 1 - inferred as str
    print(x, result, name)  # 42 42 hello
```

## Bare Declarations

> **Ruled, not yet implemented (R-RH and R-RT, 2026-11-24 and 2026-11-25).** A local declaration will need an initializer, except a `var` local whose type has a default (a value type, `T | None`, `T?`), which may be declared without one and reads as that default. This section describes what the compiler does today.

Sharpy allows variable declarations without initialization (bare declarations). The variable must be assigned on all control-flow paths before it is read — use-before-assign is a compile-time error (SPY0600). See `variable_declaration.md` for details.

```spy
def choose(condition: bool) -> None:
    x: int
    if condition:
        x = 1
    else:
        x = 2
    print(x)  # OK — assigned on all paths
```

<!-- spec-sweep: error SPY0600 -->
```spy
def never_assigned() -> None:
    y: int
    print(y)  # ERROR SPY0600 — used before being assigned
```

**Class and struct fields** can also be declared without initialization if they are assigned in `__init__`:

```python
class Person:
    # Field declarations (no initializer required)
    name: str
    age: int

    # Optional: fields with default values
    active: bool = True

    def __init__(self, name: str, age: int):
        # All fields without defaults must be assigned in __init__
        self.name = name
        self.age = age
```

> **Ruled, not yet implemented (R-RQ, 2026-11-25).** Once fields are declared with `let` or `var`, a `var` field of a class whose type has a default (a value type, `T | None`, `T?`) may be left unassigned and reads as that default; a `let` field and a field of a non-nullable reference type must be assigned, as the comment above says. The compiler checks neither today.

## Declaration Keywords

Sharpy has three declaration keywords: `let` for a fresh binding that is assigned once, `var` for a
fresh binding that takes stores, and `const` for a constant. `val` and `let mut` are not Sharpy syntax:

<!-- spec-sweep: output -->
```python
def main() -> None:
    var x = 5              # Mutable, type inferred
    let y: int = 10        # Assigned once, type explicit
    const Z = 15           # Constant
    x = x + y + Z          # Bare '=' writes through to 'x'
    print(x)               # 30
```

<!-- spec-sweep: error SPY0103 -->
```python
def main() -> None:
    val z = 15             # ERROR (SPY0103): 'val' is not a keyword
```

## Constants

Constants are declared with `const` and are assign-once. The initializer may be any expression: a
compile-time constant lowers to C# `const`, anything else to `static readonly`:

<!-- spec-sweep: output -->
```python
# Module-level constants
const PI: float = 3.14159
const MAX_SIZE: int = 1000
const APP_NAME = "MyApp"       # Type inferred as str
const DEBUG: bool = True
const ANSWER: int = compute()  # Runtime initializer: emits 'static readonly'

def main() -> None:
    print(PI, MAX_SIZE, APP_NAME, DEBUG, ANSWER)   # 3.14159 1000 MyApp True 42
```

**Class-Level Constants:**

Constants can also be declared within classes. Class-level constants are implicitly `@static` (matching C# semantics where class constants are always static):

```python
class Math:
    const PI: float = 3.14159265358979
    const E: float = 2.71828182845904
    const TAU: float = 6.28318530717958

    @static
    def circle_area(radius: float) -> float:
        return Math.PI * radius ** 2

class HttpStatus:
    const OK: int = 200
    const NOT_FOUND: int = 404
    const INTERNAL_ERROR: int = 500

def main() -> None:
    # Access via class name (constants are implicitly static)
    print(Math.PI)           # 3.14159265358979
    print(HttpStatus.OK)     # 200

    # Cannot access via instance (they're static, not per-instance)
    m = Math()
    print(m.PI)              # Works but discouraged; prefer Math.PI
```

**Note:** There is no such thing as a per-instance constant. Use a read-only property (`property get`) with a backing field or `@final` field (if added in a future version) for per-instance immutability.

Constants cannot be reassigned:

<!-- spec-sweep: error SPY0225 -->
```python
const X: int = 5
X = 10                 # ERROR: cannot assign to constant
```

*Implementation*
- *✅ Native - Direct mapping to C# variable declarations and `const`. `let x = e` emits the same C#
  local declaration as a Stage 1 keywordless declaration (`var x = e`, or the annotated type); a
  `let` that shadows is versioned like an annotated shadow (`x_1`).*
