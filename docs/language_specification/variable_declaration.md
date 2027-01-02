# Variable Declaration and Assignment

A variable is declared with `let` (assigned once) or `var` (mutable), a constant with `const`; a
field, and in Stage 1 any variable, is an annotated declaration without a keyword. Bare `=` assigns to
an existing binding.

| Form | Syntax | Where | Meaning |
|------|--------|-------|---------|
| Inferred | `let x = 5`, `var x = 5` | Function bodies | New local; type inferred from the initializer |
| Annotated | `let x: int = 5`, `var x: int = 5` | Module, function | New variable; type given by the annotation |
| Constant | `const NAME[: T] = e` | Module, class, function | Assign-once binding |
| Assignment | `x = e` | Anywhere a statement is allowed | Writes through to the nearest existing `x` |

**`let` and `var`**

Both introduce a fresh, block-scoped variable. A `let` is assigned by its initializer and never again:
a later store is refused (SPY0225), as is passing it by `ref` or `out`. A `var` takes stores. Only the
binding is fixed: the object a `let` names can still change.

<!-- spec-sweep: output -->
```python
def main() -> None:
    let names = ["a"]
    names.append("b")          # Changes the list, not the binding
    var count = 0
    count += len(names)        # A 'var' takes stores
    print(names, count)        # ['a', 'b'] 2
```

<!-- spec-sweep: error SPY0225 -->
```python
def main() -> None:
    let count = 0
    count += 1                 # ERROR: SPY0225, a 'let' binding is assigned once; declare it with 'var'
    print(count)
```

**Form 1: with Type Inference**

Without an annotation the type is inferred from the initializer:

<!-- spec-sweep: output -->
```python
def main() -> None:
    let count = 0              # Inferred as int
    let name = "Alice"         # Inferred as str
    let items = [1, 2, 3]      # Inferred as list[int]
    let pi = 3.14159           # Inferred as float
    print(count, name, items, pi)   # 0 Alice [1, 2, 3] 3.14159
```

**Form 2: with a Type Annotation**

<!-- spec-sweep: output -->
```python
class User:
    name: str = ""

def main() -> None:
    let count: int = 0
    let items: list[int] = [1, 2, 3]
    let user: User | None = None
    print(count, items, user is None)   # 0 [1, 2, 3] True
```

