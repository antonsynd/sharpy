# Comprehensions

Comprehensions provide concise syntax for creating collections by transforming and filtering iterables.

## List Comprehensions

```python
# Basic transformation
squares = [x ** 2 for x in range(10)]
# [0, 1, 4, 9, 16, 25, 36, 49, 64, 81]

# With filter condition
evens = [x for x in range(10) if x % 2 == 0]
# [0, 2, 4, 6, 8]

# Transformation and filter
doubled_evens = [x * 2 for x in range(10) if x % 2 == 0]
# [0, 4, 8, 12, 16]

# Nested comprehension (comprehension inside comprehension)
matrix = [[i * j for j in range(3)] for i in range(3)]
# [[0, 0, 0], [0, 1, 2], [0, 2, 4]]
```

> **Note:** Both multiple `for` clauses in a single comprehension (e.g., `[(x, y) for x in A for y in B]`)
> and nested comprehensions where the element expression is itself a comprehension (e.g., `[[expr for ...] for ...]`)
> are supported — see [Multiple For Clauses](#multiple-for-clauses) below.

*Implementation*
- *🔄 Lowered - LINQ expressions wrapped in Sharpy.Core types:*
  - `[expr for x in iter]` → `new Sharpy.List<T>(iter.Select(x => expr))`
  - `[expr for x in iter if cond]` → `new Sharpy.List<T>(iter.Where(x => cond).Select(x => expr))`

**Filter and Transform Order:**

The filter (`if` clause) is applied **before** the transformation, matching Python semantics exactly:

```python
items = [3, -1, 2]
[x * 2 for x in items if x > 0]
# Equivalent to:
# result = []
# for x in items:
#     if x > 0:           # Filter first
#         result.append(x * 2)  # Then transform
```

This maps to LINQ's `.Where(...).Select(...)` ordering:

```csharp
// C# equivalent
items.Where(x => x > 0).Select(x => x * 2).ToList();
```

## Multiple For Clauses

Comprehensions can have multiple `for` clauses, which are evaluated left-to-right like nested loops:

```python
# Multiple for clauses
pairs = [(x, y) for x in range(3) for y in range(3)]
# Equivalent to:
# result = []
# for x in range(3):
#     for y in range(3):
#         result.append((x, y))
# [(0,0), (0,1), (0,2), (1,0), (1,1), (1,2), (2,0), (2,1), (2,2)]

# With filter on inner loop
pairs_filtered = [(x, y) for x in range(3) for y in range(3) if x != y]
# [(0,1), (0,2), (1,0), (1,2), (2,0), (2,1)]

# Later clauses can reference earlier variables
triangular = [(x, y) for x in range(4) for y in range(x)]
# [(1,0), (2,0), (2,1), (3,0), (3,1), (3,2)]
```

*Implementation*
- *🔄 Lowered - LINQ `SelectMany`:*

```csharp
// [(x, y) for x in range(3) for y in range(3)]
Enumerable.Range(0, 3)
    .SelectMany(x => Enumerable.Range(0, 3), (x, y) => (x, y))
    .ToList();
```

## Dict Comprehensions

```python
# Basic dict comprehension
square_dict = {x: x ** 2 for x in range(5)}
# {0: 0, 1: 1, 2: 4, 3: 9, 4: 16}

# From existing collection
names = ["alice", "bob", "charlie"]
name_lengths = {name: len(name) for name in names}
# {"alice": 5, "bob": 3, "charlie": 7}

# With filter
long_names = {name: len(name) for name in names if len(name) > 3}
# {"alice": 5, "charlie": 7}
```

*Implementation*
- *🔄 Lowered - `.ToDictionary(x => key, x => value)` wrapped in `new Sharpy.Dict<K,V>(...)`*

## Set Comprehensions

```python
# Basic set comprehension
unique_lengths = {len(word) for word in ["apple", "banana", "cherry"]}
# {5, 6}

# With filter
short_lengths = {len(word) for word in ["apple", "banana", "cherry"] if len(word) < 7}
# {5, 6}
```

*Implementation*
- *🔄 Lowered - `.Select(...)` wrapped in `new Sharpy.Set<T>(...)`*

## Contextual Element Type

A comprehension is a collection whose elements are written once, so it takes its element type from
the enclosing context exactly as the corresponding collection **literal** does: when the expected
type is a same-kind collection and the produced element is assignable to its element type, the
**expected** type is the comprehension's type. Spelling a value as a comprehension rather than a
literal never changes what it is assignable to.

<!-- spec-sweep: output -->
```python
class Base:
    def kind(self) -> str:
        return "base"


class Derived(Base):
    def kind(self) -> str:
        return "derived"


def main() -> None:
    xs: list[Base] = [Derived() for _ in range(2)]   # list[Base], not list[Derived]
    xs.append(Base())
    print(len(xs))                                   # 3
```

The rule applies in every expected-type position — declaration, assignment to an existing binding,
`return`, and argument position — and to all three forms (list, set, dict). It does not weaken type
checking: an element that is *not* assignable to the expected element type is still `SPY0220`
(`xs: list[int] = [Derived() for _ in range(2)]` is rejected). The expected type must come from a
resolved target; see [Overload Resolution](overload_resolution.md#argument-types-are-computed-before-candidates-are-considered).

## Comprehension Variable Scoping

Variables declared in comprehensions are scoped to that comprehension and do not leak into the enclosing scope:

<!-- spec-sweep: error SPY0200 -->
```python
pairs = [("Ann", 31), ("Bo", 27)]

# Variables don't leak
squares = [i ** 2 for i in range(10)]
print(i)  # ERROR: 'i' does not exist in this scope

# Dict comprehension variables don't leak
ages = {name: age for name, age in pairs}
print(name)  # ERROR: 'name' does not exist in this scope
```

**Walrus Operator in Comprehensions:**

A name the walrus operator (`:=`) introduces inside a comprehension cannot be read after the comprehension:

<!-- spec-sweep: error SPY0200 -->
```python
def expensive(x: int) -> int:
    return x - 1

items = [1, 2, 3]

# Walrus useful within comprehension to avoid recomputation
results = [y * 2 for x in items if (y := expensive(x)) > 0]
# y is local to the comprehension - used in both filter and transform

print(y)  # ERROR: 'y' does not exist in this scope
```

**Note:** This differs from Python 3.8+, where walrus assignments leak. In Sharpy a name the walrus introduces cannot be read after the comprehension. A walrus over a local of the same function is an assignment and writes through, as Python does (R-QS); over a `let` it is refused as any write to one is, and over a module variable or an enclosing function's local it is refused without `global` / `nonlocal`. `(let y := e)` and `(var y := e)` always introduce a name of the comprehension's own. See [walrus_operator.md](walrus_operator.md).

**PEP 572 Prohibited Positions (SPY0704):**

Following PEP 572, a walrus in a comprehension's **iterable** is refused — the iterable
evaluates once before the loop begins, so a walrus there would bind in the wrong scope:

<!-- spec-sweep: error SPY0704 -->
```python
def main() -> None:
    xs: list[int] = [1, 2, 3]
    r = [y for y in (t := xs)]    # error SPY0704: walrus in iterable
```

A walrus in the **element** or **condition** position is accepted — it is local to the
comprehension, unless it reuses a visible outer name (see above):

```python
xs: list[int] = [1, 2, 3]
r = [v for x in xs if (v := x * 2) > 2]
print(r)   # [4, 6]
```

The iteration variable is a variable like any other, so a walrus in the element or condition may write
it; Python refuses that program:

<!-- spec-sweep: output -->
```python
def main() -> None:
    xs: list[int] = [1, 2, 3]
    print([(i := i * 10) + i for i in xs])   # [20, 40, 60]
```

See [Walrus Operator — PEP 572](walrus_operator.md#pep-572-prohibited-positions-spy0704).

**Shadowing Outer Variables:**

Comprehension variables may shadow variables from the enclosing scope. The outer variable is not modified:

```python
x = 100
squares = [x ** 2 for x in range(5)]  # This 'x' shadows outer 'x'
print(x)  # 100 - outer 'x' unchanged
print(squares)  # [0, 1, 4, 9, 16]

name = "outer"
lengths = {name: len(name) for name in ["a", "bb", "ccc"]}
print(name)  # "outer" - unchanged
```

**Unique Variable Names Required:**

Within a single comprehension, each `for` clause must use a unique variable name. Reusing a variable name across multiple `for` clauses is a compile-time error:

```python
# ✅ OK - different variable names in each for clause
pairs = [(x, y) for x in range(3) for y in range(3)]

# ✅ OK - shadows outer scope (different from reuse within comprehension)
x = 100
result = [(x, y) for x in range(3) for y in range(3)]

# ❌ ERROR - same variable name in multiple for clauses
bad = [x for x in range(3) for x in range(3)]
# Compile error: Variable 'x' already declared in this comprehension

# ❌ ERROR - even with different structure
also_bad = [(x, x) for x in range(3) for x in range(3)]
# Compile error: Variable 'x' already declared in this comprehension
```

**Rationale:** Allowing the same variable name in multiple `for` clauses creates confusing code where the inner loop shadows the outer loop variable. This is almost always a bug rather than intentional behavior. Sharpy prohibits this pattern at compile time.

**Filter Clause Scope:**

Filter conditions (`if` clauses) can reference any variable declared in preceding `for` clauses:

```python
# Filter can use variables from any preceding for clause
result = [(x, y) for x in range(5) for y in range(5) if x + y < 4]
# [(0,0), (0,1), (0,2), (0,3), (1,0), (1,1), (1,2), (2,0), (2,1), (3,0)]

# Multiple filters
filtered = [x for x in range(20) if x % 2 == 0 if x % 3 == 0]
# [0, 6, 12, 18]
```

## Spread Unpacking in Comprehensions (PEP 798)

Comprehensions support `*` and `**` unpacking to flatten iterables or merge dicts in a single expression.

### List/Set Spread (`*`)

Use `*` as the element expression to flatten one level of nesting:

```python
its: list[list[int]] = [[1, 2], [3, 4], [5]]
flat: list[int] = [*it for it in its]
# [1, 2, 3, 4, 5]

# With filter
filtered: list[int] = [*it for it in its if len(it) > 1]
# [1, 2, 3, 4]

# Set spread
unique: set[int] = {*it for it in [{1, 2}, {2, 3}]}
# {1, 2, 3}
```

The result type is `list[T]` / `set[T]` where `T` is the element type of the spread value (one level of nesting is removed).

*Implementation*
- *🔄 Lowered - single-for: `iter.SelectMany(it => it)` wrapped in `new List<T>(...)`*
- *🔄 Lowered - multi-for: imperative loop with `.Extend(it)` / `.UnionWith(it)`*

### Dict Spread (`**`)

Use `**` as the spread expression to merge dicts from an iterable:

```python
dicts: list[dict[str, int]] = [{"a": 1}, {"b": 2, "c": 3}]
merged: dict[str, int] = {**d for d in dicts}
# {"a": 1, "b": 2, "c": 3}

# With filter
filtered: dict[str, int] = {**d for d in dicts if len(d) > 1}
# {"b": 2, "c": 3}
```

The result type is `dict[K, V]` inferred from the spread value type.

Later dicts overwrite earlier keys (same as `dict.update()` semantics).

*Implementation*
- *🔄 Lowered - imperative loop: `new Dict<K,V>()` + `.Update(d)` for each iteration*

## Async Comprehensions

Async comprehensions **are supported** inside `async def` functions: list, set, and dict comprehensions may use an `async for` clause and/or `await` in the element/key/value/filter, executing sequentially. See [async_programming.md](async_programming.md#async-comprehensions) for the rules, semantics, and examples.

Async *generator expressions* (`(x async for x in src)`) are not supported: the `async for` clause is
only available to list, set and dict comprehensions. A generator expression with an `async for`
clause, or an `await` anywhere but its first iterator, is refused with SPY0358 (see
[async_programming.md](async_programming.md#async-comprehensions)).

## Generator Expressions

A generator expression has a comprehension's syntax without the brackets, and produces an
`Iterator[T]` that is evaluated **lazily** and consumed **once**:

```python
def probe(i: int) -> bool:
    print(f"probe {i}")
    return i > 0

def main() -> None:
    xs: list[int] = [1, 2, 3]
    print(sum(x * 2 for x in xs))          # 12
    print(any(probe(i) for i in xs))       # probe 1 / True — stops at the first truthy element
    g = (x for x in xs if x > 1)
    print(list(g))                         # [2, 3]
    print(list(g))                         # [] — a generator is single-pass
```

**Where it may be written.**

- **Parenthesized**, anywhere a parenthesized expression is legal: an assignment right-hand side, a
  `return`, an f-string hole, a ternary arm, a lambda body, a `for` iterator, a comprehension
  element, or one argument among several.
- **Bare**, as the SOLE argument of a call — `sum(x for x in xs)` — which is Python's rule.

Every other bare spelling is refused by name with SPY0147 and the steer to parenthesize it:

```python
# print(sum(x for x in xs, 1))   # SPY0147 — generator expression must be parenthesized
# print(f(1, x for x in xs))     # SPY0147
# print(f(a=x for x in xs))      # SPY0147 — a keyword VALUE is not a bare-generator position
```

Clauses are the comprehension clauses: one or more `for`, each optionally followed by `if` filters.
The element type is the element expression's type, so the generator's type is `Iterator[T]` — the
same type `map`/`filter`/`iter` produce, which is why every consumer that takes an iterable takes a
generator expression with no special case.

*Implementation*
- *🔄 Lowered - a deferred LINQ chain (`src.Where(...).Select(...)`, nested clauses become
  `SelectMany`) wrapped in `Sharpy.Builtins.Iter(...)` so `next()` works. No collection is
  materialized and no statement is hoisted, which is what makes the laziness observable.*
