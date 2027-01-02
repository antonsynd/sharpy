# Spread Operator

> **Implementation status:** Spreading in collection literals (`[*a, *b]`, `{*s1, *s2}`, `{**d1, **d2}`,
> `(*t1, *t2)`) and positional call-site spreading (`f(*args)`) are implemented.
> `**kwargs` call-site spreading is rejected — see [rejected_proposals.md](rejected_proposals.md#dynamic_kwargs-and-kwargs-call-site-spreading).

The spread operator enables concise syntax for unpacking collections and objects in various contexts, extending Python's `*` and `**` operators.

## List Spreading

Spread elements from one list into another:

<!-- spec-sweep: fragment -->
```python
# Basic spreading
first = [1, 2]
second = [3, 4]
combined = [*first, *second]  # [1, 2, 3, 4]

# Mixed with literals
numbers = [1, 2, *middle, 99, 100]

# Multiple spreads
all_items = [*group_a, *group_b, *group_c]

# Flatten nested lists
nested = [[1, 2], [3, 4], [5, 6]]
flat = [*nested[0], *nested[1], *nested[2]]  # [1, 2, 3, 4, 5, 6]
```

## Dict Spreading

Merge dictionaries with spread syntax:

<!-- spec-sweep: fragment -->
```python
# Basic merging
defaults = {"timeout": 30, "retry": True}
user_config = {"timeout": 60, "debug": True}
merged = {**defaults, **user_config}
# {"timeout": 60, "retry": True, "debug": True}

# Later values override earlier ones
config = {**defaults, **user_config, "override": True}

# Conditional spreading
config = {
    **base_config,
    **(debug_settings if debug else {}),
    "mode": mode
}
```

## Function Call Spreading

Unpack positional arguments in function calls:

```python
def some_function(*xs: int) -> int:
    return len(xs)

def add(a: int, b: int) -> int:
    return a + b

# Positional arguments
args = [1, 2, 3]
result = some_function(*args)
# Equivalent to: some_function(1, 2, 3)

# Tuples are expanded to .Item1, .Item2, etc.
pair = (10, 20)
add(*pair)  # Equivalent to: add(pair.Item1, pair.Item2)

# ❌ REJECTED: **kwargs spreading in function calls
# kwargs = {"prefix": ">>", "suffix": "<<"}
# format_text(**kwargs)  # ERROR: dict spreading in calls is rejected
# Use named arguments instead: format_text(prefix=">>", suffix="<<")
```

## Tuple Spreading

Spread into tuple literals. The spread target must be a `tuple[...]` with known
arity at compile time; the result type concatenates element types from each
spread and literal element.

```python
# Spread into tuples
first: tuple[int, int] = (1, 2)
second: tuple[int, int] = (3, 4)
combined = (*first, *second)  # tuple[int, int, int, int] — (1, 2, 3, 4)

# Mixed with literals
point_2d: tuple[int, int] = (5, 6)
z_value = 7
coords = (*point_2d, z_value)  # Convert 2D to 3D
```

Spreading a non-tuple value (e.g., a `list[T]`) into a tuple literal is rejected
with `SPY0239` because tuple arities must be statically known.

## Set Spreading

Spread into set literals:

```python
# Combine sets
set1 = {1, 2, 3}
set2 = {3, 4, 5}
combined = {*set1, *set2}  # {1, 2, 3, 4, 5}

# Add individual elements
original_set = {1, 2}
new_element = 3
expanded = {*original_set, new_element}
```

## Object Copy with Named Arguments

Create modified copies of dataclass/struct instances using named arguments:

```python
@dataclass
class User:
    name: str
    email: str
    age: int

original = User(name="Alice", email="alice@example.com", age=30)

# Create copy with changes using named arguments
updated = original.copy(age=31, email="newalice@example.com")
```

> **Note:** The dict-spreading form `original.copy(**{"age": 31})` is rejected.
> See [rejected_proposals.md](rejected_proposals.md#dynamic_kwargs-and-kwargs-call-site-spreading).
> Use named arguments instead.

## Spreading Iterables

Spread any iterable, not just lists:

<!-- spec-sweep: fragment -->
```python
# Spread range
numbers = [*range(5)]  # [0, 1, 2, 3, 4]

# Spread string (creates list of characters)
chars = [*"hello"]  # ['h', 'e', 'l', 'l', 'o']

# Spread generator
values = [*generate_values()]

# Spread custom iterable
items = [*my_custom_collection]
```

## Rest Patterns (Destructuring)

Collect remaining elements in unpacking:

```python
# In list unpacking
first, *rest = [1, 2, 3, 4, 5]
# first = 1, rest = [2, 3, 4, 5]

# Middle collection
first, *middle, last = [1, 2, 3, 4, 5]
# first = 1, middle = [2, 3, 4], last = 5

# In function parameters (already supported)
def sum_all(first: int, *rest: int) -> int:
    return first + sum(rest)
```

## Type Safety

Spreading is type-checked at compile time:

<!-- spec-sweep: error SPY0227 -->
```python
# ✅ Compatible types
int_list: list[int] = [1, 2, 3]
more_ints: list[int] = [*int_list, 4, 5]

# ❌ Type mismatch
str_list: list[str] = ["a", "b"]
mixed = [*int_list, *str_list]  # ERROR: cannot mix int and str

# ✅ Use a common base type (e.g., object)
objects: list[object] = [*int_list, *str_list]
```

## Nested Spreading

Spreading can be nested:

```python
# Nested list spreading
groups = [[1, 2], [3, 4], [5, 6]]
flat = [*[*group for group in groups]]  # Flatten using comprehension

# Nested dict spreading
base = {"a": 1}
overrides = {"b": 2}
config = {**base, **{**overrides, "c": 3}}
```

## Common Patterns

**Combining Collections:**
<!-- spec-sweep: fragment -->
```python
# Concatenate lists
all_items = [*list1, *list2, *list3]

# Merge dictionaries with precedence
final_config = {**defaults, **env_config, **user_config}

# Combine sets
all_tags = {*required_tags, *optional_tags}
```

**Function Argument Forwarding:**
<!-- spec-sweep: fragment -->
```python
# Positional argument forwarding (supported)
def wrapper(*args: int):
    return underlying_function(*args)

# ❌ REJECTED: **kwargs forwarding — conflicts with static typing
# def wrapper(*args, **kwargs):
#     return underlying_function(*args, **kwargs)
# See rejected_proposals.md for rationale
```

**Immutable Updates:**
```python
# Add to immutable list
original = [1, 2, 3]
with_new = [*original, 4]  # Don't modify original

# Update immutable dict
original_dict = {"a": 1, "b": 2}
updated_dict = {**original_dict, "b": 3}  # Override "b"
```

**Building Complex Structures:**
<!-- spec-sweep: fragment -->
```python
# Build API request
request_data = {
    **base_headers,
    **auth_headers,
    "method": "POST",
    "body": {**payload, "timestamp": now()}
}
```

## Operator Positions

Where spreading is allowed:

| Context | Syntax | Example | Status |
|---------|--------|---------|--------|
| List literal | `[*expr]` | `[1, *others, 5]` | ✅ |
| Dict literal | `{**expr}` | `{**base, "key": val}` | ✅ |
| Set literal | `{*expr}` | `{1, *others, 5}` | ✅ |
| Function call (positional) | `f(*args)` | `func(*items)` | ✅ |
| Unpacking | `a, *rest = ...` | `first, *middle, last = items` | ✅ |
| Tuple literal | `(*expr)` | `(1, *others, 5)` | ✅ |
| Function call (kwargs) | `f(**kwargs)` | `func(**opts)` | ❌ Rejected |

## Limitations

- Cannot spread in type annotations
- Cannot spread in class definition
- Rest patterns must appear once in unpacking
- Dict spreading requires mapping type

<!-- spec-sweep: error SPY0101 -->
```python
# ❌ Cannot spread in type annotations
type MyList = list[*SomeType]  # ERROR

# ❌ Cannot spread in class bases
class MyClass(*bases):  # ERROR
    pass

# ❌ Multiple rest patterns
first, *middle1, *middle2, last = items  # ERROR

# ❌ Rest pattern must be named
first, *, last = items  # ERROR: rest pattern needs name
```

## C# Mapping

Spreading is lowered to appropriate C# constructs:

<!-- spec-sweep: fragment -->
```python
# Sharpy - list spreading
combined = [1, 2, *middle, 99, 100]
```
```csharp
// C# 9.0
var combined = new List<int> { 1, 2 };
combined.AddRange(middle);
combined.Add(99);
combined.Add(100);
```

**Dict spreading:**
<!-- spec-sweep: fragment -->
```python
# Sharpy
merged = {**defaults, **user_config, "override": True}
```
```csharp
// C# 9.0
var merged = new Dictionary<string, object>(defaults);
foreach (var kvp in user_config) {
    merged[kvp.Key] = kvp.Value;
}
merged["override"] = true;
```

**Function call spreading (positional):**
<!-- spec-sweep: fragment -->
```python
# Sharpy
result = function(*args)
```
```csharp
// C# 9.0 — tuple spread expands to .Item1, .Item2, etc.
// Iterable spread → .ToArray() for params T[]
var result = function(args[0], args[1], args[2]);
```

## Performance Considerations

- List spreading creates new collections (allocation cost)
- Dict spreading involves dictionary copies
- Multiple spreads compound allocation costs
- Consider preallocating for large collections

<!-- spec-sweep: fragment -->
```python
# Less efficient: multiple allocations
result = [*list1, *list2, *list3, *list4]

# More efficient: preallocate
result = []
result.reserve(len(list1) + len(list2) + len(list3) + len(list4))
result.extend(list1)
result.extend(list2)
result.extend(list3)
result.extend(list4)
```

## Comparison with Collection Methods

| Spread Syntax | Method Equivalent |
|---------------|-------------------|
| `[*a, *b]` | `a + b` or `a.extend(b)` |
| `{**a, **b}` | `{**a, **b}` or `a.update(b)` |
| `func(*args)` | Manual unpacking |

Spread syntax is preferred for readability and composability.

*Implementation: 🔄 Lowered - Expanded to collection operations:*
- *List spreading: `List.AddRange()` calls*
- *Dict spreading: Dictionary copy + merge operations*
- *Function spreading: Array access + named parameters*
- *Tuple spreading: Tuple concatenation helpers*
