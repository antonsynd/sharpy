# Variable Scoping Rules

## Governing Principle

> **A name means the same thing everywhere in its scope. Declaration order never changes *what* a
> name means; it only affects *when* the value is computed, and Sharpy guarantees the value is
> computed before it is read, or refuses the program. Sharpy never shows you a default value, and
> never gives a Python-valid program a different meaning; where it cannot match Python, it refuses.**

> **Ruled, not yet implemented (R-RQ and R-RT, 2026-11-25).** "Sharpy never shows you a default value" is about a value whose initializer has not run. A `var` field or `var` local declared with no initializer, where its type has a default (a value type, `T | None`, `T?`), will read as that default by rule.

Adopted 2026-11-01. The rationale, the measured comparison with Python, C#, Rust and Swift, and the
.NET emission are in [docs/design/name-resolution.md](../design/name-resolution.md). The rules:

| Rule | Statement | Status |
|---|---|---|
| **N1** | Module-level and class-level names are visible throughout their scope, above and below the declaration; the innermost scope wins. Class-body names are not visible by bare name inside methods (Python). | **Implemented** (plan-777361, #2423): see [Scope Decides Meaning](#scope-decides-meaning-n1). |
| **N2** | If top-to-bottom reading (Python) and scope (N1) would give a name different meanings — a class-body position reading a member at or before its declaration while an outer binding of the name exists — the program is refused. A module-level initializer that reads a builtin or imported name at or before its own same-named declaration is refused; a generator expression's body (all of it but its first iterable) runs when the generator is iterated, so it reads the declaration, as a function body does. | **Implemented** (plan-777361, #2423) as SPY0619: see [An ambiguous read is refused](#an-ambiguous-read-is-refused-n2). An import its module redeclares is already refused at the declaration (SPY0204). |
| **N3** | Every module-level and class-level value is initialized before its first read, by any spelling or path; module initializers run top to bottom before `main`; a cycle is a compile-time or run-time error, never a default value. | **Implemented** (plan-775c50, #2422): see [Values Are Ready Before Use](#values-are-ready-before-use-n3), with its residue. |
| **N4** | A `const` follows N1–N3 like every other binding. | **Implemented** (plan-777361, #2423): see [Constants are not special](#constants-are-not-special-n4). |
| **N5** | A local is visible from its declaration to the end of its block. `for`, `except`, `with` and comprehension targets are fresh bindings, fresh per iteration; reusing a name that is read after the construct is refused. A local `def` is ordered. | Block scoping is implemented. **The refusal is pending #2425.** Interim: a read of a name the function binds in a block-scoped position, before or after the read, never binds a module variable declared below the function (SPY0200). |
| **N6** | Writing a binding outside the current function takes `global x` (module) or `nonlocal x` (enclosing function). A bare store that would cross a function boundary is refused. | **Implemented** (plan-074752, #2424) as SPY0621–SPY0623 and SPY0225: see [`global` and `nonlocal` Declarations](#global-and-nonlocal-declarations). |
| **N7** | Bare, qualified, aliased, lambda, generator or call: the same read gets the same answer and the same diagnostic. | **Implemented**: readiness is kept at the value (N3), and a bare read is decided by the same rules as a qualified one (plan-777361): see [Spelling never changes the verdict](#spelling-never-changes-the-verdict-n7). |

The section for N5 describes **today's** behavior and marks where the pending rule will change it.
The rules as data are the rule table `src/Sharpy.Compiler.Tests/Conformance/name-resolution-rules.txt`
(#2487), which the name-resolution differential harnesses check every generated program against.

## `global` and `nonlocal` Declarations

A store (`=`, an augmented `+=`, `??=`, a tuple or star target, a walrus, an `out` or `ref`
argument) assigns a binding of the **same function**. To write a module variable from a function,
declare `global x`; to write a local of an enclosing function, declare `nonlocal x`. This is
Python's rule, and on .NET it is a static field write and a by-reference capture.

<!-- spec-sweep: output -->
```python
count: int = 0

def bump() -> None:
    global count
    count += 1

def make_counter() -> () -> int:
    n: int = 0
    def step() -> int:
        nonlocal n
        n += 1
        return n
    return step

def main() -> None:
    bump()
    bump()
    print(count)        # 2
    step = make_counter()
    step()
    print(step())       # 2
```

```output
2
2
```

A bare store that would cross a function boundary is refused (SPY0621), whether the module variable
is declared above or below the function. Declare the name, or bind a new local with `let`:

<!-- spec-sweep: error SPY0621 -->
```python
def bump() -> None:
    count = 7           # ERROR: SPY0621, a store to module variable 'count' without 'global count'
    print(count)

count: int = 5

def main() -> None:
    bump()
    print(count)
```

A declaration gives the name one meaning for the whole function (R-RK), so it must precede every
use of the name in that function. It writes an existing binding and never creates one:

- `global x` must name a module variable or module property; `nonlocal x` a local of an enclosing
  function. A declaration that names nothing, appears at module level or in a class, struct or interface body,
  uses
  `nonlocal` outside a nested function, names the function's own parameter, or follows a use of
  the name is refused (SPY0623).
- `nonlocal x` names an enclosing local bound above the nested def: a binding made after it stays
  refused, and where a nearer enclosing function binds `x` later the declaration is refused, never
  captured from the outer function (SPY0623; R-SZ).
- A store, declared or not, to a name that is not a variable (a `def`, a type, an alias, an
  imported module) is refused (SPY0622).
- A `const` or a `let` binding is never written after its declaration, from its own function or
  another: storing to it, or declaring it `global` / `nonlocal`, is refused (SPY0225).
- Assigning a module property from a function calls its setter under `global`, as a module
  variable is written.
- A declared store over an imported variable writes the variable in the module that declares it.
- An inline `out x: T` argument is a fresh local of its function and needs no declaration.

<!-- spec-sweep: error SPY0623 -->
```python
global x       # ERROR: SPY0623, 'global x' at module level
nonlocal y     # ERROR: SPY0623, 'nonlocal y' at module level
```

<!-- spec-sweep: error SPY0623 -->
```python
def fresh() -> None:
    global created      # ERROR: SPY0623, the module declares no 'created'
    created = 1

def main() -> None:
    fresh()
```

<!-- spec-sweep: error SPY0225 -->
```python
const LIMIT: int = 3

def raise_limit() -> None:
    global LIMIT        # ERROR: SPY0225, 'LIMIT' is a constant
    LIMIT = 4

def main() -> None:
    raise_limit()
```

<!-- spec-sweep: error SPY0623 -->
```python
def main() -> None:
    x: int = 1
    def middle() -> None:
        def inner() -> None:
            nonlocal x  # ERROR: SPY0623, 'middle' binds 'x' only below this def
            x = 3
        x: int = 2
        inner()
    middle()
```

Within one function, a store to a name bound in an enclosing block writes through to that binding;
use `let` or `var` (`let x = ...`) or a new name to shadow instead. In Stage 1 an annotated declaration
(`x: T = ...`) also shadows (#1974).

## Block Scoping

Sharpy uses C#-style block scoping: **all compound statement bodies introduce a new scope**. Variables declared inside a block are not visible outside it. This is a deliberate departure from Python, where variables leak out of most blocks.

**Block-Scoped Compound Statements** (variables declared inside don't leak):
- `if` / `elif` / `else` bodies
- `while` body, and its `else` body
- `for` body (including the loop variable itself), and its `else` body
- each `case` body of a `match` statement
- `try` body
- `except` body (including the `as` binding)
- `else` body (in `try`/`except`/`else`)
- `finally` body
- `with` body
- Comprehensions (including names a walrus introduces inside them)
- A statement or expression whose header holds a `(let x := e)` or a `(var x := e)`: see
  [Walrus Operator](walrus_operator.md#let-and-var-in-a-walrus)

A `let`, a `var`, an annotated declaration, a `const`, a local `def` and a lambda-typed local behave alike in
each of these bodies (`docs/deviations.yaml`, the `block-scoping-*` rows):

<!-- spec-sweep: error SPY0200 -->
```python
def main() -> None:
    match 1:
        case 1:
            let a = 1
        case _:
            pass
    for i in range(1):
        pass
    else:
        let b = 2
    print(a, b)    # SPY0200 — 'a' and 'b' are scoped to the case body and the else body
```

**Note on `try`/`except`/`else`/`finally`**: Variables declared in the `try` body are **not** visible in `except`, `else`, or `finally` handlers. If a variable must be accessible across all clauses, declare it before the `try` statement:

```python
def risky_operation() -> int:
    return int("42")

result: int = 0
try:
    result = risky_operation()
except ValueError as e:
    print(f"Failed: {e}")
finally:
    print(f"Result was: {result}")
```

**Containing-Scope Constructs** (variable persists):
- Declarations in a function body or module top-level (outside any compound statement)
- Walrus operator (`x := value`) in non-block contexts - see [Walrus Operator](walrus_operator.md)

**Walrus Operator Scoping:**

The bare walrus operator (`x := e`) is an assignment and has no scope of its own: a new name it introduces belongs to the block of the statement it sits in. The keyword forms `(let x := e)` and `(var x := e)` always introduce a new variable, which lives in the construct whose header they sit in. Inside a comprehension, a new name cannot be read after the comprehension:

<!-- spec-sweep: output -->
```python
import re

def main() -> None:
    pattern = re.compile("[0-9]+")
    text = "order 66"
    # Walrus in if-statement: variable persists in containing scope
    if (m := pattern.search(text)) is not None:
        print(m)  # OK
    print(m)      # OK - walrus assigned in containing scope
```

```output
<re.Match object; span=(6, 8), match='66'>
<re.Match object; span=(6, 8), match='66'>
```

<!-- spec-sweep: error SPY0200 -->
```python
def transform(v: int) -> int:
    return v - 1

def main() -> None:
    items = [1, 2, 3]
    # Walrus in comprehension: variable is comprehension-local
    results = [y * 2 for x in items if (y := transform(x)) > 0]
    print(y)          # ERROR: 'y' does not exist in this scope
```

**Note:** This differs from Python 3.8+, where a name a walrus introduces in a comprehension leaks to the outer scope. A walrus over a name that already exists is an assignment to it: over a local of the same function it writes through, as Python does; over a `let`, or a module or enclosing-function name, it is refused (see [walrus_operator.md](walrus_operator.md)).

### Example

<!-- spec-sweep: output -->
```python
x = "outer"

for x in range(5):      # New 'x' shadows outer, block-scoped
    print(x)            # Prints 0, 1, 2, 3, 4

print(x)                # Prints "outer", 'x' was shadowed only
                        # in the for-loop, and not modified.
```

```output
0
1
2
3
4
outer
```

> **Pending #2425 (N5):** because `x` is read after the loop, and Python would print `4` there, this
> program becomes a compile-time error with the steer "rename the loop variable". Without the later
> read it stays legal.

**Interim refusal, until N5 (#2425).** Inside a function, a bare read of a name that the function
binds anywhere in its body in a block-scoped position — before the read or after it: a `for`,
`while`, `if`, `try`, `with`, `match` or `except` block (or a `defer` block, when that experimental
feature is enabled), or a declaration or nested `def` placed after the read — never binds a module
variable of that name declared *below* the function. Python makes such a name a local of the whole
function, so the read is refused (SPY0200) rather than reading the module variable in the local's
place; `defer` has no Python twin and follows the same rule as every other block. A read inside a
lambda or nested `def` of the function is judged the same way. A module variable declared *above*
the function is unaffected: the read binds it, as N1 describes.

<!-- spec-sweep: error SPY0200 -->
```python
def f() -> int:
    for x in range(3):
        pass
    return x            # ERROR: 'x' is out of scope; the module 'x' below is not read in its place

x: int = 10

def main() -> None:
    print(f())
```

### Write-Through Assignment

Within one function, assignment to a name that already exists in an enclosing block writes through to it:

<!-- spec-sweep: output -->
```python
x = 0
for i in range(5):      # 'i' is block-scoped
    x += i              # Modifies outer 'x'
print(x)                # 10
```

<!-- spec-sweep: error SPY0200 -->
```python
for i in range(5):
    print(i)
print(i)                # ERROR: 'i' is block-scoped
```

Across a function boundary a nested function writes the outer local only under `nonlocal`
(the capture is by reference, as in a C# closure). Reads need no declaration:

<!-- spec-sweep: output -->
```python
def main():
    n: int = 1
    def double_it():
        nonlocal n
        n = n * 2        # Writes through to outer 'n'
    double_it()
    print(n)             # 2

    count: int = 0
    adder = lambda: count + 1  # Reads outer 'count'
    count = 10
    print(adder())       # 11 — lambda sees the updated value
```

```output
2
11
```

To create a **new** local that shadows an outer name, use `let` or `var`:

<!-- spec-sweep: output -->
```python
def main():
    let x = 1
    def shadow_it():
        let x = 2         # New local — does NOT modify outer 'x'
        print(x)          # 2
    shadow_it()
    print(x)              # 1 — outer 'x' unchanged
```

```output
2
1
```

A bare `x = 2` in `shadow_it` is refused (SPY0225: the outer `x` is a `let`, which nothing
may write; over a `var` local it is SPY0621). In Stage 1 an annotated declaration
(`x: int = 2`) also creates the new local (#1974).

## Scope Decides Meaning (N1)

Every module-level declaration — a variable, a property, a `const`, a `def`, a type — is visible
throughout its module, above and below the declaration. A function reads a module variable declared
below it, as python3 3.15.2 does when `main()` runs after the module body:

<!-- spec-sweep: output -->
```python
def show() -> None:
    print(limit)        # 3

limit: int = 3

def main() -> None:
    show()
```

One interim refusal narrows this until its rule lands: a function that also binds the name in a
block-scoped position does not read the module variable declared below it
([until N5](#block-scoping), #2425). A *store* from a function to a module variable, above or below
it, needs `global` ([N6](#global-and-nonlocal-declarations)).

The same holds where the read runs at load: a module variable's initializer may read a module
variable declared below it, and the read runs that variable's initializer first
([N3](#values-are-ready-before-use-n3)). python3 raises `NameError: name 'base' is not defined`
here, an error that exists only because of declaration order:

<!-- spec-sweep: output -->
```python
total: int = base * 2      # base's initializer runs first
base: int = compute()

def compute() -> int:
    print("compute")
    return 7

def main() -> None:
    print(total)
```

```output
compute
14
```

The innermost scope wins: a member a class body declares outranks a module-level binding of the
same name in the class body's own positions (below). A class body is not a scope for the bodies
inside it, which is the next rule.

## Class-Body Names Are Not Visible by Bare Name Inside Methods

Class and struct bodies define their own scope, but this scope is **not** a closure scope for methods. Methods cannot read or write class-body names by bare name — they must use `self.name`, or `ClassName.name` for a `const` or `@static` member. This matches Python's class-scope semantics. The rule is about **members**, not about the lines of the body in front of you: a field or property the class inherits, and a property the body declares, are members too and get the same treatment (see [Inherited members and properties](#inherited-members-and-properties-are-members-too)).

<!-- spec-sweep: error SPY0606 -->
```python
class Counter:
    count: int = 0

    def increment(self) -> None:
        count = count + 1     # ERROR (SPY0606) — bare store to class attribute
        print(count)          # ERROR (SPY0200) — bare read of class attribute

    def correct(self) -> None:
        self.count += 1       # OK — instance attribute via self
        let count = 99        # OK — 'let' creates a new local
        print(count)          # 99
```

A bare name in a method that a module-level binding also holds is that module binding, as in
python3: the class member is not in the method's scope chain. Read by C#'s rule, the method would
read the member and print `1 1`:

<!-- spec-sweep: output -->
```python
count: int = 5

class Tally:
    @static
    count: int = 1

    def read(self) -> int:
        return count          # the module 'count'

def main() -> None:
    print(Tally().read(), Tally.count)    # 5 1
```

The SPY0606 refusal steers to the member spelling first (`self.count = ...` for an instance
attribute, `ClassName.count = ...` for a `const` or `@static` one), then to `let count = ...` for a
new local, then to the Stage 1 annotated `count: <type> = ...`.

`ClassName.name` is the spelling for a **type-level** member — a `const` or an `@static` field. An
instance field reached through the type name is a different error (SPY0290), so the diagnostic
offers `ClassName.name` only when it compiles:

<!-- spec-sweep: error SPY0606 -->
```python
class Registry:
    @static
    total: int = 0

    @static
    def bump() -> None:
        total += 1            # ERROR (SPY0606) — "Use 'Registry.total = ...'"
        Registry.total += 1   # OK — @static field via the class name
```

### Every store form is refused, not only the plain one

A bare name in a class body is a member in every write position, so each is refused by name rather
than silently declaring a local:

<!-- spec-sweep: error SPY0606 -->
```python
class Counter:
    count: int = 0

    def forms(self) -> None:
        count = 1             # SPY0606 — plain store
        count += 1            # SPY0606 — augmented store
        print(count := 1)     # SPY0606 — walrus
        count, n = 1, 2       # SPY0606 — tuple-unpacking element
        count ??= 1           # SPY0606 — null-coalescing store
```

A bare store to a class `const` says so, and offers only the shadowing local — a constant cannot be
assigned through any spelling:

<!-- spec-sweep: error SPY0606 -->
```python
class C:
    const K: int = 1

    def m(self) -> None:
        K = 2    # SPY0606 — "'C.K' is a constant and cannot be assigned"
```

### Which bodies the rule applies to

Every function-like body: methods, property accessors, event accessors, property observers, nested
`def`s, and lambdas — including a lambda in a class-field initializer, which has no `self` at all.
Two more bodies cross the class body the same way, as python's do:

- **a comprehension's body**, everything but its first iterable (which python evaluates where the
  comprehension stands), including a comprehension in a `@static` initializer;
- **a nested type's body**: a nested class, struct, interface or union does not see its enclosing
  type's fields, `const`s or properties by bare name (R-KG).

Each refusal is SPY0200, and the diagnostic names the position and the spelling that compiles
(`Host.k`). With a module-level binding of the name the read is that binding, as in python:

<!-- spec-sweep: error SPY0200 -->
```python
class Host:
    @static
    k: int = 2
    @static
    xs: list[int] = [k * i for i in [1, 2]]    # SPY0200 — a comprehension's body: write 'Host.k'

def main() -> None:
    print(Host.xs)
```

<!-- spec-sweep: error SPY0200 -->
```python
class Outer:
    const K: int = 7

    class Inner:
        @static
        v: int = K            # SPY0200 — a nested type's body: write 'Outer.K'

def main() -> None:
    print(Outer.Inner.v)
```

<!-- spec-sweep: error SPY0200 -->
```python
class Host:
    @static
    k: int = 2
    @static
    f: () -> int = lambda: k    # SPY0200 — a lambda's body: write 'Host.k'

def main() -> None:
    print(Host.f())
```

<!-- spec-sweep: output -->
```python
k: int = 10

class Host:
    @static
    k: int = 2
    @static
    xs: list[int] = [k * i for i in [1, 2]]    # the module 'k', as python3 reads it

def main() -> None:
    print(Host.xs)    # [10, 20]
```

```python
class Config:
    name: str = "default"

    property get label(self) -> str:
        return self.name      # OK
        # return name         # SPY0200 — bare read of a class attribute

    def make_greeter(self) -> () -> str:
        return lambda: self.name   # OK — the lambda reaches the field through self
```

### Inherited members and properties are members too

A member is a member whether the enclosing body declares it or a base class's body does, and
whether it is a field or a property. The bare read is SPY0200 with the same `self.` steer, and the
bare store is SPY0606 in every store form — the refusal names the inheritance so the reader is not
sent looking for a declaration in the body in front of them. In C# a bare `v = 7` in a method
writes the inherited field; in Python it declares a local; a Sharpy program that spells it is a
mistake either way, and the shadowing local is still one `let` away:

<!-- spec-sweep: error SPY0606 -->
```python
class Base:
    v: int = 5

    property get label(self) -> str:
        return "base"

class Derived(Base):
    def m(self) -> int:
        v = 7                 # SPY0606 — "Cannot assign to inherited class attribute 'v' by bare name"
        label = "x"           # SPY0606 — a property is a member too
        print(v, label)       # SPY0200 — bare reads, steered to 'self.v' and 'self.label'
        return self.v         # OK

    def shadow(self) -> int:
        let v = 7             # OK — 'let' declares a new local
        print(v)              # 7
        return self.v         # 5 — the inherited field is untouched
```

An inherited `const` or `@static` field is steered to the **declaring** class's name, which is the
spelling that compiles: `Base.K`, not `Derived.K`.

### The class body's own positions read every member it declares

A class body evaluates some positions itself, outside any body: a field's, a `@static` field's or a
`const`'s initializer, a property default, a parameter default, and a method's bracket-attribute
argument. By N1 such a position reads by bare name every member the body declares, **above or below
it**, and the innermost scope wins: the member outranks a module-level (or other outer) binding of
the same name. What a position may read depends on the member's kind, as the C# the declaration
becomes requires:

- **An initializer** reads a `const` or `@static` member (field, property or method). That covers a
  field initializer in a plain class, a `@static` field's initializer, every property default
  (instance or `@static`, in every host), and a `const` whose initializer is not a compile-time
  constant (it is emitted `static readonly`, so it runs as a static initializer).
- **A parameter default** belongs to the method's **signature**, and C# requires it to be a
  compile-time constant, so it reads a `const` only. A `@static` member resolves but is not
  constant (SPY0401). An instance field's initializer in a `struct` or a `@dataclass` is the
  synthesized constructor's parameter default, so the same rule applies to it. A bracket-attribute
  argument is a constant too ([Decorators](decorators.md#argument-restrictions)).
- **An instance member** (a field, property, event or method that is not `@static`) is refused
  (SPY0200) in every one of these positions. No instance exists when they run. The diagnostic names
  the position and says where the value can be read instead.

<!-- spec-sweep: output -->
```python
class Grid:
    const SIZE: int = 2

    @static
    scale: int = 2

    @static
    def twice(n: int) -> int:
        return n * 2

    area: int = SIZE                              # a field initializer reads a const
    @static
    property cells: int = SIZE * scale            # a @static property default reads a const and a @static field
    property border: int = SIZE + twice(scale)    # a property default reads both, and calls a @static method

def main() -> None:
    g = Grid()
    print(g.area)         # 2
    print(Grid.cells)     # 4
    print(g.border)       # 6
```

A parameter default reads a `const`:

<!-- spec-sweep: output -->
```python
class Grid:
    const SIZE: int = 8

    def resize(self, n: int = SIZE) -> int:   # the default is resolved in the class body
        return n

def main() -> None:
    print(Grid().resize())    # 8
```

An instance sibling is refused in every position outside a method body:

<!-- spec-sweep: error SPY0200 -->
```python
class Grid:
    width: int = 3
    total: int = width    # SPY0200 — "'width' is an instance attribute of 'Grid' — a field initializer runs before any instance exists, so it may read only a 'const' or '@static' member of 'Grid'"

def main() -> None:
    print(Grid().total)
```

A member declared **earlier** than the position is read, and it outranks an outer binding of its
name, as in python3:

<!-- spec-sweep: output -->
```python
size: int = 7

class Box:
    @static
    property size: int = 2

    @static
    property doubled: int = size * 2    # the @static property, not the module variable

def main() -> None:
    print(Box.doubled)    # 4
```

#### A forward read runs

With no outer binding of its name, a member declared **later** than the position, of any kind, is
read too, and its initializer runs first ([N3](#values-are-ready-before-use-n3)). python3 raises
`NameError: name 'step' is not defined` for the same class body, an error that exists only because
of declaration order:

<!-- spec-sweep: output -->
```python
class Counter:
    @static
    start: int = step + 1     # a forward read: 'step' is initialized first
    @static
    step: int = 2

def main() -> None:
    print(Counter.start)  # 3
```

#### An ambiguous read is refused (N2)

When a binding outside the class body holds the name — a module variable, function, class or
import, or a builtin — and the member is declared **at or after** the position, the two readings
disagree. Read top to bottom, as python does, the name is still the outer binding there, because the
class body has not bound it yet; read by scope, it is the member. The read is refused (SPY0619)
rather than given either meaning silently. This holds for every member kind (a field, a property, a
method, a literal or computed `const`, a nested type, an instance member) and in every position
above, and a member read in its own initializer counts as read at its declaration. Write `Box.size`
for the member, or rename one of the two:

<!-- spec-sweep: error SPY0619 -->
```python
size: int = 8

class Box:
    @static
    area: int = size * size   # SPY0619 — python3 reads the module 'size' (64); scope reads the later 'Box.size' (4)
    @static
    size: int = 2

def main() -> None:
    print(Box.area)
```

<!-- spec-sweep: error SPY0619 -->
```python
x: int = 5

class Own:
    @static
    x: int = x + 1    # SPY0619 — python3 reads the module 'x' (6); scope reads 'Own.x' itself

def main() -> None:
    print(Own.x)
```

A parameter default is a class-body position too:

<!-- spec-sweep: error SPY0619 -->
```python
K: int = 7

class Box:
    def m(self, x: int = K) -> int:    # SPY0619 — python3 binds the module 'K' (7); scope reads 'Box.K' (2)
        return x
    const K: int = 2

def main() -> None:
    print(Box().m())
```

The module is such a place too. A module-level or class-level initializer or default that reads a
builtin name its module declares at or after the reader is SPY0619: read top to bottom it is the
builtin, read by scope it is the module's declaration. A list, set or dict comprehension and a
generator expression's first iterable run where they are written, so they count:

<!-- spec-sweep: error SPY0619 -->
```python
r: list[int] = [abs(x) for x in [-1, -2]]    # SPY0619 — python3 reads the builtin 'abs' ([1, 2]); scope reads the module's later 'abs'

def abs(n: int) -> int:
    return n * 100

def main() -> None:
    print(r)
```

A function body never counts, and neither does a generator expression's body: its element, its
conditions and every iterable after the first run when the generator is iterated, so they read the
module's declaration, as C# binds them. python3 prints the same when the generator is iterated after
the module has bound the name:

<!-- spec-sweep: output -->
```python
g: Iterator[int] = (abs(x) for x in [-1, -2])            # runs when 'g' is iterated
c: Iterator[int] = (x for x in [1, 2] if abs(x) > 150)

def abs(n: int) -> int:
    return n * 100

def main() -> None:
    print(list(g))    # [-100, -200]
    print(list(c))    # [2]
```

#### Constants are not special (N4)

A `const` follows the same rules as every other member. A later `const` is read forward when no
outer binding holds its name, and is ambiguous when one does, whether its initializer is a
compile-time constant or not:

<!-- spec-sweep: output -->
```python
class Box:
    @static
    v: int = LIMIT * 2    # a forward read of a later const
    const LIMIT: int = 7

def main() -> None:
    print(Box.v)    # 14
```

<!-- spec-sweep: error SPY0619 -->
```python
LIMIT: int = 9

class Box:
    @static
    v: int = LIMIT        # SPY0619 — python3 reads the module 'LIMIT' (9); scope reads 'Box.LIMIT' (7)
    const LIMIT: int = 7

def main() -> None:
    print(Box.v)
```

#### Inherited members

An **inherited** member is never read by bare name in these positions: only a member the body in
front of you declares is. With an outer binding of the name, the outer binding is what the position
reads, as in Python; with none, the read is SPY0200, steered to the declaring class (`Base.unit`), the
spelling that compiles.

<!-- spec-sweep: output -->
```python
unit: int = 9

class Base:
    @static
    unit: int = 3

class Child(Base):
    a: int = unit             # the module variable: 'unit' is inherited, not declared here
    b: int = Base.unit        # the inherited member, named through its class

def main() -> None:
    c = Child()
    print(c.a, c.b)           # 9 3
```

**Static initializers run in source order.** A `@static` field's initializer, a `@static` property's
default and a `const` whose initializer is not a compile-time constant are the type's static
initializers. They run once, top to bottom, in the order the body declares them — C#'s rule for the
generated class, and Python's for a class body. Such an initializer reads an earlier static sibling and
sees its value, by bare name or through the type (`Host.sp`, or an alias of `Host`):

<!-- spec-sweep: output -->
```python
class Host:
    @static
    property sp: int = 4
    @static
    g: int = Host.sp

def main() -> None:
    print(Host.g)    # 4
```

A static sibling declared later — a `@static` field, a `@static` property, a non-compile-time `const`
— read through the type name (`Host.b`, or an alias of `Host`) is initialized first: the read runs
that sibling's initializer and sees its value ([N3](#values-are-ready-before-use-n3)). Calling a
`@static` method declared later through the type name runs too.

#### Spelling never changes the verdict (N7)

The bare spelling of the same read gets the same answer: a forward read runs bare and qualified
alike. Where the bare read is ambiguous (N2), the qualified one is not: `Host.b` names the member,
which is what the refusal steers to.

<!-- spec-sweep: output -->
```python
class Host:
    @static
    a: int = Host.b     # 'b' is initialized first
    @static
    c: int = b          # the same read, bare
    @static
    b: int = 2

def main() -> None:
    print(Host.a, Host.c)    # 2 2
```

A member read through the type name in its own initializer has no value to read: that is a cycle, and
a cycle is an error (SPY0278, [below](#a-cycle-is-an-error-never-a-default)).

<!-- spec-sweep: error SPY0278 -->
```python
class Host:
    @static
    a: int = Host.a + 1     # SPY0278 — "Circular value reference: 'Host.a' reads a value whose initializer reads it back on every run"

def main() -> None:
    print(Host.a)
```

Calling an EARLIER `@static` method is allowed, and the method's body runs at the call. A static it
reads that is declared below the reader is initialized first, so the call sees its value.

<!-- spec-sweep: output -->
```python
class Host:
    @static
    def read() -> int:
        return Host.sp
    @static
    a: int = Host.read()    # 'read' reads 'sp', whose initializer runs first
    @static
    property sp: int = 4

def main() -> None:
    print(Host.a)    # 4
```

A generator expression that is the whole initializer is stored, not run: its element, conditions and
every iterable after the first run when the iterator is consumed, like an earlier method's body. Its
first iterable is evaluated where the initializer stands, and a generator consumed inside the
initializer (`sum(x + Host.b for x in xs)`) runs there. A later static read in any of these positions
is initialized first, wherever it runs.

<!-- spec-sweep: output -->
```python
class Host:
    @static
    g: Iterator[int] = (x + Host.b for x in [1, 2])    # stored; runs when consumed
    @static
    b: int = 2

def main() -> None:
    print(list(Host.g))    # [3, 4]
```

<!-- spec-sweep: output -->
```python
class Host:
    @static
    firsts: list[int] = list(x for x in Host.later)    # the first iterable runs here
    @static
    total: int = sum(x + Host.b for x in [1, 2])        # consumed here
    @static
    later: list[int] = [2]
    @static
    b: int = 2

def main() -> None:
    print(Host.firsts, Host.total)    # [2] 7
```

**Attribute arguments.** A bracket-attribute argument on a method of a class, struct or interface is
type-checked in the type body, so its bare names follow this section like a parameter default's: a
member declared earlier or later is read, and one that an outer binding also names is SPY0619. Its
value must be a constant ([Decorators](decorators.md#argument-restrictions)). An attribute argument
anywhere else is not type-checked yet (#2779). Names in the method's **body** are resolved by the
methods rule above. Python reads a class attribute in these positions where Sharpy reads only a
`const` or `@static` member (deviation `class-body-bare-name-read`).

<!-- spec-sweep: output -->
```python
class Box:
    @[obsolete(MSG)]          # the later 'const MSG', read forward
    def m(self) -> int:
        return 1

    const MSG: str = "use n()"

def main() -> None:
    print(Box().m())    # 1
```

### Pattern heads are not reads

A `case` head naming a class `const` matches that constant; it does not degrade into a capture:

```python
class C:
    const A: str = "x"

    def m(self, v: str) -> None:
        match v:
            case A:           # matches C.A, with SPY0468 noting the constant
                print("hit")
            case _:
                print("miss")
```

### Nested types inside methods

**Nested types and module names** remain visible inside methods — the rule applies to the variable
and constant bindings of a class or struct body, not to its type declarations, and never to names
from the enclosing module. When a module-level variable and a class attribute share a name, a bare
use inside a method binds the **module** variable, as Python does (above).

A nested type is visible bare in a method unless a scope outside the type body binds the name. If one
does, the method reads that outer binding, which is what python3 reads (N1, R-Y):

<!-- spec-sweep: output -->
```python
class T:
    @static
    v: int = 94

class Host:
    class T:
        @static
        v: int = 4

    def read(self) -> int:
        return T.v    # the module 'T': a scope outside Host binds the name

def main() -> None:
    print(Host().read())    # 94
```

With no outer binding, the nested type binds, as C# binds it. python3 raises `NameError` for this
read, since a class body is not a scope for its methods, so there is no Python program to match:

<!-- spec-sweep: output -->
```python
class Host:
    class T:
        @static
        v: int = 4

    def read(self) -> int:
        return T.v    # Host.T: nothing outside Host binds 'T'

def main() -> None:
    print(Host().read())    # 4
```

### Type annotations

An annotation names a type, so of a class body's members only a nested type or a type alias can be
what it names. Where a value read would yield to an outer binding of the name (above), an annotation
follows the scope python evaluates it in (PEP 649), and a local annotation, which python never
evaluates, keeps C#'s binding:

- **The declaring type's own annotations** — a class variable's annotation, and a method's parameter
  and return annotations — see that type's members, so they name the nested type.
- **An annotation in a nested type's body** — its class variables' annotations and its methods'
  signatures — is evaluated in that nested type's own annotation scope, which never sees the
  enclosing type's names. Under an outer binding of the name it names the outer binding, as a value
  read there does. With no outer binding it names the enclosing type's nested type.
- **A local annotation** in a method body names the nested type, whatever binds the name outside.

<!-- spec-sweep: output -->
```python
class T:
    w: int = 94

class Host:
    class T:
        w: int = 4

    class I:
        @static
        b: T = T()    # both 'T's are the module 'T': I's annotation scope does not see Host

    def make(self) -> T:          # Host.T: Host's own signature sees its nested type
        let t: T = Host.T()       # Host.T: a local annotation is never evaluated
        return t

def main() -> None:
    print(Host.I.b.w, Host().make().w)    # 94 4
```

python3 3.15.2 prints `94 4` for the same program, and
`annotationlib.get_annotations(Host.I)['b']` is the module `T`.

## Values Are Ready Before Use (N3)

Every module-level value and every class-level static value is initialized before it is read, by
any spelling and on any path: bare or qualified, through an alias, a call, a lambda or a generator,
from another class or from another module. Such a value is a module variable, a `@static` field, a
`@static` property's default, or a module or class `const` whose initializer is not a compile-time
constant. A read never sees a storage default (`0`, `None`, `False`). A compile-time-constant `const`
(`const SIZE: int = 8`) is a C# `const`, so it has nothing to initialize.

### Initializers run top to bottom, before `main`

Each module runs its initializers once, in declaration order, before `main`. A class's statics run
at the class's line in its module, and a nested class's statics run at its line inside its outer
class. An imported module's initializers run at the import, and so do a referenced Sharpy library's.
A generic class is the exception: each closed type (`Box[int]`) runs its statics on its first use.
This is Python's order, and python3 3.15.2 prints the same for the same program with `main()` called
at the end:

<!-- spec-sweep: output -->
```python
def note(name: str, v: int) -> int:
    print(name)
    return v

const A: int = note("A", 1)

class Outer:
    @static
    a: int = note("Outer.a", 2)

    class Inner:
        @static
        v: int = note("Outer.Inner.v", 3)

    @static
    b: int = note("Outer.b", 4)

const B: int = note("B", 5)

def main() -> None:
    print("main", A + B)
```

```output
A
Outer.a
Outer.Inner.v
Outer.b
B
main 6
```

### A forward read initializes its target first

A read of a value declared below the reader runs that value's initializer at the read. When its
module's run reaches the declaration later, the value already has one, and the initializer does not
run again:

<!-- spec-sweep: output -->
```python
const TOTAL: int = BASE * 2      # BASE's initializer runs first
const BASE: int = compute()

def compute() -> int:
    print("compute")
    return 7

def main() -> None:
    print(TOTAL)
```

```output
compute
14
```

python3 3.15.2 raises `NameError: name 'BASE' is not defined` for this program. That error exists only
because of declaration order, and N3 turns it into a working program. C# runs static field
initializers in declaration order, so the same fields in C# give `TOTAL` the storage default of
`BASE` and print `0`. The same holds inside a class, by bare name or through the type:

<!-- spec-sweep: output -->
```python
class Grid:
    const AREA: int = SIDE * SIDE
    const SIDE: int = measure()
    const DOUBLE: int = Grid.SIDE * 2

def measure() -> int:
    return 3

def main() -> None:
    print(Grid.AREA, Grid.DOUBLE)    # 9 6
```

A plain store to a value whose initializer has not run yet is kept, and a read gets the stored value
back, until the module's run reaches the value. There the initializer runs and its result replaces
the store:

<!-- spec-sweep: output -->
```python
class Config:
    @static
    seen: int = Config.poke()
    @static
    level: int = 7

    @static
    def poke() -> int:
        Config.level = 5
        return Config.level

def main() -> None:
    print(Config.seen, Config.level)    # 5 7
```

### A cycle is an error, never a default

A value that its own initializer needs, directly or around a ring of other values, can never be given
a value. The compiler refuses the cycles it can see (SPY0278):

- a ring of values in which each initializer reads the next one every time it runs. A read inside a
  function body, a lambda or a pattern does not count, and neither does a read in a part of an
  expression that runs only on some evaluations (a conditional arm, the right operand of `and`);
- a ring of `const`s, through any read.

A plain store anywhere in the module to a value on the first kind of ring lifts the refusal, since
the store can give that value one before the ring closes. If no store has run when the ring is
reached, it raises `NameError` at run time instead.

<!-- spec-sweep: error SPY0278 -->
```python
class Ring:
    @static
    a: int = Ring.b + 1     # SPY0278 — "Circular value reference: 'Ring.a' reads a value whose initializer reads it back on every run"
    @static
    b: int = Ring.a + 1

def main() -> None:
    print(Ring.a)
```

A cycle the compiler does not see raises `NameError` at run time, when a read reaches a value whose
initializer is still running:

<!-- spec-sweep: output -->
```python
class Ring:
    @static
    a: int = Ring.b + 1
    @static
    b: int = peek()          # the read of Ring.a is inside a function: not seen

def peek() -> int:
    try:
        return Ring.a
    except NameError:
        print("Ring.a is not ready")
        return 0

def main() -> None:
    print(Ring.a, Ring.b)
```

```output
Ring.a is not ready
1 0
```

### An initializer that throws

A throw stops its module's run at that initializer. The value stays without one, and the exception
reaches whatever required the module: for the program's own module that is the start of the program,
so the program stops before `main` with the initializer's exception. After a failure, each value
whose initializer did not finish is initialized by its own first read. This program prints `A` and
then stops with `ZeroDivisionError: division by zero`, as python3 3.15.2 does:

```python
def note(name: str, v: int) -> int:
    print(name)
    return v

def zero() -> int:
    return 0

const A: int = note("A", 1)
const B: int = 1 // zero()
const C: int = note("C", 3)

def main() -> None:
    print("main")
```

### What N3 does not cover

- **Code compiled before the run finished.** Each read checks a flag that the JIT folds away once the
  value's host has run its initializers. Code compiled before that, and never compiled again, keeps the
  check (ReadyToRun code before tier-up; NativeAOT is not measured). The value is right; only the cost
  differs.
- **A failed or lock-losing run.** After an initializer throws, or after a type initializer finds the
  initialization lock held by another thread (it never waits for it), the host's flag stays off for
  the rest of the process, and every read takes the checked path. The values are still right. After a
  failed run, a value that a store gave a value before its initializer ran keeps that store, because a
  throw resets the value's state, not its storage.
- **A host runs all of its initializers when it is first required**, so a read that comes back to the
  first host raises by which host is touched first. Below, `A` runs first: `A.x` needs `B`, `B` runs
  all of its initializers, and `B.q` reads `A.x`, whose initializer is still running, so the program
  stops with `NameError: name 'x' is not defined`. With `B` declared first it prints `1 2`. python3
  3.15.2 raises `NameError` in both orders, since a class body cannot read a class defined below it.

```python
class A:
    @static
    x: int = B.p

class B:
    @static
    p: int = 1
    @static
    q: int = A.x + 1

def main() -> None:
    print(A.x, B.q)
```

- **Inside an `async def` body**, a use of a value that is not a plain read or a plain store (an
  `out` or `ref` operand, a member store, a mutating call) initializes the value at the start of its
  statement, before the statement's other operands run, not at the operand's own place.
- **An initializer that waits for another thread** never finishes if that thread reads a value whose
  host is still running its initializers: the run holds one process-wide lock, and the reading thread
  waits for it. C# code that is not compiled by Sharpy and reads an unswept Sharpy host from a type
  initializer waits for the same lock.
- **A store from another module** does not lift SPY0278. Only a store in the cycle's own module does,
  so a cycle that another module could break by storing first is still refused.

## Assignment Statement

```python
# Simple assignment
x = 10
count = 1

# Multiple assignment (unpacking)
x, y = 10, 20

# Augmented assignment
x += 5
count *= 2
```

### Sibling-Block Redeclaration

Each block scope is independent — the same name can be reused across sibling blocks without collision:

<!-- spec-sweep: output -->
```python
def main():
    try:
        x = 1
        print(x)          # 1
    except Exception:
        x = 2
        print(x)          # 2 (different 'x')
    finally:
        x = 3
        print(x)          # 3 (different 'x')

    # After the try, 'x' from any block is not visible:
    x = 99                 # New outer declaration
    print(x)               # 99
```

```output
1
3
99
```

## Variable Shadowing

`let` and `var` always introduce a new variable, so a name can be redeclared in the same block of a
function, with the same or a different type; the new variable shadows the old one (a `const` too) for the
rest of the block. A module has no such shadowing: a second declaration of a name there is SPY0204
(SPY0225 after a `const`).

<!-- spec-sweep: output -->
```python
def main():
    var x = 5               # Initial declaration
    x = 10                  # Assignment (same type)
    let x = "hello"         # Shadowing: a new variable of type str
    print(x)                # hello
```

Stage 1 also accepts the keywordless shadowing forms, which Stage 2 retires (#1974): an annotated
declaration shadows, and `x: auto = e` is the deprecated spelling of `var x = e`:

<!-- spec-sweep: output -->
```python
def main():
    x: int = 5
    x: str = "hello"        # Stage 1: an annotated declaration shadows
    x: auto = [1, 2, 3]     # Deprecated: write 'var x = [1, 2, 3]'
    print(x)                # [1, 2, 3]
```

*Implementation:*
- *🔄 Lowered — `LocalNameAllocator` assigns C# spellings with monotonic integer versioning (`x`, `x_1`, `x_2`) during `CodeGenInfoComputer.ComputeForModule`. Rebinding chains link each redefinition to its predecessor; chain members share the root's spelling. A `let` or `var` target never joins a chain: the keyword re-points the trigger that starts a new binding (formerly only the annotation), and the allocator is unchanged — the shadow is versioned exactly like an annotated one. The emitter reads `CodeGenInfo` and `TargetBinding` and owns no local-slot state.*