A `let` always takes an initializer. A `let` or a `var` is always a new variable, even when the name
is already bound — it shadows the existing binding for the rest of its block rather than assigning it
(see [Variable Shadowing](variable_scoping.md#variable-shadowing)). At module level both need a type
(see [Module-Level vs Function-Level Variables](#module-level-vs-function-level-variables)). In a
class, struct or interface body `var x: T = ...` declares a field, as `x: T = ...` does, and a `let` is
refused (SPY0340; **aim, #1974 B6:** a field takes `let` too). In a union or enum body both are that
body grammar's parser error.

**Stage 1: keywordless declarations (#1974)**

In Stage 1 — the current language — the forms that predate the keywords still declare, and what they
declare takes stores, as a `var` does. An annotated `x: T = e` declares a new variable (inside a
function, or at module level as a static field), and bare `x = e` on a name that is not yet bound
declares it inside a function. Stage 2 (#1974) makes `let` or `var` required for a new variable and
bare `=` write-through only:

<!-- spec-sweep: output -->
```python
# Module level (static fields) - explicit type REQUIRED in Stage 1
counter: int = 0
config: str = "default"

def main():
    count: int = 0         # Annotated declaration
    name = "Alice"         # Bare '=' on a new name declares it
    count = count + 1      # Bare '=' on an existing name assigns it
    print(counter, config, count, name)   # 0 default 1 Alice
```

Bare `=` never declares at module level: `count = 0` there is an executable statement (SPY0340).

**Deprecated: `auto`**

`x: auto = e` is the Stage 1 spelling of `var x = e`. It is deprecated — write `let` or `var` — and is
retired in Stage 2 (#1974):

<!-- spec-sweep: output -->
```python
def main():
    count: auto = 0          # Deprecated: 'var count = 0'
    items: auto = [1, 2, 3]  # Deprecated: 'let items = [1, 2, 3]'
    print(count, items)      # 0 [1, 2, 3]
```

## Bare Declarations (Declare-Then-Assign)

> **Ruled, not yet implemented (R-RH and R-RT, 2026-11-24 and 2026-11-25).** A local declaration will need an initializer, except a `var` local whose type has a default (a value type, `T | None`, `T?`), which may be declared without one and reads as that default. This section describes what the compiler does today.

Sharpy allows variable declarations without initialization, spelled `var x: T` or `x: T` (a `let`
always takes an initializer — `let x: int` is SPY0104). The variable must be assigned on all control-flow paths
before it is read — use-before-assign is a compile-time error (SPY0600):

```spy
def choose(condition: bool) -> None:
    x: int
    if condition:
        x = 1
    else:
        x = 2
    print(x)  # OK — x is assigned on all paths
```

<!-- spec-sweep: error SPY0600 -->
```spy
def never_assigned() -> None:
    y: int
    print(y)  # ERROR SPY0600 — y is used before being assigned
```

<!-- spec-sweep: error SPY0600 -->
```spy
def one_path(condition: bool) -> None:
    z: int
    if condition:
        z = 1
    print(z)  # ERROR SPY0600 — z is not assigned on the else path
```

Definite assignment follows the **emitted** control flow, and Sharpy's analysis is more precise
than C#'s in three places. A bare local it proves assigned is emitted with a definite
initializer (`= default!`) so the C# compiler agrees:

- **`except` handlers** are entered from the state at the `try` statement's *entry*: a local
  assigned before the `try` is definitely assigned in every handler, `else`, `finally`, and
  after the statement; a local assigned only inside the try body is not (the exception may be
  raised before the assignment). Struct fields assigned in `__init__` follow the same rule.
- **Loop `else`** bodies run whenever the loop ends without `break`, so a local assigned in the
  `else` body (or on every path through the body *and* the `else`) is definitely assigned after
  the loop.
- **`defer` bodies** run at scope exit, after every statement of the enclosing scope, so a
  deferred read of a local assigned *later* in that scope is definitely assigned (bodies run in
  LIFO order).
- **Lambda and nested `def` bodies** run when the closure is *called*, not where it is written, so
  they are judged by the same deferred-read rule: a read of a local assigned *later* in the
  enclosing scope is definitely assigned, but a local assigned *nowhere* in the enclosing function
  is refused (SPY0600) even though its flow position alone would not catch it — the closure could
  be called after the enclosing function returns.

```spy
def risky(flag: bool) -> int:
    if flag:
        raise ValueError("boom")
    return 1

def handlers(flag: bool) -> None:
    x: int
    y: int
    x = 10
    try:
        y = risky(flag)
    except ValueError:
        print(x)          # OK — x was assigned before the try
    else:
        print(x, y)       # OK — y is assigned when the try body completed

def loop_else(items: list[int]) -> None:
    x: int
    for i in items:
        x = i
    else:
        x = -1
    print(x)              # OK — the else body assigned x on the no-break path

def closures() -> None:
    x: int
    def inner() -> None:
        print(x)          # OK — inner() runs after `x = 3` below, not where it's defined
    x = 3
    inner()
```

`defer` is an experimental feature ([#1023](https://github.com/antonsynd/sharpy/issues/1023)); without `--enable-feature=defer` it is refused (SPY0331):

<!-- spec-sweep: error SPY0331 -->
```spy
def deferred() -> None:
    x: int
    defer:
        print(x)          # OK — runs at scope exit, after `x = 7`
    x = 7
```

<!-- spec-sweep: error SPY0600 -->
```spy
def never_assigned() -> None:
    x: int
    def inner() -> None:
        print(x)          # ERROR SPY0600 — x is never assigned in never_assigned
    inner()
```

<!-- spec-sweep: error SPY0600 -->
```spy
def risky(flag: bool) -> int:
    if flag:
        raise ValueError("boom")
    return 1

def handler_reads_try_body() -> None:
    y: int
    try:
        y = risky(True)
    except ValueError:
        print(y)          # ERROR SPY0600 — the exception may precede the assignment
```

**Class and struct fields** can also be declared without initialization if they are assigned in `__init__`.

**Module and `@static` storage takes a value.** A module variable, a `@static` field, and a module or
`@static` auto-property declared with no initializer is refused at its declaration (SPY0620),
whatever its type and host. Nothing would assign it before its first read, so the read would see a
default nobody wrote, which Sharpy never shows
([N3](variable_scoping.md#values-are-ready-before-use-n3)). Give it a value, `x: T = <value>`, or
make the absence explicit, `x: T | None = None`. An `auto` declaration with no initializer is
SPY0240 instead.

<!-- spec-sweep: error SPY0620 -->
```spy
counter: int              # ERROR SPY0620 — write 'counter: int = 0', or 'counter: int | None = None'

def main() -> None:
    print(counter)
```

<!-- spec-sweep: error SPY0620 -->
```spy
class Registry:
    @static
    total: int            # ERROR SPY0620 — a '@static' field takes a value too

def main() -> None:
    print(Registry.total)
```

<!-- spec-sweep: output -->
```spy
counter: int = 0
name: str | None = None

class Registry:
    @static
    total: int = 0

def main() -> None:
    print(counter, name, Registry.total)    # 0 None 0
```

An instance field, a local `x: T` and a property with accessor bodies are untouched: a constructor,
definite assignment or the accessor gives each its value.

<!-- spec-sweep: output -->
```spy
class Point:
    x: int

    def __init__(self, x: int) -> None:
        self.x = x

def main() -> None:
    y: int
    y = 3
    print(Point(4).x, y)    # 4 3
```

## Module-Level vs Function-Level Variables

A function-level variable is declared with `let` or `var` (or, in Stage 1, a keywordless declaration)
and lives until the end of its block. A module-level one takes the same keywords and needs a type
(`let limit: int = 10`, `var counter: int = 0`; without one it is SPY0340), and its name is declared
once in the module (a second declaration is SPY0204, or SPY0225 after a `const`). A function writes a module `var` only under
`global` ([Variable Scoping](variable_scoping.md#global-and-nonlocal-declarations)); nothing in Sharpy
writes a module `let` (SPY0225), from its own module or an importing one. Its C# field is a plain
`public static` one, which a C# consumer can write. See
[Program Entry Point](program_entry_point.md) for details on module-level declarations vs executable
statements inside `main()`.
