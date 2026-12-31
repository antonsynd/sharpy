# Coverage, gate, mutants, depth and allocation for plan-273798

NOT a plan. For every trial commit of `docs/process/plans/plan-273798.md`: what the inputs run of the statements it replaces, what its gate said, which mutants the recorder sees, and what the change costs in stack and memory. The work list is `docs/process/plans/notes-plan-273798-candidates.md`.

## How it was measured

- **Coverage.** One full record of the base 93e125e19 under line coverage with the recorder at 7352ca26f: 45,167 inputs, `problems=0`, `unanswered=8` (run 52244644636, `claude/sxc-ci-26`), and one of the tip with the recorder at 46fcff9bd, 45,171 inputs (run 52308728380, `claude/sxc-ci-49`; the one problem it counts is the input that the base never answers and the tip does). A *statement* is a range of the coverage tool that touches a base line which the commit deletes or changes; at the tip, one that touches a line the slice wrote. 46fcff9bd adds four inputs for two statements of the tip (P4.3) and changes nothing else.
- **Gate.** One job per commit compares a full record with that of the base: `differing/missing/problems` (run 52244667449, `claude/sxc-ci-25`, recorder 7352ca26f, 45,167 inputs, 17,802 units). P10.3 and the 30 commits that a late change of the stack touched ran on 46fcff9bd, 45,171 inputs (runs 52293051766, `claude/sxc-ci-42`, and 52308730230, `claude/sxc-ci-47`). The four inputs of 46fcff9bd were compared for the commits of `Definitions.cs`' events too (run 52258984468, `claude/sxc-ci-29`): 0/0/0.
- **Unanswered.** Eight inputs on which the base never finishes; from P13.5 on it is seven, because the tip answers one (notes, "What cannot be seen").
- **Scans.** The source-scanning classes and the unit tests of `Lowering/` and `Semantic/Validation/`, in the same job. The filter leaves out `ScopeMeaningDifferentialTests` and `InitializerDependencyDifferentialTests` (20 minutes); the whole solution ran them once. Five more classes that it had left out, `TruthinessConformanceTests` (P5.1 edits it), `LogicalResultSteerMatrixTests`, `AssignmentTargetDispatchTotalityTests`, `DeferBodyControlFlowTotalityTests` and `NarrowingFlowAnalysisTotalityTests`, ran on their own on the base and on every one of the 94 commits: 406 of 406 passed each time (run 52344562865, `claude/sxc-ci-53`).
- **Mutants.** Each is one commit on its candidate's trial commit, joined with the recorder, on CI. It records five legs and, if they show nothing, everything. How each verdict was reached is above the table.
- **Shas** are those of `claude/sxc-f1` to `claude/sxc-f9`.

## Per commit

Net: product lines removed less lines added. Statements: covered / partly covered / unreached, with the final programs. New: base lines of the commit that an earlier commit of the same stack wrote.

| Id | Commit | Net | Base lines | Statements | New | Gate | Scans |
|---|---|---|---|---|---|---|---|
| P2.9 | `22b30a2a7` | 17 | 19 | 21 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.1 | `1b4ecef63` | 53 | 77 | 19 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.5 | `1766d8903` | 45 | 48 | 21 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.2 | `cea9ec0b6` | 35 | 68 | 41 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.3 | `a2194a5a0` | 32 | 70 | 39 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.4 | `9764dd14e` | 15 | 37 | 17 / 0 / 0 | 1 | 0/0/0 | 1752 |
| P3.7 | `835987ab4` | 12 | 36 | 26 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.9 | `4efe67563` | 16 | 31 | 27 / 1 / 0 | 0 | 0/0/0 | 1752 |
| P4.5 | `7d768cdd7` | 23 | 74 | 33 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P4.2 | `f7cf1f38c` | 38 | 70 | 23 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P4.3 | `9bd0af38b` | 39 | 91 | 64 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P4.4 | `4b30df60f` | 27 | 39 | 17 / 0 / 2 | 0 | 0/0/0 | 1752 |
| P4.1 | `7a469a893` | 83 | 118 | 109 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P4.11 | `2bf201ea0` | 11 | 20 | 26 / 0 / 0 | 0 | 0/0/0 | 1752 |
| W1 | `df82d1008` | 35 | 39 | 8 / 3 / 1 | 10 | 0/0/0 | 1752 |
| P1.1 | `ccd65c3a2` | 19 | 37 | 18 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P1.2 | `582d7d029` | 59 | 103 | 91 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P1.5 | `96ad222dd` | 14 | 21 | 19 / 0 / 1 | 0 | 0/0/0 | 1752 |
| P1.6 | `75a04232f` | 13 | 23 | 15 / 1 / 3 | 0 | 0/0/0 | 1752 |
| P2.3 | `428710720` | 13 | 25 | 5 / 0 / 1 | 0 | 0/0/0 | 1752 |
| P2.4 | `d18192cad` | 19 | 30 | 18 / 0 / 2 | 0 | 0/0/0 | 1752 |
| P2.5 | `69ae68c86` | 38 | 48 | 34 / 0 / 24 | 0 | 0/0/0 | 1752 |
| P2.6 | `a997add86` | 14 | 17 | 18 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P2.7 | `c6fa56acf` | 11 | 23 | 14 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P2.8 | `2104c0675` | 21 | 38 | 21 / 1 / 0 | 0 | 0/0/0 | 1752 |
| W2 | `feaadfb41` | 18 | 30 | 12 / 0 / 1 | 0 | 0/0/0 | 1752 |
| P5.1 | `6914592a6` | 38 | 57 | 40 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P5.4 | `1694e676f` | 30 | 53 | 31 / 1 / 0 | 0 | 0/0/0 | 1752 |
| P6.1 | `7447b21bc` | 24 | 51 | 23 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P6.5 | `5d0fc4c8f` | 40 | 49 | 33 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P6.7 | `1e0e06ac1` | 22 | 42 | 25 / 0 / 0 | 0 | 0/0/0 | 1752 |
| PX.6 | `069edeb21` | 30 | 32 | 23 / 0 / 6 | 0 | 0/0/0 | 1752 |
| W3 | `1d6030f89` | 23 | 35 | 12 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P9.1 | `e16487588` | 57 | 136 | 55 / 0 / 1 | 0 | 0/0/0 | 1752 |
| P10.1 | `99ca7cf6e` | 28 | 50 | 72 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P10.2 | `8ecb4474f` | 21 | 100 | 114 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P10.3 | `f13484c7a` | 26 | 44 | 32 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P10.7 | `5dc554978` | 52 | 93 | 59 / 3 / 1 | 0 | 0/0/0 | 1752 |
| W4 | `6514a8600` | 45 | 74 | 29 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.1 | `6b69fe3a1` | 65 | 87 | 47 / 4 / 1 | 0 | 0/0/0 | 1752 |
| P8.2 | `21ca4c3a6` | 44 | 78 | 52 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.3 | `6d41d155d` | 32 | 55 | 33 / 0 / 0 | 2 | 0/0/0 | 1752 |
| P8.4 | `b7b863e17` | 11 | 21 | 15 / 0 / 0 | 3 | 0/0/0 | 1752 |
| P8.5 | `4f2ef8962` | 16 | 33 | 20 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.6 | `3190fa00d` | 14 | 26 | 13 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.7 | `f9aae4ae1` | 22 | 35 | 26 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.8 | `ef51f4296` | 15 | 25 | 18 / 1 / 0 | 0 | 0/0/0 | 1752 |
| P11.1 | `1b4d1cccc` | 50 | 84 | 22 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P11.2 | `338186c96` | 24 | 96 | 52 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P11.3 | `871226ce4` | 33 | 62 | 38 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P11.5 | `042f8c4cc` | 23 | 60 | 49 / 0 / 0 | 0 | 0/0/0 | 1752 |
| PX.1 | `35383b138` | 36 | 63 | 5 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P7.3 | `092c90804` | 26 | 27 | 5 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P7.4 | `715a5e401` | 15 | 33 | 22 / 1 / 3 | 0 | 0/0/0 | 1752 |
| P7.5 | `82f0ab322` | 12 | 31 | 6 / 2 / 0 | 0 | 0/0/0 | 1752 |
| W5 | `c2d66d91f` | 80 | 117 | 42 / 0 / 1 | 11 | 0/0/0 | 1752 |
| P12.1 | `c980721d1` | 38 | 45 | 36 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P12.2 | `4b0ddaa99` | 34 | 74 | 41 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P12.4 | `706a59a69` | 17 | 34 | 18 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P13.2 | `f9f8b16a4` | 34 | 40 | 27 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P13.3 | `d99d9ae6e` | 45 | 54 | 1 / 0 / 10 | 0 | 0/0/0 | 1752 |
| P13.4 | `c214c5c9c` | 16 | 27 | 7 / 0 / 8 | 0 | 0/0/0 | 1752 |
| P13.5 | `e32783e2d` | 17 | 38 | 22 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P13.8 | `99db44c63` | 13 | 20 | 14 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P14.1 | `e63df941d` | 16 | 30 | 20 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P14.2 | `5db6d7a3d` | 15 | 39 | 18 / 1 / 0 | 0 | 0/0/0 | 1752 |
| P14.4 | `17f4d4214` | 13 | 20 | 20 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P14.6 | `73e85b43c` | 18 | 42 | 40 / 0 / 0 | 0 | 0/0/0 | 1752 |
| W6 | `15b5f0bdd` | 30 | 39 | 13 / 0 / 0 | 6 | 0/0/0 | 1752 |
| P6.3 | `780b40676` | 36 | 45 | 26 / 1 / 6 | 0 | 0/0/0 | 1752 |
| P5.2 | `479bef881` | 56 | 95 | 51 / 2 / 0 | 0 | 0/0/0 | 1752 |
| P5.3 | `ee372cb0e` | 68 | 119 | 59 / 2 / 5 | 0 | 0/0/0 | 1752 |
| P6.2 | `d788a282e` | 27 | 36 | 8 / 0 / 6 | 2 | 0/0/0 | 1752 |
| P6.4 | `02b881d51` | 17 | 27 | 11 / 1 / 0 | 0 | 0/0/0 | 1752 |
| P6.6 | `0493a8b2a` | 15 | 21 | 13 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P7.1 | `371a4da45` | 62 | 107 | 49 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P7.2 | `5d5851a46` | 28 | 54 | 34 / 1 / 1 | 0 | 0/0/0 | 1752 |
| P9.2 | `b2c0c807c` | 19 | 39 | 13 / 0 / 1 | 0 | 0/0/0 | 1752 |
| P9.4 | `0e6983710` | 14 | 28 | 10 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P9.3 | `7c0bbbd0f` | 89 | 147 | 10 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P2.1 | `f15f773e9` | 21 | 50 | 19 / 0 / 0 | 2 | 0/0/0 | 1752 |
| P2.10 | `e7c372792` | 17 | 34 | 16 / 0 / 0 | 4 | 0/0/0 | 1752 |
| P1.4 | `dcf031d34` | 19 | 26 | 15 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P3.8 | `c416c4e66` | 30 | 37 | 14 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.9 | `116482f6e` | 14 | 26 | 18 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P8.10 | `82f0f0aad` | 19 | 36 | 30 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P10.6 | `23a0bcf8e` | 15 | 32 | 30 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P10.8 | `22e9dffd3` | 30 | 37 | 29 / 0 / 0 | 0 | 0/0/0 | 1752 |
| P12.3 | `c5f8cb065` | 28 | 62 | 37 / 0 / 1 | 0 | 0/0/0 | 1752 |
| P13.1 | `2cd7679d8` | 28 | 39 | 27 / 0 / 0 | 1 | 0/0/0 | 1752 |
| P14.5 | `6f4ed8154` | 22 | 26 | 12 / 0 / 0 | 0 | 0/0/0 | 1752 |
| C1 | `d8bf2a677` | 0 | 12 | 0 / 0 / 0 | 0 | 0/0/0 | 1752 |

## Whole trees

| Tree | What | Result |
|---|---|---|
| `claude/sxc-join` 323bcca86: the tip with C2 and C3, joined with the recorder 46fcff9bd | whole solution | 89,768 passed, 0 failed, 10 skipped (run 52313542490); Python tests green (run 52313548565) |
| `claude/sxc-f8` fc2e08ad1, the tip with C2 | against `claude/sxc-c2-base-new` a012aa540, the base with C2's two fixture texts and the recorder 46fcff9bd: all 45,171 inputs | 0/0/0, `unanswered=7`; scans 1752 of 1752 (run 52308734706, `claude/sxc-ci-48`) |
| `claude/sxc-f9` 854fb1f77, the tip with C2 and C3 | against `claude/sxc-c3-base` 808cabbd9, the same base with C3's fixture text: all 45,171 inputs | 0/0/0, `unanswered=7`; scans 1752 of 1752 (run 52313480198, `claude/sxc-ci-52`) |
| `claude/sxc-recorder` c2d06a3f5, 45,143 inputs | A/A of the base | 0/0/0 (run 52234784451, `claude/sxc-ci-15`) |
| `claude/sxc-recorder` 46fcff9bd, 45,171 inputs | A/A of the base | 0/0/0, `unanswered=8` (run 52311688074, `claude/sxc-ci-51`) |

## Partial and unreached statements

At the base the commits replace 26 partly covered and 86 unreached statements; on the tip 18 partly covered and 6 unreached statements touch, beside 1,078 covered ones, a line that the slice wrote. The counts are those of the coverage tool, which counts a `foreach` as four. Neighbours with one account share a row. File names stand without `TypeChecker.`; an account cites `Operators.cs`, `Literals.cs`, `Patterns.cs` and `Dataclass.cs` for the longer names of the first column. **DEAD** by proof is a reading of the code, not a measurement; each proof was checked for a symbol from the incremental cache, a module outside the project, a circular base class and a referenced assembly. **LIVE** is code that no input of the recorder runs and a program written for this section does. **No source text runs it** marks code that only a unit test reaches.

The tool counts the two sides of an `if` only where they are statements of their own or an operand of `&&`, `??` or `? :`. So a test that was "covered" at the base can be "partial" on the tip with the same inputs.

### Of the base

| Base statement | Text | Coverage | Commit | Account |
|---|---|---|---|---|
| `Definitions.cs:627` | `bool isInterfaceMethod = baseOwner?.TypeKind == TypeKind.Interface;` | partial | P3.9 `4efe67563` | DEAD half: `baseOwner` null. The line runs only with a base method, and the search answers a method only together with its owner |
| `Definitions.cs:2755`, `:2815` | `return true;` and 1 more | unreached | P4.4 `4b30df60f` | DEAD: each method has one caller, which stands inside `if (tp.DefaultType != null)` (2707) for the same node, and the property is written only when the node is made |
| `Definitions.Dataclass.cs:47-52` | `onUntypedField: fieldDecl => AddError(` | unreached | W1 `df82d1008` | DEAD: a field without a type. The parser builds a class variable without a type only for a `const`, which the walk leaves out |
| `Definitions.cs:556-561`, `:646-651`, `:661-669` | `AddError(` and 2 more | partial | W1 `df82d1008` | DEAD half: `baseOwner` null, as 627. A target found in a .NET type has its owner too |
| `TypeDenotingReceiver.cs:328` | `return false;` | unreached | P1.5 `96ad222dd` | DEAD: an empty member name. `CheckMemberAccessCore` has returned for it on the same node (`Access.cs:158-165`) |
| `TypeChecker.cs:438-440` | `context = new SemanticContext(_services);` and 2 more | unreached | P1.6 `75a04232f` | No source text runs it: `_services` is set only by the constructor that takes the services, and only tests call that one |
| `TypeChecker.cs:449` | `if (context.CurrentFilePath == null && _currentFilePath != null)` | partial | P1.6 `75a04232f` | Half without an input of the recorder: `_currentFilePath` null. The language server runs it for the document it opens (measured). A path that is already set needs the services, as 438 |
| `ClassScopeRule.cs:364` | `_ => false,` | unreached | P2.3 `428710720` | DEAD: the four positions in a body have returned before, the other four have an arm. The position is always a literal member written in this file |
| `N6Declarations.cs:543` | `return null;` | unreached | P2.4 `d18192cad` | DEAD: every chain of scopes ends at the global one, which has the kind Module (`SymbolTable.cs:61`, `:371-372`), so the walk always answers |
| `N6Stores.cs:144` | `return false;` | unreached | P2.4 `d18192cad` | DEAD, as 543 |
| `N6Declarations.cs:791-796`, `:829-836` | `foreach (var element in list.Elements)` and 11 more | unreached | P2.5 `69ae68c86` | DEAD: `AstHelper.CanonicalizeStoreTarget` has made a tuple of every list display and removed the parentheses at each level that these walks enter, in a program with syntax errors too |
| `N6Stores.cs:283` | `if (InnermostFunctionScope() is { Name: LambdaScopeName })` | partial | P2.8 `2104c0675` | DEAD half: no function scope. A crossing store is answered only where the same query has found one |
| `TypeChecker.cs:1188-1193` | `AddError(` | unreached | W2 `feaadfb41` | No source text runs it: each of the 32 kinds of statement has an arm. A unit test with a statement type of its own does |
| `Expressions.Operators.cs:574` | `if (IntegerPowerRules.Classify(leftType, rightType)?.ResultType == SemanticType.ULong)` | partial | P5.4 `1694e676f` | DEAD half: `Classify` null. The caller has asked `IsInteger` of both written types (117-118), and an effective type is always one of those two |
| `Expressions.Operators.cs:3230-3233`, `:3237` | `BinaryOperator.And => "and",` and 4 more | unreached | PX.6 `069edeb21` | DEAD: no caller passes these five. `and`, `or` and `\|>` have their own methods (`:15-30`); `is` and `is not` have no dunder and always infer `bool`, so neither 221 nor 1655 sees them; 1958 is for `in` and `not in`; `OperatorValidator.cs:184` leaves all five out |
| `Expressions.Operators.cs:3238` | `_ => op.ToString()` | unreached | PX.6 `069edeb21` | DEAD: the enum has 27 members and the table 27 rows |
| `Statements.cs:873` | `return false;` | unreached | P9.1 `e16487588` | DEAD: each of the four members of the enum has an arm, and the value is made in the same call |
| `Statements.cs:2283-2284`, `:2556` | `exitMethod = typeSymbol?.Methods.FirstOrDefault(m => m.Name == exitName);` and 2 more | unreached, partial | P10.7 `5dc554978` | DEAD (2283, 2284: half): no symbol or no method. The kind "dunder" is given only after the same look-up on the same type has found the symbol and both methods |
| `Statements.cs:2560` | `if (enterMethod?.ReturnType != null && enterMethod.ReturnType is not VoidType)` | partial | P10.7 `5dc554978` | DEAD half: `enterMethod` null, as 2556, or a null `ReturnType`: the property is declared not null and starts as Unknown, and no place that writes it, the incremental cache included, suppresses the compiler's null check |
| `Statements.Patterns.cs:1991` | `return fallback;` | unreached | P8.1 `6b69fe3a1` | DEAD: the target is always an element of the array that is searched |
| `Statements.Patterns.cs:1994`, `:1998` | `return targetIndex < perElement.Count ? perElement[targetIndex] : fallback;` and 1 more | partial | P8.1 `6b69fe3a1` | DEAD half: `: fallback`. The test of the count before it bounds each index |
| `Statements.Unpacking.cs:225`, `:230` | `return targetIndex < valueNodes.Count ? valueNodes[targetIndex] : null;` and 1 more | partial | P8.1 `6b69fe3a1` | DEAD half: `: null`, as 1994 |
| `Expressions.Literals.cs:256-258` | `if (indexExpectations != null` | partial | P8.8 `ef51f4296` | No branch is missing. C# keeps one delegate for `ContainsTypeParameterType` in the whole class, and the block that makes it runs in whichever statement needs it first. In a full record that is another statement; a program with an annotated and a plain tuple literal alone runs all of it, and only in part once `g([1, 2])` with `xs: list[T]` stands before them. The recorded input `r743_named_and_open_tuples` expects a type parameter (`t: tuple[T, int8] = (v, 1)`), so that side runs too |
| `Expressions.cs:569-573` | `if (kwarg.Value is ModifiedArgument { InlineName: not null } modArg` and 3 more | unreached, partial | P7.4 `715a5e401` | DEAD (569-570: half): a modified argument as the value of a keyword. The parser builds one only for a positional argument; `f(x=out y: auto)` is a syntax error |
| `Expressions.cs:1226` | `_currentFacts = _narrowingFlow?.FactsBeforeBranch(matchExpr.Scrutinee) ?? _currentFacts;` | partial | P7.5 `82f0ab322` | No source text runs the half `?? _currentFacts`: the flow is null only when a test calls `CheckExpression` without a module |
| `Statements.Patterns.cs:83` | `_currentFacts = _narrowingFlow?.FactsBeforeBranch(matchStmt.Scrutinee) ?? _currentFacts;` | partial | P7.5 `82f0ab322` | As 1226 |
| `Expressions.cs:215-220` | `AddError(` | unreached | W5 `c2d66d91f` | No source text runs it: each of the 42 kinds of expression has an arm. As `TypeChecker.cs:1188` |
| `Utilities.cs:2378`, `:2461`, `:2877`, `:2922-2925` | `=> FirstInvalidAssignmentTarget(target) == null;` and 6 more | unreached | P13.3 `d99d9ae6e` | DEAD: four private methods without a caller |
| `Utilities.cs:2447-2451` | `TupleLiteral { IsListDisplay: true } => "list literal",` and 2 more | unreached | P13.3 `d99d9ae6e` | DEAD: the one caller takes a starred element first, and `FirstInvalidAssignmentTarget` never answers a tuple |
| `Utilities.cs:3257-3262`, `:3269-3274` | `if (reportHere)` and 7 more | unreached | P13.4 `c214c5c9c` | DEAD: the parser sets exactly one of the two types of an alias; after a syntax error there is no statement |
| `StoreConversion.cs:689-690` | `=> $"Type '{context?.CalleeDisplay ?? "?"}' does not support operator '{context?.Operat...` | partial | P14.2 `5db6d7a3d` | DEAD half: `context` null. Every check of an operand takes its position from the context. Both `"?"` for a missing text run (`m[1 if c else "x"]`) |
| `Expressions.Operators.cs:3268` | `AssignmentOperator.NullCoalesceAssign => "??=",` | unreached | P6.3 `780b40676` | DEAD: `??=` has returned to a method of its own (`Statements.cs:366-370`) |
| `Expressions.Operators.cs:3269` | `_ => op.ToString()` | unreached | P6.3 `780b40676` | DEAD: plain `=` is left out at `Statements.cs:390`, and the other operators have a row |
| `Statements.cs:451` | `if (AugmentedBinaryOperator(assignment.Operator) is { } binaryOp)` | partial | P6.3 `780b40676` | DEAD half: no binary operator. The eleven that get here have a row |
| `Statements.cs:710-711` | `AssignmentOperator.LeftShiftAssign => BinaryOperator.LeftShift,` and 1 more | unreached | P6.3 `780b40676` | DEAD: the one caller leaves the shifts out (449) |
| `Statements.cs:712-713` | `AssignmentOperator.NullCoalesceAssign => BinaryOperator.NullCoalesce,` and 1 more | unreached | P6.3 `780b40676` | DEAD, as `Operators.cs:3268` and `:3269` |
| `Expressions.Operators.cs:177-178` | `if (binOp.Operator == BinaryOperator.Power` | partial | P5.2 `479bef881` | DEAD half: no kind of power. `**` infers a type at this place only for two numeric builtins, and the classifier answers for each pair of them |
| `Statements.cs:544-545` | `if (assignment.Operator == AssignmentOperator.PowerAssign` | partial | P5.2 `479bef881` | DEAD half, as `Operators.cs:177` |
| `Expressions.Operators.cs:938-944` | `AddError("Piping to constructors is not yet supported",` and 2 more | unreached | P5.3 `ee372cb0e` | DEAD: the same look-up of the same name has returned for a type at 851-860 |
| `Expressions.Operators.cs:1051-1052` | `break; // Shouldn't happen due to tooMany check` and 1 more | unreached | P5.3 `ee372cb0e` | DEAD: the test of the count (1033) bounds the index |
| `Expressions.Operators.cs:1081-1083`, `:1093-1095` | `AddError($"Unknown keyword argument '{kwarg.Name}'",` and 1 more | partial | P5.3 `ee372cb0e` | DEAD half: `kwarg.Span` null. The one place that builds a keyword argument (`Parser.cs:1634-1644`) joins the spans of the name and the value; each token has a position, and each expression that can stand as the value takes its span from its tokens or parts. The rewrite of `_` keeps the argument's span. The reports themselves run (`1 \|> add(c=3)`, `1 \|> add(a=3)`) |
| `Expressions.Operators.cs:3383-3386` | `var (leftNode, rightNode) = OperandNodes(node);` and 3 more | unreached | P6.2 `d788a282e` | DEAD: a private overload without a caller |
| `Expressions.Operators.cs:3426`, `:3428` | `BinaryOp binOp => (binOp.Left, binOp.Right),` and 1 more | unreached | P6.2 `d788a282e` | DEAD: all six callers pass an assignment |
| `Expressions.Operators.cs:2934` | `if (exceptionSymbol != null && !IsExceptionSubtype(resolvedType, exceptionSymbol))` | partial | P6.4 `02b881d51` | DEAD half: no symbol for `System.Exception`. The framework assemblies always hold it |
| `Expressions.cs:971`, `:973` | `if (registryType != null && PrimitiveConversionResolver.IsPrimitiveConversion(registryT...` and 1 more | unreached, partial | P7.2 `5d5851a46` | DEAD (971: half): each of the 13 builtin types has a conversion function (all 13 were run) |
| `Statements.cs:211` | `inferredType = resolved;` | unreached | P9.2 `b2c0c807c` | DEAD: `BestCommonType` answers Unknown for a single `None` without a slot |
| `Utilities.cs:269` | `private bool IsTruthTestable(SemanticType type) => ClassifyTruthiness(type).isTruthTest...` | unreached | P12.3 `c5f8cb065` | DEAD: a private method without a caller |

### Of the tip

"Base" names the row above that the statement stands for; its account holds. Eight programs were written for the rows P4.3, P6.6, P8.7 and P8.8 and compared, base against tip, through `emit diagnostics`, `emit csharp` and `run` and in the language server: the same output. The four for P4.3, P6.6 and P8.7 are refused by both compilers, so for them only the refusal is compared. A second search found no difference either: about 3000 damaged fixture files, 1060 pairs of an imported class and a refused local class with its name and span (of four that were measured, three run `Definitions.cs:1648` and one runs `:1656` too), and hand-written programs, two of them also with an imported module outside the project and in an incremental build. The compilers compared are the base and a build of the tip that differs from it in comments and in the spelling of one null test in `HostScope`.

| Tip statement | Text | Coverage | Commit | Account |
|---|---|---|---|---|
| `Definitions.cs:402` | `=> _currentClass?.Methods.FirstOrDefault(m => m.Name == functionDef.Name && m.Declarati...` | partial | P3.4 `9764dd14e` | DEAD half: `_currentClass` null. All three callers (372, 411, 898) stand behind a test of it (361, 410, 894). At the base the expression stood in the callers, and a function outside a class ran the null half |
| `Definitions.cs:568-570` | `bool isInterfaceMethod = baseOwner != null` | partial | P3.9 `4efe67563` | Base `Definitions.cs:627`: `baseOwner` null |
| `TypeChecker.cs:435-437` | `var context = _services != null` | partial | P1.6 `75a04232f` | Base `TypeChecker.cs:438-440`: the services |
| `N6Stores.cs:130` | `=> HostScope(_symbolTable.CurrentScope)?.Kind == SymbolTable.ScopeKind.TypeBody;` | partial | P2.4 `d18192cad` | Base `N6Stores.cs:144`: no host |
| `Definitions.Dataclass.cs:44-46` | `onUntypedField: fieldDecl => AddError(` | unreached | W1 `df82d1008` | Base `Dataclass.cs:47-52` |
| `Definitions.cs:510-512`, `:575-577`, `:587-592` | `AddError(` and 2 more | partial | W1 `df82d1008` | Base `Definitions.cs:556-561`, `:646-651`, `:661-669`: `baseOwner` null |
| `Expressions.Operators.cs:548` | `if (IntegerPowerRules.Classify(leftType, rightType)?.ResultType != SemanticType.ULong)` | partial | P5.4 `1694e676f` | Base `Operators.cs:574` |
| `TypeChecker.cs:1142-1144` | `AddError(` | unreached | W2 `feaadfb41` | Base `TypeChecker.cs:1188-1193` |
| `Expressions.Literals.cs:873-875` | `if (TypeInferenceService.OperatorReceiverSymbol(viewType) is { } receiverSymbol` | partial | P8.7 `f9aae4ae1` | DEAD half: `__getitem__` in the table of operators. `Symbol.RegisterDunderMethod` files it under the protocols, for a class restored from the cache too, and no table made from a .NET type holds the name. The base asked the two tables in two statements, and both ran |
| `Expressions.Literals.cs:202-206` | `var decidedTypes = indexExpectations != null` | partial | P8.8 `ef51f4296` | Base `Literals.cs:256-258`: the shared delegate; the same programs show it |
| `Statements.Patterns.cs:998-1000`, `:1068-1070` | `if (propertyPattern.Type != null` and 1 more | partial | P11.2 `338186c96` | DEAD half: a pattern without a head. The parser builds each of the two kinds in one place, with its head (`Parser.Statements.cs:2288`, `:2322`). The base tested the head in a statement of its own |
| `Statements.Patterns.cs:1635` | `return valueType is UnknownType ? CheckExpression(valueNode) : valueType;` | partial | P11.3 `871226ce4` | DEAD half: `: valueType`, a value with a node, a known type and no slot. Two callers pass Unknown with each node (`Statements.cs:101`, `Patterns.cs:1605`); the third has nodes only where the counts differ, and that is reported before (`Statements.cs:134-138`). At the base a value without a node ran this arm; now it returns at 1559 |
| `Statements.Patterns.cs:80` | `_currentFacts = _narrowingFlow?.FactsBeforeBranch(scrutinee) ?? _currentFacts;` | partial | P7.5 `82f0ab322` | Base `Expressions.cs:1226` and `Patterns.cs:83` |
| `Expressions.cs:209-211` | `AddError(` | unreached | W5 `c2d66d91f` | Base `Expressions.cs:215-220` |
| `Utilities.cs:3001`, `:3007-3008` | `Refuse($"Type alias '{typeAlias.Name}' must have a type", DiagnosticCodes.Semantic.Inva...` and 1 more | unreached | P13.4 `c214c5c9c` | Base `Utilities.cs:3257-3262` and `:3269-3274` |
| `StoreConversion.cs:676-677` | `=> $"Type '{_storeContext?.CalleeDisplay ?? "?"}' does not support operator '{_storeCon...` | partial | P14.2 `5db6d7a3d` | Base `StoreConversion.cs:689-690`: no context |
| `Expressions.Operators.cs:2937-2939` | `=> TypeInferenceService.AssignmentOperatorToBinaryOperator(op) is { } binary` | partial | P6.3 `780b40676` | Base `Operators.cs:3269`: an operator without a binary one |
| `Statements.cs:384` | `if (TypeInferenceService.AssignmentOperatorToBinaryOperator(assignment.Operator) is { }...` | partial | P6.3 `780b40676` | Base `Statements.cs:451` |
| `Statements.cs:449-451` | `if (TypeInferenceService.AssignmentOperatorToBinaryOperator(assignment.Operator) is { }...` | partial | P5.2 `479bef881` | DEAD half: an operator without a binary one. `=` and `??=` have returned or been left out before, as base `Operators.cs:3268` and `:3269`. The base tested one operator at a time |
| `Expressions.Access.Calls.cs:6555` | `return;` | unreached | P6.6 `0493a8b2a` | DEAD: a receiver without a recorded type. The one call (576) stands after `ResolveFunctionSymbolFromMemberAccess` (479), which checks the receiver, and each check records a type. The base asked for null and Unknown in one condition, and Unknown ran it |

## Report sites and branches of the 21 files

A *report site* is a line that calls `AddError`, a `Report...`, a `Refuse...` or a `Steer...` method; the 21 files have 341. Before this slice the record ran 270 in full, 9 in part and 62 not at all; with the final programs it runs 325 in full, 8 in part and 8 not at all. The 16 have an account in the tables of the section before or below: each half or site is dead by proof, or is reached only by a tree that no source text gives.

Every range that is left was read and has an account. 118 accounts read *dead*; the others are in the second table. OUTSIDE: only a host other than the compiler reaches it. CACHE, ASSEMBLY: it needs a symbol of that origin which the shapes of the recorder do not hold. NOT FOUND: live as far as we know. A range that a commit replaces is in the section before, with its own account.

| File | Before: full / in part / not run | Now |
|---|---|---|
| `TypeChecker.BestCommonType.cs` | 154 / 2 / 4 | 159 / 1 / 0 |
| `TypeChecker.CalleeResolution.cs` | 42 / 0 / 0 | 42 / 0 / 0 |
| `TypeChecker.ClassScopeRule.cs` | 247 / 13 / 26 | 269 / 7 / 10 |
| `TypeChecker.DeclarationOrder.cs` | 330 / 6 / 9 | 337 / 4 / 4 |
| `TypeChecker.DeclarationWithoutInitializer.cs` | 38 / 3 / 2 | 39 / 2 / 2 |
| `TypeChecker.Definitions.Dataclass.cs` | 21 / 0 / 1 | 21 / 0 / 1 |
| `TypeChecker.Definitions.cs` | 1,440 / 22 / 47 | 1,485 / 15 / 9 |
| `TypeChecker.Expressions.Literals.cs` | 606 / 8 / 27 | 621 / 6 / 14 |
| `TypeChecker.Expressions.Operators.cs` | 1,307 / 44 / 142 | 1,442 / 19 / 32 |
| `TypeChecker.Expressions.cs` | 603 / 18 / 63 | 655 / 11 / 18 |
| `TypeChecker.GenericHost.cs` | 28 / 1 / 1 | 30 / 0 / 0 |
| `TypeChecker.N6Declarations.cs` | 439 / 16 / 52 | 472 / 8 / 27 |
| `TypeChecker.N6Stores.cs` | 122 / 5 / 15 | 136 / 3 / 3 |
| `TypeChecker.OrderScopeAmbiguity.cs` | 1 / 0 / 0 | 1 / 0 / 0 |
| `TypeChecker.Statements.Patterns.cs` | 828 / 21 / 92 | 925 / 9 / 7 |
| `TypeChecker.Statements.Unpacking.cs` | 172 / 3 / 6 | 178 / 3 / 0 |
| `TypeChecker.Statements.cs` | 1,244 / 39 / 71 | 1,325 / 18 / 11 |
| `TypeChecker.StoreConversion.cs` | 223 / 3 / 16 | 234 / 2 / 6 |
| `TypeChecker.TypeDenotingReceiver.cs` | 116 / 6 / 16 | 135 / 2 / 1 |
| `TypeChecker.Utilities.cs` | 1,180 / 32 / 91 | 1,236 / 18 / 49 |
| `TypeChecker.cs` | 361 / 9 / 17 | 368 / 8 / 11 |
| all | 9,502 / 251 / 698 | 10,110 / 136 / 205 |

**Live, or not proven dead, and no input runs it:**

| Range | Kind | What it needs, what was tried |
|---|---|---|
| `TypeChecker.cs` 397, 398 | OUTSIDE | The null-default halves need a TypeChecker constructed without a logger or without a pipeline; FileCompilationPipeline passes both. |
| `TypeChecker.cs` 419-424, 425-427, 438-440, 449 | OUTSIDE | Constructor over CompilerServices and the SemanticContext it makes. FileCompilationPipeline uses the other constructor, so only a caller that builds a checker over the services runs these. |
| `TypeChecker.cs` 586 | OUTSIDE | Getter of the current file path; no reader found on the path of a compile. |
| `TypeChecker.cs` 651 | OUTSIDE | The half for a missing module registry: a checker built without one. Every CLI compile has one. |
| `TypeChecker.cs` 829-830 | OUTSIDE | FileCompilationPipeline always sets ModuleIdentityFilePath when it has a path. The other half needs a checker built by hand, or a compile of text without a path. |
| `TypeChecker.cs` 856 | NOT FOUND | Needs a diagnostic without a code in the checker's bag. I saw no such report in the files I read, but did not search all callers of AddError and AddWarning. |
| `Definitions.cs` 1418 | CACHE | Reached. Shape: lib.spy (unchanged, from the cache) has `interface IJoin: def join(self, other: Self) -> Self`; main.spy (edited) has `interface IMore(IJoin): def join(self, other: int) -> Self` and a class that implements IMore with both overloads. The propagated copy arrives already typed, so two methods share the key. Seen with `reach.py --cmd 'project --incremental'` on a second build: no -> yes, builds. Files: /tmp/claude-0/s/664587294855/scratchpad/r2work/warm; build again after an edit of main.spy. Cold it is not reached: overloads of one interface write only the first symbol. NOT dead: a candidate that drops the `seen` test would be wrong. |
| `Definitions.cs` 959 | NOT FOUND | A program reaches it (def f(f: int) -> int: yield f; reach.py: partial -> yes), but the assert ends the process, so it must NOT go into the recorder of a Debug build. It is kept outside the probes in /tmp/claude-0/s/664587294855/scratchpad/r2work/crash/. No program found that reaches it and lives. |
| `Definitions.cs` 1048 | OUTSIDE | The leg ModuleRegistry == null. Only a TypeChecker built without a registry (a unit test, or an API caller without one) takes it. |
| `Definitions.cs` 1092 | NOT FOUND | One program with a module def, a struct method, an interface method and a class method still shows partial. By reading, the three outcomes (null, other kind, class) all run there; I take the rest for an artefact of how the pattern is compiled. |
| `Expressions.Operators.cs` 379 | CACHE | Needs a BuiltinType whose ClrType is null. By reading, only SymbolSerializer makes one, when a cached CLR origin does not resolve. |
| `Expressions.Operators.cs` 2055 , 2056 | ASSEMBLY | Needs a non-generic CLR type with a public Contains whose parameter the bridge cannot name, by reading a non-generic interface. Tried ArrayList, Hashtable, StringCollection, CookieCollection, Rectangle and IDictionary, and searched the documentation files of the reference pack: none found there. A referenced class with bool Contains(ISomething) should do it. |
| `Expressions.Operators.cs` 2075-2076 | NOT FOUND | Now run for the first time, with an optional of an optional over str and bytes. Not run in one program: an underlying CLR class that is no builtin and an underlying class of the program, with an optional needle. The half 'Symbol is null' reads dead, as at 2078. |
| `Expressions.Operators.cs` 2170 | ASSEMBLY | Closing brace after a CLR Contains whose parameter maps to no primitive, on a BuiltinType. No such builtin was found; it would need a referenced type of that shape. |
| `Expressions.cs` 1497 | NOT FOUND | Tried a module (`import math as max`) and an imported function (`from lib import size as len`) bound below the reader. Neither is refused, because their DeclaringFilePath is not the current file (1365). A type parameter is never in the module scope. |
| `StoreConversion.cs` 699 | NOT FOUND | The slot of a hole is `object`, and SemanticType.IsAssignableTo(object) is true in the base record. Conditionals in a hole over a module, function, lambda, void call, None, T, T?, a result, a task, a union case, a generator, a tuple, an array and a type name were all admitted or refused elsewhere. The P14.2 trap says a conditional in a hole reaches it; I found no value that does. |
| `Statements.cs` 1292-1295 | NOT FOUND | Tried a variable above and below, a const, a property, a function, an imported variable, an imported const, an imported module and a name no module has. The halves left are, by reading, a null module scope, a symbol without a line, and an import binding beside an own variable of the same name; I did not find a program for them. |
| `Utilities.cs` 198 | CACHE | Needs a UserDefinedType that has a name but no symbol, and whose name is in no scope. Such a type is built only from the symbol cache or module discovery and bridge code (SymbolSerializer, CachedModuleDiscovery, ClrTypeBridge, ModuleLoader). |
| `Utilities.cs` 932, 2314, 2315 | NOT FOUND | A cached method-group delegate or a short-circuit half is missing. One program must take all halves in one process. Tried formals and results of function and tuple type with and without a type parameter, functions returning functions and tuples, and an overload set into function types. |
| `Utilities.cs` 1435 | CACHE | Same generic definition and equal argument counts but another parameter count. A wrong count is refused earlier with SPY0224 (tried Box[int, str], Action and Func of other counts). Only a type restored wrongly from the cache would come here. |
| `Utilities.cs` 1494 | CACHE | Two generic types without a definition, compared by name. The definition is lost in the symbol cache and in module extraction. Tried results of to_lookup and group_by in isinstance, match, cast and as arguments of sort and SortedSet. |
| `Utilities.cs` 1769 | NOT FOUND | Needs an object element and a tuple element. Tried LINQ results of Dictionary, Queue and a .NET list of lists, and Enumerable.append of object; the range stayed partial. |
| `Utilities.cs` 2052-2054 | NOT FOUND | The null half of the pattern on the CLR type; no program I tried brings a null CLR type to it. |
| `Utilities.cs` 2144 | ASSEMBLY | A delegate symbol without an Invoke method. A source delegate always has one; at most a malformed referenced or cached symbol. May be dead. |
| `Utilities.cs` 2295 , 2316 | CACHE | UnionType is constructed only in SymbolSerializer, and in TypeSubstitution from an existing UnionType. |
| `Utilities.cs` 2296 | NOT FOUND | TaskType arm of ReferencesTypeParameterNamed. Tried a formal (Task[T]) -> int with lambdas in two programs; the annotation seems to give a GenericType named Task, not a TaskType. TaskType comes from async function results and the CLR bridge. |
| `Utilities.cs` 2961-2964 | OUTSIDE | The halves left are the null file path sides; the command line always gives a path. |
| `Utilities.cs` 3009-3010 | OUTSIDE | ContinueAfterError is true by default (TypeChecker.cs 335) and git grep finds no place in src that sets it. Only a host that sets it false reaches the throw. |
| `Utilities.cs` 3164-3169 | NOT FOUND | ResolveEventOwner with a type name as receiver. Tried Button.pressed.invoke, Button.shared.invoke and Button.shared?.invoke. Access marks an event access only on an instance receiver, so it probably reads dead (see defects 2 and 3). |
| `Utilities.cs` 3256-3264, 3268-3276 | OUTSIDE | An alias with neither or both of Type and FunctionType. ParseTypeAlias always sets exactly one; only a hand-built AST reaches them. |

## Mutants

316 mutants of the candidates, one set per candidate, each a way in which that candidate could plausibly have gone wrong, and the three defects of slice 2 (`S2`): **the recorder sees all 319.** Every mutant is one commit on its candidate's own trial commit, joined with the recorder. The commits of W5 and P9.3 changed after their first run, so their eight mutants ran again on the final ones (`claude/sxc-ci-50`, run 52311684603).

First run: `claude/sxc-ci-22` (run 52234711429) with the recorder at b08e3ac12, five legs (4,885 inputs) and, if they show nothing, all 44,106. What it missed was given programs (c2d06a3f5 to 46fcff9bd) and run again with 46fcff9bd in the legs `wrong`, `limits` and `shapes`: `claude/sxc-ci-40` (run 52270123268) and `claude/sxc-ci-41` (run 52282063027). P10.3 was rewritten after that and has its own run, `claude/sxc-ci-44` (run 52293141685); 13 that the first run missed late are in `claude/sxc-ci-46` (run 52295250803). The column "Run" names the run of the verdict. The three rows `S2` are the defects of b551018dc (slice 2's G1.1, G4.3 and G4.4), put back into the finished tree of the trial joined with the recorder.

"Program" is the first input that shows it, "Channel" what changes there ("+n" counts further stores), "Differ" the number of inputs that differ in the legs of that run; "(full)" marks a mutant that only the full record shows.

| Mutant | What it breaks | Program | Channel | Differ | Run |
|---|---|---|---|---|---|
| P1.1-m1 | the refusal of a module reference does not stop: a Discard is recorded for a refused statement | a/statements/expression_statement_refuse_module_1622 | _statementLowerings | 1 | ci-22 |
| P1.1-m2 | the lambda test looks at the expression with its parentheses | a/statements/expression_statement_refuse_paren_lambda_1622 | diagnostics, emitter calls | 1 | ci-22 |
| P1.1-m3 | a variable of function type is elided like a method group | r698_expression_statement_kinds | diagnostics, _statementLowerings, emitter calls | 2 | ci-40 |
| P1.1-m4 | a method group statement is lowered as a plain statement | a/bare_method_group_merge_1617 | diagnostics, _statementLowerings, emitter calls | 7 | ci-22 |
| P1.1-m5 | an ellipsis statement is recorded as a Discard | a/access_modifiers/access_decorator_conflicting | diagnostics, _statementLowerings | 76 | ci-22 |
| P1.2-m1 | only an accepted verdict admits an operand (three verdicts more refuse) | crowded/03/0314 | diagnostics, _expressionTypes | 9 (full) | ci-22 |
| P1.2-m2 | a bare None is skipped instead of refusing the candidate | r332_repeated_keywords_of_constructors | diagnostics, _expressionTypes | 2 | ci-22 |
| P1.2-m3 | the last of two winners is taken | variants/061/06141-1 | diagnostics, LocalBindingLedger._entries | 1 (full) | ci-22 |
| P1.2-m4 | the two reports of a row without a type swapped | a/basics/untyped_none_binding_auto_refused_1516 | diagnostics | 6 | ci-22 |
| P1.2-m5 | the slot of `None` is asked when no operand is `None`, and not when one is | a/basics/untyped_none_binding_auto_refused_1516 | diagnostics | 6 | ci-22 |
| P1.4-m1 | every parameter takes the first argument | a/algorithms/word_frequency | _expressionTypes, lowered nodes, +1 | 131 | ci-22 |
| P1.4-m2 | a host with one parameter is not closed | r258_calls_of_objects_with_several_call_methods | diagnostics, lowered nodes, _expressionTypes | 4 | ci-22 |
| P1.5-m1 | the enum under a generic is recorded like any nested enum | r376_members_of_types_behind_a_generic | C#, _memberAccessResolutions, emitter calls | 6 | ci-40 |
| P1.5-m2 | a static of a type nested under a generic keeps the open type of its declaration | r376_members_of_types_behind_a_generic | diagnostics, _expressionTypes | 4 | ci-40 |
| P1.5-m3 | a static of a constructed generic keeps the open type of its declaration | r376_members_of_types_behind_a_generic | _expressionTypes, types | 6 | ci-40 |
| P1.5-m4 | the refusal of an absent member names the nearest member | r713_type_receivers_refused | diagnostics | 1 | ci-40 |
| P1.6-m1 | a folded float constant does not start another pass | r700_float_constants_in_reverse_order | emitter calls, lowered nodes, +2 | 2 | ci-40 |
| P1.6-m2 | the last constant alone decides whether another pass runs | r695_constants_in_reverse_order | diagnostics, emitter calls | 2 | ci-40 |
| P1.6-m3 | the validators do not get the file path | a/errors/error_recovery/circular_with_type_error | diagnostics, CompilationUnit.Phase | 7 | ci-22 |
| P2.1-m1 | the order rule reports SPY0200 | a/classes/class_body_member_at_or_after_outer_binding_n2 | diagnostics | 3 | ci-22 |
| P2.1-m2 | the kind rule reports SPY0619 | r44_references_and_calls_as_defaults | diagnostics | 4 | ci-22 |
| P2.1-m3 | a refused expression is not marked | limits/bare_member_name_in_method_2360 | _errorRecoveryNodes | 11 (full) | ci-22 |
| P2.3-m1 | a @static event is admitted | r364_class_level_reads_of_siblings | _classBodySiblingReads, _errorRecoveryNodes | 4 | ci-40 |
| P2.3-m2 | only a const is admitted | a/classes/class_body_earlier_property_under_outer_binding | diagnostics, _errorRecoveryNodes | 13 | ci-22 |
| P2.3-m3 | an instance member is admitted | r44_references_and_calls_as_defaults | diagnostics, _classBodySiblingReads | 4 | ci-22 |
| P2.4-m1 | a block hosts its own stores | a/async/async_guarded_out_inline_decl | C#, _targetBindings, emitter calls | 8 | ci-22 |
| P2.4-m2 | a store of the module is taken for a type body's | limits/probes/r459_stores_to_a_module_variable_by_place | Scope._symbols, _variableTypes, +3 | 10 | ci-40 |
| P2.4-m3 | the scope that asked is returned in place of the function that hosts it | a/algorithms/binary_search | diagnostics, _expressionTypes | 302 | ci-22 |
| P2.5-m1 | the receivers of a for target are visited before its names | r424_declared_name_in_a_starred_target | diagnostics | 5 | ci-41 |
| P2.5-m2 | the receivers of a target are not visited | a/scoping/n6_for_subscript_target_above_declaration_2424 | diagnostics, emitter calls | 1 | ci-22 |
| P2.5-m3 | the leaves of a compound target come last first | r448_order_of_binders_and_receivers | diagnostics | 3 | ci-41 |
| P2.5-m4 | a starred part is a leaf | r34_static_reads_through_lambdas_and_calls | diagnostics | 1 | ci-22 |
| P2.6-m1 | the walk stops at a lambda | r435_lambda_reads_a_refused_name | diagnostics, _errorRecoveryNodes | 4 | ci-41 |
| P2.6-m2 | only the node itself is asked | r435_lambda_reads_a_refused_name | diagnostics, _errorRecoveryNodes | 6 | ci-41 |
| P2.7-m1 | a bare declaration records the binding of an escaped variable | r195_escaped_callee_under_a_global_declaration | _n6BodyDeclarations | 1 | ci-22 |
| P2.7-m2 | the bindings of the pre-pass are not recorded | a/async/async_guarded_narrowed_uses | emitter calls, lowered nodes, +2 | 3 | ci-22 |
| P2.7-m3 | a declaration over the module's own def or type is refused whole | r195_escaped_callee_under_a_global_declaration | Scope._n6Declarations | 2 | ci-22 |
| P2.7-m4 | an escaped binding is reached by a bare use | limits/probes/r406_accepted_declarations | Scope._n6Declarations, _callTargets, +3 | 8 | ci-40 |
| P2.8-m1 | a type body's store is told as one to the enclosing function | a/scoping/type_body_initializer_store_refused_2151 | diagnostics | 1 | ci-22 |
| P2.8-m2 | every store to the module gets the text of a type body | a/scoping/n6_steer_intermediate_global_2424 | diagnostics | 6 | ci-22 |
| P2.8-m3 | an argument opens like a statement | variants/052/05229-1 | diagnostics | 1 (full) | ci-22 |
| P2.8-m4 | the owner of a let is written as a possessive | r391_store_to_a_let_of_another_function | diagnostics | 5 | ci-40 |
| P2.9-m1 | NestedTypeDeclaredBy compares the name of a class only: a nested struct or enum is not found | a/multi_file/imported_nested_types | LocalBindingLedger.OwnerScopeId, Scope.Id, +3 | 27 | ci-22 |
| P2.9-m2 | FieldDeclaredAt finds constants only: an unannotated field read before its declaration keeps auto | limits/probes/r369_forward_reads_of_members_that_have_no_type | LocalBindingLedger.OwnerScopeId, Scope.Id, +3 | 10 | ci-40 |
| P2.10-m1 | the span of a refused bare store ends at its target | a/errors/class_attribute_bare_augmented | diagnostics | 8 | ci-22 |
| P2.10-m2 | the span of a crossing store ends at its target | a/scoping/n6_steer_intermediate_global_2424 | diagnostics | 4 | ci-22 |
| P3.1-m1 | DefineTypeParameter drops the constraints | a/delegates/delegate_with_constraints_0001 | symbols, _typeAnnotations, +3 | 39 | ci-22 |
| P3.1-m2 | a type body declares its type parameters without the declaring type (facts only) | a/basics/backtick_type_decl_keyword_name | symbols, _typeAnnotations, +3 | 254 | ci-22 |
| P3.1-m4 | a delegate does not define its type parameters | a/delegates/delegate_declaration_0012 | diagnostics, Scope._symbols | 16 | ci-22 |
| P3.2-m1 | the return type of an interface __init__ is forced to None | crowded/06/0634 | symbols | 7 (full) | ci-22 |
| P3.2-m2 | the annotation of __init__ is not resolved, so an unknown name in it reports late | a/access_modifiers/access_decorator_on_dunder | _typeAnnotations | 2 | ci-22 |
| P3.2-m3 | a method without self is not static | crowded/04/0460 | diagnostics, _errorRecoveryAnnotations | 30 (full) | ci-22 |
| P3.2-m4 | an interface method never has the static context | a/self_type/self_type_in_static_interface | diagnostics, emitter calls | 1 | ci-22 |
| P3.3-m1 | a generator dunder is wrapped as well | a/async/async_with_generators_0074 | symbols, types, +2 | 50 | ci-22 |
| P3.3-m2 | an async generator is wrapped in a Task again | a/async/async_comprehension_async_for | symbols, types, +2 | 38 | ci-22 |
| P3.3-m3 | an async def that returns nothing gives Task[None], not Task | a/async/async_basic | symbols, types, +2 | 85 | ci-22 |
| P3.3-m4 | a generator without an annotation is wrapped | r19_test_decorator_combinations | symbols, types, +2 | 2 | ci-22 |
| P3.4-m1 | the metadata passes find no symbol for a constructor | crowded/04/0486 | diagnostics, symbols, failures | 30 (full) | ci-22 |
| P3.4-m2 | the async pass marks the symbol found at the head, not the one looked up in the scope of the def | r418_cached_def_whose_parameter_has_its_name | diagnostics, _errorRecoveryNodes | 4 | ci-41 |
| P3.4-m3 | the cache pass marks the symbol found at the head, not the one looked up in the scope of the def | crowded/16/1681 | symbols | 1 (full) | ci-22 |
| P3.4-m5 | OwnMethodOf goes by the name alone: the first overload is marked | a/classes/interface_explicit_iequatable_plus_eq_same_1746 | _functionDeclarationSymbols, symbols, +2 | 71 | ci-22 |
| P3.5-m1 | a bare @lru_cache means no size limit, not 128 | a/multi_file/unimported_module_codegen_error_2028 | C#, symbols, emitter calls | 13 | ci-22 |
| P3.5-m2 | an abstract method with the stub body is refused too | a/access_modifiers/access_modifiers | diagnostics, emitter calls | 58 | ci-22 |
| P3.7-m1 | the two recorders of the base list run in the other order | a/generics/type_parameter_default_base_arms_1404 | LocalBindingLedger.OwnerScopeId, LocalBindingLedger._entries, +3 | 4 | ci-22 |
| P3.7-m2 | a struct does not check the order of type parameter defaults | r427_default_that_breaks_a_type_constraint | LocalBindingLedger.OwnerScopeId, Scope.Id, +3 | 7 | ci-41 |
| P3.7-m4 | a class records no bridges for a self interface | a/self_type/self_interface_generic_declaring_1342 | C#, emitter calls, _codeGenInfo, +1 | 8 | ci-22 |
| P3.8-m1 | a local enum is checked | r59_declaration_in_a_match_arm | _expressionTypes | 2 | ci-22 |
| P3.8-m2 | a declined definition is reported a second time | crowded/00/0039 | diagnostics, CompilationUnit.Phase | 276 (full) | ci-22 |
| P3.9-m1 | any overload with a body decides, not the first of the name | r433_interface_overloads_abstract_and_default | diagnostics, emitter calls | 4 | ci-40 |
| P3.9-m2 | the second query asks the current class, not the owner of the base method | r450_override_through_a_derived_classs_interface | diagnostics, emitter calls | 4 | ci-40 |
| P3.9-m3 | the last interface is named, not the first | r461_two_override_reports_of_one_method | diagnostics | 3 | ci-40 |
| P4.1-m1 | the init accessor of a module property returns nothing | r415_bodies_of_module_property_accessors | diagnostics, emitter calls | 3 | ci-40 |
| P4.1-m2 | an accessor with @override is not an override | a/computed_receiver_member_value_position_1636 | diagnostics, emitter calls | 2 | ci-22 |
| P4.1-m3 | the name of the property is not the current method | a/computed_receiver_member_value_position_1636 | diagnostics, emitter calls | 2 | ci-22 |
| P4.1-m5 | an event accessor goes through the helper | variants/111/11116-0 | diagnostics | 2 (full) | ci-22 |
| P4.2-m1 | a later parameter named self is the receiver too | c/probes/k6_static_accessors | _variableTypes, symbols | 2 | ci-22 |
| P4.2-m2 | the error mark of a variadic parameter is lost (facts only) | a/errors/variadic_in_event_accessor | symbols | 5 | ci-22 |
| P4.2-m3 | the annotation of a first self is resolved | r661_accessor_parameters | _errorRecoveryAnnotations, _typeAnnotations | 2 | ci-40 |
| P4.3-m1 | the mismatch is reported at the event, not at the remove accessor | a/errors/event_accessor_param_mismatch | diagnostics | 1 | ci-22 |
| P4.3-m2 | after a mismatch the delegate test is skipped | a/errors/event_accessor_param_mismatch | symbols, types | 1 | ci-22 |
| P4.3-m3 | the remove handler is resolved when add has none | r429_event_accessors_without_a_handler | diagnostics, _symbolReferences | 4 | ci-40 |
| P4.3-m4 | a generic delegate is not a delegate | a/bare_member_name_in_method_2360 | diagnostics, symbols | 7 | ci-22 |
| P4.4-m1 | the first text says type, not type parameter | r426_default_that_breaks_a_class_constraint | diagnostics | 4 | ci-40 |
| P4.4-m2 | the arm of a type constraint says type parameter | a/generics/type_parameter_default_bound_compat_1245 | diagnostics | 1 | ci-22 |
| P4.4-m3 | the struct arm gives the text of the class arm | r426_default_that_breaks_a_class_constraint | diagnostics | 4 | ci-41 |
| P4.5-m1 | self of a delegate needs no annotation | crowded/07/0784 | diagnostics | 14 (full) | ci-22 |
| P4.5-m2 | IsLateBound is copied into the parameter symbol | c/probes/members13_unannotated_nested_self | symbols | 2 | ci-22 |
| P4.5-m3 | positional-only and keyword-only are exchanged | a/interfaces/interface_kwonly_method | diagnostics, symbols, _codeGenInfo, +1 | 5 | ci-22 |
| P4.5-m4 | a delegate resolves its return type before its parameters | r159_invoke_on_every_kind_of_receiver | _symbolReferences | 6 | ci-22 |
| P4.11-m1 | the arguments of a member attribute have no owner | a/constants/attr_arg_bound_reads_run_2432 | diagnostics, _classBodySiblingReads | 5 | ci-22 |
| P4.11-m2 | the body of an event accessor has no return type of its own | variants/051/05122-1 | diagnostics, LocalBindingLedger._entries | 52 (full) | ci-22 |
| P5.1-m1 | the polarity: positive narrowings for `or` too | r182_element_narrowed_within_one_expression | diagnostics, _errorRecoveryNodes | 3 | ci-22 |
| P5.1-m2 | Unknown left: the right operand is not checked | r150_lambda_types_from_chains_and_unary_operators | _expressionTypes, _identifierSymbols, +2 | 5 | ci-22 |
| P5.1-m3 | the word: `and` for both operators | variants/001/00134-1 | diagnostics | 1 (full) | ci-22 |
| P5.1-m4 | the right operand's refusal reports at the left one | variants/001/00134-1 | diagnostics | 1 (full) | ci-22 |
| P5.2-m1 | the binary ** classified from the written types | r467_arithmetic_written_and_augmented | C#, _operatorLowerings, emitter calls, +1 | 4 | ci-40 |
| P5.2-m2 | the repeated string is taken from the wrong side | a/expressions/string_repeat_long_0001 | C#, _operatorLowerings, lowered nodes, +1 | 14 | ci-22 |
| P5.2-m3 | an int shift count gets a cast | a/class_with_init/init_augmented_store_2439 | C#, _operatorLowerings, emitter calls, +1 | 15 | ci-22 |
| P5.2-m4 | the count of a user shift operator gets the cast | limits/probes/r502_shift_counts_of_other_widths | _operatorLowerings, emitter calls, +2 | 8 | ci-40 |
| P5.3-m1 | a refused pipe target is reported inside its parentheses | r492_pipe_into_a_function_value | diagnostics | 5 | ci-40 |
| P5.3-m2 | the count text forgets that the callee is variadic | r490_pipe_into_a_call_with_a_wrong_count | diagnostics | 3 | ci-40 |
| P5.3-m3 | the argument is numbered one too high | r489_pipe_into_a_call_of_something_else | diagnostics | 8 | ci-40 |
| P5.3-m4 | the pipe route offers a did-you-mean | r799_wrong_pipe_stages | diagnostics | 3 | ci-40 |
| P5.4-m1 | the int and long rungs also run for a uint64-classified pair | r497_power_that_overflows | diagnostics, _expressionTypes | 4 | ci-40 |
| P5.4-m2 | the uint64 rung asks the left type only | r485_negative_base_and_unsigned_exponent | diagnostics, _expressionTypes | 4 | ci-40 |
| P5.4-m3 | a result type other than int and long is checked as int | r719_constant_overflow_nested | diagnostics | 1 | ci-40 |
| P5.4-m4 | the nested operand is not unwrapped | r472_constant_overflow_beside_shifts | diagnostics | 4 | ci-40 |
| P6.1-m1 | the operand is checked before the three context tests | a/expressions/question_mark_in_lambda_b5_20 | _expressionTypes, _identifierSymbols, +3 | 3 | ci-22 |
| P6.1-m2 | Refuse reports at the operand: same line and column, shorter span | a/expressions/question_mark_in_lambda_b5_20 | diagnostics | 9 | ci-22 |
| P6.1-m3 | the two arguments of IsAssignable exchanged | a/question_mark_result_error_subtype | diagnostics, emitter calls | 1 | ci-22 |
| P6.1-m4 | the code of the refusal in `finally` | a/question_mark_in_finally | diagnostics | 1 | ci-22 |
| P6.2-m1 | target and value exchanged in the steer | a/logical/and_result_augmented_store_int_1819 | diagnostics | 2 | ci-22 |
| P6.2-m2 | the reason behind a refused shape is lost | a/operators/augassign_refuse_set_list_1682 | diagnostics | 1 | ci-22 |
| P6.2-m3 | the span covers the target only | a/logical/and_result_augmented_store_int_1819 | diagnostics | 7 | ci-22 |
| P6.3-m1 | the augmented operator is spelled without its "=" | a/logical/and_result_augmented_store_int_1819 | diagnostics | 7 | ci-22 |
| P6.3-m2 | two rows of the one table exchanged | a/operators/augassign_refuse_set_list_1682 | diagnostics | 1 | ci-22 |
| P6.4-m1 | an undefined exception type is refused a second time | crowded/01/0109 | diagnostics, emitter calls | 170 (full) | ci-22 |
| P6.4-m2 | try[E] is refused in the words of except | a/optional_result/try_expression_multi_exception_error | diagnostics | 1 | ci-22 |
| P6.5-m1 | the last common ancestor for the first | a/except_tuple_binding_common_base | lowered nodes, _variableTypes, +3 | 12 | ci-22 |
| P6.5-m2 | an Unknown type takes part in the intersection | variants/114/11484-0 | _variableTypes, _expressionTypes, +3 | 10 (full) | ci-22 |
| P6.5-m3 | no intersection: the chain of the first type | a/except_tuple_binding_common_base | _variableTypes, _expressionTypes, +3 | 12 | ci-22 |
| P6.5-m4 | IsExceptionSubtype without InheritsFrom | a/augmented_power | diagnostics, CompilationUnit.Phase | 206 | ci-22 |
| P6.6-m1 | both layers of the target type go | r715_coercions_and_maybe | C#, emitter calls, _typeCoercionLowerings | 3 | ci-46 |
| P6.6-m2 | a plain access is unwrapped too | r815_ref_arguments_over_members_of_optionals | diagnostics, _errorRecoveryNodes | 3 | ci-40 |
| P6.6-m3 | the receiver of a refused member call keeps its layer | r114_ambiguous_extension_methods | diagnostics | 1 | ci-22 |
| P6.7-m1 | the second IsAssignable question dropped (the candidate as first drafted) | r717_conditional_second_question | diagnostics, CompilationUnit.Phase | 4 | ci-40 |
| P6.7-m2 | the store's operator symbol and dunder given to the branches | r471_conditional_branches_in_slots | diagnostics | 4 | ci-40 |
| P6.7-m3 | ordinal and keyword of the argument not given to the branches | r716_conditional_as_an_argument | diagnostics | 3 | ci-40 |
| P6.7-m4 | a conditional below the value takes the slot of the outer store | a/operators/comparison_chain_middle_needle_twin_refused_2648 | diagnostics, _expressionTypes | 2 | ci-22 |
| P7.1-m1 | an un-narrowed wrapper takes the payload | variants/000/00033-0 | diagnostics, LocalBindingLedger._entries | 2 (full) | ci-22 |
| P7.1-m2 | the version keeps the wrapper: no wrap fact | a/algorithms/linked_list | emitter calls, lowered nodes, +2 | 9 | ci-22 |
| P7.1-m3 | a refused store is reported at the value | a/errors/nested_block_store_refused_1768 | diagnostics | 3 | ci-22 |
| P7.1-m4 | a narrowed decimal constant takes the declared type | r817_walrus_constants_into_nullable_slots | emitter calls, lowered nodes, +2 | 2 | ci-40 |
| P7.2-m1 | an exported alias is read as a local one | r138_module_members_as_values | diagnostics, _errorRecoveryNodes, _expressionTypes | 3 | ci-22 |
| P7.2-m2 | a local alias of a constructed type is Unknown | r135_type_alias_as_a_value | diagnostics, _errorRecoveryNodes, _expressionTypes | 5 | ci-22 |
| P7.2-m3 | a local alias asks for the name written in it | r145_escaped_type_names_and_odd_aliases_as_values | diagnostics, _expressionTypes | 2 | ci-22 |
| P7.3-m1 | None has the type Unknown | a/algorithms/binary_search_tree | _expressionTypes, lowered nodes, +2 | 389 | ci-22 |
| P7.3-m2 | None has the type object \| None | a/algorithms/binary_search_tree | diagnostics, _expressionTypes, lowered nodes | 386 | ci-22 |
| P7.4-m1 | the arguments are refused from right to left | r545_two_out_names_without_a_type | diagnostics | 4 | ci-40 |
| P7.4-m2 | every inline out argument is refused, resolved or not | a/async/async_guarded_out_inline_decl | diagnostics, _errorRecoveryNodes | 14 | ci-22 |
| P7.4-m3 | only the first argument is asked | variants/003/00385-1 | diagnostics, _errorRecoveryNodes | 5 (full) | ci-22 |
| P7.5-m1 | the mark is on the bracketed node, so the read inside is cast | crowded/12/1237 | _narrowedReadLowerings | 2 (full) | ci-22 |
| P7.5-m2 | the facts at the subject are not read | a/match/match_scrutinee_isinstance_narrowed | lowered nodes, _expressionTypes, +2 | 4 | ci-22 |
| P7.5-m3 | the policy for a void subject is not applied | a/basics/emitter_type_name_compare_controls | lowered nodes, _expressionTypes, +2 | 5 | ci-22 |
| P7.5-m4 | the facts are restored when the helper returns, before the arms | r754_subject_of_a_match_in_brackets | diagnostics, emitter calls | 2 | ci-41 |
| P8.1-m1 | the targets after a star are counted from the front | limits/probes/r541_star_targets_over_arrays_and_short_tuples | _variableTypes, _expressionTypes, +2 | 10 | ci-40 |
| P8.1-m2 | the starred leaf asks for a value node: with no value left for it the index is -1 | r541_star_targets_over_arrays_and_short_tuples | diagnostics, failures | 4 | ci-41 |
| P8.1-m3 | the value node of a target after the star is counted from the front, its type is not | limits/probes/r541_star_targets_over_arrays_and_short_tuples | LocalBindingLedger._entries, Scope._symbols, +2 | 8 | ci-41 |
| P8.1-m4 | every unpacked name is recorded as a rebinding | a/assignment/assignment_parenthesized_target_routes | C#, _targetBindings, emitter calls | 89 | ci-22 |
| P8.2-m1 | the hints of the empty list and the empty set are exchanged | r206_module_function_in_another_case | diagnostics | 6 | ci-22 |
| P8.2-m2 | a set literal takes the element type of an expected list, and the reverse | r202_arguments_of_a_library_extension_method | diagnostics, _expressionTypes | 1 | ci-22 |
| P8.2-m3 | a set literal gets the definition of list | a/augassign_alias_mutates | _expressionTypes, types, +3 | 97 | ci-22 |
| P8.2-m4 | the steers of a list and a set are exchanged | r206_module_function_in_another_case | diagnostics | 3 | ci-22 |
| P8.3-m1 | a set comprehension reads the element type of an expected list | a/comprehensions/comprehension_contextual_element_type_1671 | diagnostics, emitter calls | 1 | ci-22 |
| P8.3-m2 | a spread element of a comprehension ignores the slot | variants/004/00447-0 | _expressionTypes, types, +2 | 11 (full) | ci-22 |
| P8.3-m3 | the nouns of the two comprehensions are exchanged | variants/006/00682-0 | diagnostics | 7 (full) | ci-22 |
| P8.3-m4 | a set comprehension does not leave its scope | a/async/async_comprehension_nested_set | Scope.Name, Scope._symbols, +2 | 21 | ci-22 |
| P8.4-m1 | the name of the expected collection is not compared | r202_arguments_of_a_library_extension_method | diagnostics, _expressionTypes | 1 | ci-22 |
| P8.4-m2 | the values of a dict are checked against the type of its keys | a/type_system/coalesce_assign_payload_forms_1767 | emitter calls, lowered nodes, +2 | 3 | ci-22 |
| P8.4-m3 | the slot of a dict's values is read for the check and not for the join | a/collections/collection_literal_mixed_types | emitter calls, lowered nodes, +2 | 7 | ci-22 |
| P8.5-m1 | a slice of `str \| None` keeps the type of the object | a/optionals/loose_index_slice_1792 | lowered nodes, _expressionTypes | 1 | ci-22 |
| P8.5-m2 | a slice of an array keeps the type array | a/arrays/clr_array_slice_1256 | diagnostics, lowered nodes, _expressionTypes, +1 | 6 | ci-22 |
| P8.5-m3 | a slice of an ndarray is lowered as one of a list | a/projects/tests.spyproj | C#, emitter calls, _sliceLowerings | 5 | ci-22 |
| P8.5-m4 | the element type of an array slice is read from the object, not its payload (`array[int] \| None`) | r752_slices_by_receiver | diagnostics, emitter calls, failures | 2 | ci-40 |
| P8.6-m1 | the refusal of an Optional says indexing | a/optionals/strict_slice_refused_1792 | diagnostics | 1 | ci-22 |
| P8.6-m2 | a negative stop is accepted | r538_slices_of_tuples | diagnostics, _expressionTypes, _sliceLowerings | 4 | ci-40 |
| P8.6-m3 | one constant bound is enough | a/slicing/slice_refuse_tuple_1609 | diagnostics, emitter calls | 7 | ci-22 |
| P8.6-m4 | a refused tuple slice goes on and gets a narrower type | a/tuple_slice_negative_1609 | diagnostics, CompilationUnit.Phase | 2 | ci-22 |
| P8.7-m1 | the receiver of __getitem__ is asked of the object, not of its payload (`T \| None`) | r752_slices_by_receiver | diagnostics, emitter calls | 2 | ci-41 |
| P8.7-m2 | any user type is taken for the parameter `slice` | r753_slices_refused | diagnostics, _expressionTypes | 2 | ci-41 |
| P8.7-m3 | a struct without __format__ is not refused | a/builtins/instance_str_fallback_2006 | C#, emitter calls, _interpolationLowerings | 1 | ci-22 |
| P8.7-m4 | a user slice has the type of the object, not of __getitem__ | a/slice_user_getitem_1610 | lowered nodes, _expressionTypes | 3 | ci-22 |
| P8.8-m2 | a named tuple loses its names | a/named_tuples/basic | lowered nodes, _expressionTypes, +1 | 13 | ci-22 |
| P8.8-m3 | a slot that holds a type parameter is lent to the literal | r236_open_parameter_shapes_of_a_constructor | diagnostics, _variableTypes | 1 | ci-22 |
| P8.8-m4 | an admitted tuple keeps the types it produced, not those of its slot | a/collections/literal_best_common_type_1796 | diagnostics, _expressionTypes, types | 12 | ci-22 |
| P8.9-m1 | the source keeps Unknown as its type | limits/probes/r513_builtin_names_the_module_declares_later | _expressionTypes | 12 | ci-41 |
| P8.9-m2 | a refused class name is iterated | r135_type_alias_as_a_value | diagnostics, _expressionTypes | 1 | ci-22 |
| P8.9-m3 | the arm for a refused enum name is gone | limits/probes/r513_builtin_names_the_module_declares_later | _variableTypes, _errorRecoveryNodes, +2 | 12 | ci-46 |
| P8.10-m1 | a target has no recorded type | a/Formatting/backslash_continuation | _expressionTypes, lowered nodes, +2 | 1967 | ci-22 |
| P8.10-m2 | an Unknown target is not marked | a/async/async_for_outside_async_error | _errorRecoveryNodes | 171 | ci-22 |
| P9.1-m1 | list arm asks IsAssignable instead of IsVarianceConvertible: list[int] += list[int8] is accepted (16:5 lost) | r600_right_side_of_a_list_mutation | diagnostics, _iterableProjections | 4 | ci-46 |
| P9.1-m2 | pairs arm compares the value with the key slot: right pairs are refused (25:5, 26:5) | a/operators/augassign_collection_rhs_1682 | diagnostics, emitter calls | 1 | ci-22 |
| P9.1-m3 | list arm records the projection before the element checks: a refused tuple gets SPY0220 per element (18:11, 19:11) | variants/077/07773-1 | _iterableProjections | 1 (full) | ci-22 |
| P9.1-m4 | list arm records the projection without its slot: C# builds Pup[] in place of Dog[] | r728_right_side_of_a_collection_mutation_accepted | C#, emitter calls, _iterableProjections | 2 | ci-46 |
| P9.2-m1 | x: auto = None is refused at the value | a/basics/untyped_none_binding_auto_refused_1516 | diagnostics | 1 | ci-22 |
| P9.2-m2 | a member target of a starred store is called rest | r388_starred_target_with_a_declared_element_type | diagnostics | 4 | ci-46 |
| P9.2-m3 | a parenthesised None is read as None | r575_fresh_names_from_nothing | diagnostics | 4 | ci-46 |
| P9.3-m1 | a const of a function can be reassigned | limits/const_ref_escaped_shadow_refused | diagnostics, symbols, _codeGenInfo | 39 | ci-50 |
| P9.3-m2 | a name in backticks is not known as such | limits/basics/backtick_escaped_binding_forms | symbols, _expressionTypes, +2 | 26 | ci-50 |
| P9.3-m3 | a declaration stands at its name | limits/async/async_with_outside_async_error | Scope._symbols, _variableTypes, +3 | 204 | ci-50 |
| P9.4-m1 | a redeclared constant is called reassigned | a/module_property_then_variable_2360 | diagnostics | 1 | ci-22 |
| P9.4-m2 | a tuple target loses its suffix | r401_two_reports_of_neighbouring_store_rules | diagnostics | 5 | ci-46 |
| P9.4-m3 | a plain variable cannot be redeclared | a/expressions/tuple_unpacking_nested_0064 | diagnostics, emitter calls | 11 | ci-22 |
| P9.4-m4 | the walrus is refused at its value | r401_two_reports_of_neighbouring_store_rules | diagnostics | 7 | ci-46 |
| P10.1-m1 | the else of a while is checked as a block (depth raised): other text of SPY0292 at 11:13 | r602_scopes_and_depth_after_each_block | diagnostics | 3 | ci-41 |
| P10.1-m2 | the depth is not lowered: self.__init__ after an if is "inside control flow" (21:9) | r250_chaining_initializer_calls_that_conflict_or_repeat | diagnostics, emitter calls | 2 | ci-22 |
| P10.1-m3 | elif checks the then body: SPY0200 at 37:15 lost | a/algorithms/binary_search | _expressionTypes, lowered nodes, +3 | 67 | ci-22 |
| P10.1-m4 | the scope is not left: a name bound in finally is found after it (SPY0200 at 44:12 lost) | a/Formatting/backslash_continuation | Scope.Name, Scope._symbols, +2 | 1122 | ci-22 |
| P10.2-m1 | the else of a while keeps the loop flag of its host: a new SPY0702 at 15:17 | crowded/32/3229 | diagnostics | 1 (full) | ci-22 |
| P10.2-m2 | the yield guard is gone: a new SPY0702 at 30:9 | r20_generator_property_and_observer_shapes | diagnostics | 3 | ci-22 |
| P10.2-m3 | else walked before elif: the reports at 9:17 and 11:17 change places | crowded/06/0687 | diagnostics | 4 (full) | ci-22 |
| P10.2-m4 | a return in the arm of `return`: the statements after it are not walked (22:13 lost) | crowded/00/0004 | diagnostics | 18 (full) | ci-22 |
| P10.3-m1 | a tuple as target of a with counts as a rebinding: line 101 loses GetItemUnchecked in C# | r726_loop_variable_rebound_in_its_body | C#, emitter calls, lowered nodes, +1 | 1 | ci-44 |
| P10.3-m2 | an augmented assignment is no rebinding: line 102 gains GetItemUnchecked and another value | r597_range_loops_whose_variable_is_stored_again | C#, _indexAccessLowerings, emitter calls, +1 | 2 | ci-44 |
| P10.3-m3 | a walrus is no rebinding: line 108 gains GetItemUnchecked and another value. Line 103, a read after the walrus in the same pass, does NOT show it | r726_loop_variable_rebound_in_its_body | C#, emitter calls, lowered nodes, +1 | 1 | ci-44 |
| P10.3-m4 | the walk stops at a nested def: line 104 gains GetItemUnchecked and another value | r597_range_loops_whose_variable_is_stored_again | C#, _indexAccessLowerings, emitter calls, +1 | 2 | ci-44 |
| P10.3-m5 | the answer is that of the last node visited, not of any | r597_range_loops_whose_variable_is_stored_again | C#, _indexAccessLowerings, emitter calls, +1 | 3 | ci-44 |
| P10.6-m1 | a guard is refused with SPY0220 | crowded/00/0013 | diagnostics | 77 (full) | ci-22 |
| P10.6-m2 | an undefined test is refused a second time | a/cast_qualified_open_generic_1411 | diagnostics, emitter calls | 14 | ci-22 |
| P10.6-m3 | elif is refused at the test of if | crowded/01/0165 | diagnostics | 40 (full) | ci-22 |
| P10.7-m1 | a void __enter__ binds void, not the manager: other report at 28:9 (SPY0229 for SPY0220) | variants/083/08348-1 | diagnostics, _expressionTypes | 1 (full) | ci-22 |
| P10.7-m2 | the CLR test of a builtin runs for async too: `async with open()` accepted (21:16 lost) | r614_with_on_types_that_are_no_managers | diagnostics, _contextManagerLowerings | 4 | ci-40 |
| P10.7-m3 | a sync with unwraps the task of its __enter__: type text at 30:9 | r568_context_managers_with_every_exit | diagnostics, _variableTypes, _expressionTypes, +1 | 4 | ci-40 |
| P10.7-m4 | __exit__ with 3 parameters in place of 4 gives the suppressing shape: C# and the printed lines | a/context_managers/context_manager_exit_3arg_invalid_types | C#, _contextManagerLowerings, emitter calls, +1 | 31 | ci-22 |
| P10.8-m1 | an inherited interface does not count | limits/probes/r613_with_on_net_interfaces | diagnostics, _contextManagerLowerings | 15 | ci-40 |
| P10.8-m2 | a CLR class that implements IDisposable does not count | a/control_flow/try_else_with_return | diagnostics, _contextManagerLowerings | 55 | ci-22 |
| P11.1-m1 | the field of Err is named value | a/match/result_expr_trailing_wildcard_d5 | diagnostics, symbols, emitter calls | 19 | ci-22 |
| P11.1-m2 | the field of Err has the type of Ok | a/match/result_expr_trailing_wildcard_d5 | symbols, types, +3 | 19 | ci-22 |
| P11.1-m3 | the cases are not linked to their union | a/match/match_fstring_pattern_variable_rename | symbols, lowered nodes, +3 | 40 | ci-22 |
| P11.1-m4 | Result has one type parameter | a/match/result_expr_trailing_wildcard_d5 | _variableTypes, _expressionTypes, +3 | 19 | ci-22 |
| P11.2-m1 | every head of a union case records the type of its pattern, so an `as` binds the case | a/builtins/non_constructible_non_value | diagnostics, _patternTypes | 72 | ci-22 |
| P11.2-m2 | a union itself is asked for positional deconstruction | r742_heads_of_patterns | diagnostics | 1 | ci-40 |
| P11.2-m3 | the positional pattern is called a property pattern | crowded/00/0083 | diagnostics | 235 (full) | ci-22 |
| P11.2-m4 | the head is not recorded as a reference to the case (hover, code) | a/builtins/non_constructible_non_value | _symbolReferences, _typeAnnotations, +1 | 73 | ci-22 |
| P11.3-m1 | None unpacked into a nullable slot keeps the type void | a/basics/tuple_unpack_none_declared_slot_1812 | diagnostics, lowered nodes, _expressionTypes, +1 | 5 | ci-22 |
| P11.3-m2 | the flat arms go on with the slot in place of void | a/basics/tuple_unpack_none_declared_slot_1812 | lowered nodes, _variableTypes, +3 | 3 | ci-22 |
| P11.3-m3 | the elements beside a star go on with void | a/basics/tuple_unpack_none_declared_slot_1812 | diagnostics, emitter calls, lowered nodes | 3 | ci-22 |
| P11.3-m4 | a member target does not lend its slot to the value | a/tuple_unpacking/some_element | diagnostics, emitter calls | 1 | ci-22 |
| P11.5-m1 | the walk over modules goes on past a segment that is no module | r748_pattern_through_a_constant | diagnostics, emitter calls | 2 | ci-41 |
| P11.5-m2 | a member of a nullable enum is refused | r584_members_that_a_pattern_names_wrongly | diagnostics | 3 | ci-41 |
| P11.5-m3 | the walk over modules never goes down | r591_patterns_behind_modules | diagnostics, _patternMemberAccessResolutions | 2 | ci-41 |
| P11.5-m4 | a path that goes on after a union case is taken for the case | r584_members_that_a_pattern_names_wrongly | diagnostics, _patternUnionCases | 4 | ci-46 |
| P12.1-m1 | the condition is always read as on its true branch | r182_element_narrowed_within_one_expression | diagnostics, _errorRecoveryNodes | 4 | ci-22 |
| P12.1-m2 | the first type fact of a key wins instead of the last | r625_else_arm_of_an_or_of_none_tests | diagnostics, _expressionTypes, _narrowedExpressionTypes | 6 | ci-40 |
| P12.1-m3 | a type that does not resolve removes the narrowing of its key | r833_narrowing_by_an_open_generic_type_test | diagnostics, _errorRecoveryNodes | 2 | ci-40 |
| P12.1-m4 | an `and` narrows on its false branch too (NarrowingFlowAnalysis.cs, the shared recogniser) | a/algorithms/linked_list | emitter calls, lowered nodes, +2 | 1 | ci-22 |
| P12.2-m1 | the delegate return check is turned round | variants/117/11795-1 | diagnostics, emitter calls | 1 (full) | ci-22 |
| P12.2-m2 | a "no" of the variance walk falls through to the CLR fallback | a/errors/tuple_element_collection_mistyped_1701 | diagnostics, emitter calls | 3 | ci-22 |
| P12.2-m3 | a function parameter is accepted in one direction only | variants/106/10623-0 | diagnostics, emitter calls | 2 (full) | ci-22 |
| P12.2-m4 | the supertype match compares the symbol instead of the declaration names | a/generic_variance/variance_invariant_rejection_user_types_0001 | diagnostics, emitter calls | 1 | ci-22 |
| P12.3-m1 | __len__ is asked before __bool__ | a/interfaces/inherited_dunder_protocols_1808 | C#, emitter calls, _truthinessLowerings | 1 | ci-22 |
| P12.3-m2 | an undefined test is refused a second time | a/cast_qualified_open_generic_1411 | diagnostics, _truthinessLowerings | 22 | ci-22 |
| P12.3-m3 | a sized CLR type is not truth-testable | a/control_flow/while_comprehension_test_1724 | diagnostics, emitter calls | 9 | ci-22 |
| P12.4-m1 | a wrapped spelling (ValueError?) is recorded as a type test | a/type_system/as_cast_nullable_target | diagnostics, _typeTestTypes | 2 | ci-22 |
| P12.4-m2 | the shadowed bare spelling is not passed on | a/scoping/class_pattern_past_nested_type_2812 | C#, emitter calls, _typeTestTypes, +1 | 2 | ci-22 |
| P12.4-m3 | the array arm ignores a backtick-escaped name | r838_type_test_against_an_escaped_class_named_list | C#, emitter calls, _typeTestTypes | 2 | ci-40 |
| P12.4-m4 | a wrapped spelling returns before its name is resolved | variants/114/11415-0 | _symbolReferences, _typeAnnotations, +2 | 2 (full) | ci-22 |
| P13.1-m1 | every index is classified against the first slot | a/basics/tuple_parameterized_construction | diagnostics, emitter calls | 67 | ci-22 |
| P13.1-m2 | every index is converted to the first slot | r787_tuple_items_converted_to_their_slots | emitter calls, _conditionalBranchNarrowing, +2 | 2 | ci-41 |
| P13.1-m3 | a refused element is reported by the store again | a/errors/element_store_reports_seam_1759 | diagnostics, _expressionTypes | 8 | ci-22 |
| P13.2-m1 | an event is searched on the owner only, not in its bases | a/events/event_virtual_override_0001 | diagnostics, emitter calls | 2 | ci-22 |
| P13.2-m2 | `self` outside a class answers null instead of being looked up | r840_wrong_event_stores | diagnostics, _errorRecoveryNodes | 4 | ci-40 |
| P13.2-m3 | the owner is looked up in the innermost scope only | a/events/event_static_0001 | emitter calls, lowered nodes, +2 | 1 | ci-22 |
| P13.3-m1 | a spread target loses its own refusal text | a/assignment/assignment_parenthesized_star_target | diagnostics | 2 | ci-22 |
| P13.3-m2 | a bad element of a tuple target is reported at the tuple | a/assignment/assignment_parenthesized_star_target | diagnostics | 3 | ci-22 |
| P13.3-m3 | the count of recovery marks stays at 1, so a later Unknown is not marked in turn | a/async/async_guarded_narrowed_uses | _errorRecoveryNodes | 114 | ci-22 |
| P13.4-m1 | the refusal is reported at the declaring positions instead of the others | a/errors/alias_redeclared_in_def_2360 | diagnostics, CompilationUnit.Phase | 2 | ci-22 |
| P13.4-m2 | an alias declared elsewhere is taken for this one | a/errors/alias_redeclared_in_def_2360 | Scope.Id, Scope.Name, +3 | 2 | ci-22 |
| P13.4-m3 | the target of a registered alias is not judged later | a/basics/backtick_type_alias | Scope.Id, Scope.Name, +3 | 79 | ci-22 |
| P13.4-m4 | a repeated alias gets the code of an invalid alias | a/errors/alias_redeclared_in_def_2360 | diagnostics | 1 | ci-22 |
| P13.5-m1 | the field walk starts at the class instead of its base | r844_super_reads_of_fields_and_missing_members | diagnostics | 1 | ci-40 |
| P13.5-m2 | a CLR base does not defer to its constructor set | a/decorators/bracket_attr_custom_class | diagnostics, lowered nodes, _expressionTypes, +1 | 9 | ci-22 |
| P13.5-m3 | one constructor counts as an overload set | crowded/30/3036 | _expressionTypes, types | 4 (full) | ci-22 |
| P13.5-m4 | a dunder override may no longer call another dunder | variants/080/08094-1 | diagnostics | 1 (full) | ci-22 |
| P13.8-m1 | the nested wrapper test loses its three names | r635_linq_results_of_collections | _variableTypes, _expressionTypes, +3 | 6 | ci-40 |
| P13.8-m2 | a nested dict is not a wrapper | r635_linq_results_of_collections | _variableTypes, _expressionTypes, +3 | 4 | ci-40 |
| P13.8-m3 | the wrapper itself counts as foreign and is copied | a/bytes_methods | C#, emitter calls, _sequenceMaterializations | 22 | ci-22 |
| P13.8-m4 | a CLR dictionary slot is not materialized | a/interop/clr_idictionary_store_1866_annotated_slot | C#, emitter calls, _sequenceMaterializations, +1 | 7 | ci-22 |
| P14.1-m1 | the store scope is made after the expectation is set, so the expectation leaks | a/projects/tests.spyproj | diagnostics, _expressionTypes | 9 | ci-22 |
| P14.1-m2 | ClearExpectation clears the store context too | r851_annotated_lambdas_behind_a_wrapping_call | diagnostics | 2 | ci-40 |
| P14.1-m3 | a store context is put back only over null | a/errors/conditional_mistyped_branch_span_1743 | diagnostics, _expressionTypes | 12 | ci-22 |
| P14.1-m4 | the declaration scope is made after the clearing, so the store in flight loses its expectation | r765_try_over_a_constant_of_a_later_class | diagnostics, emitter calls | 2 | ci-41 |
| P14.2-m1 | a tuple element loses its own text | a/errors/tuple_element_collection_mistyped_1701 | diagnostics | 1 | ci-22 |
| P14.2-m2 | the steer takes an Optional left operand for a plain one | r854_and_or_under_a_typed_slot | diagnostics | 2 | ci-40 |
| P14.2-m3 | the steers of `and` and `or` are exchanged | a/logical/or_result_nonnullable_conditional_1819 | diagnostics | 1 | ci-22 |
| P14.2-m4 | the argument suffix goes to the other positions | variants/006/00681-1 | diagnostics | 1 (full) | ci-22 |
| P14.4-m1 | the measured keyword types are not read | r210_argument_that_every_overload_refuses | diagnostics | 4 | ci-22 |
| P14.4-m2 | a positional argument is refused in the words of a keyword | r132_overloaded_calls_with_spreads_and_variadics | diagnostics | 14 | ci-22 |
| P14.4-m3 | an argument without a type counts as reported | r110_formals_without_a_sharpy_name | diagnostics | 3 | ci-22 |
| P14.5-m1 | a bound method keeps the open T | a/projects/tests.spyproj | lowered nodes, _expressionTypes, +2 | 18 | ci-22 |
| P14.5-m2 | a method that returns object is typed | r790_methods_of_object_collections_without_a_call | diagnostics, _variableTypes | 2 | ci-40 |
| P14.5-m3 | an overloaded method is typed by its first overload | a/projects/tests.spyproj | lowered nodes, _expressionTypes, +1 | 7 | ci-22 |
| P14.5-m4 | the bridge of a generic interface loses its arguments | a/self_type/self_interface_generic_declaring_1342 | C#, emitter calls, _codeGenInfo, +1 | 1 | ci-22 |
| P14.6-m1 | the bound of the positional loop forgets the leading self (index out of range) | r151_lambda_types_from_called_methods | diagnostics, failures | 1 | ci-22 |
| P14.6-m2 | the parameter read forgets the leading self | r151_lambda_types_from_called_methods | diagnostics, _variableTypes | 2 | ci-22 |
| P14.6-m3 | the expected types of a CLR refusal are repeated | r110_formals_without_a_sharpy_name | diagnostics | 2 | ci-22 |
| P14.6-m4 | an unbound T is recorded as the type of a call | r149_deferred_selection_with_open_signatures | diagnostics, _expressionTypes, _errorRecoveryNodes | 3 | ci-22 |
| PX.1-m1 | the target of a comprehension loses its escape | a/basics/backtick_escaped_binding_forms | C#, symbols, emitter calls, +1 | 6 | ci-22 |
| PX.1-m2 | a flat tuple target gains the escape (a repair of a base defect, so a difference) | a/basics/backtick_local_declaration_spaces | C#, symbols, emitter calls, +1 | 8 | ci-22 |
| PX.1-m3 | the captured name has no line, so the note of a read after the match has none | a/algorithms/strategy_pattern | _identifierSymbols, _symbolReferences, +3 | 495 | ci-22 |
| PX.6-m1 | `//` spelled `/` | r45_operators_on_type_parameters | diagnostics | 4 | ci-22 |
| PX.6-m2 | `not in` spelled `in` | a/in_needle_not_in_mismatch | diagnostics | 1 | ci-22 |
| PX.6-m3 | the row of `or` missing | lsp/basics/bool_variables_0003 | diagnostics, lsp DocumentFormattingParams, lsp DocumentRangeFormattingParams | 9 (full) | ci-22 |
| W1-m1 | a forward reference is reported at the default, not at the name | r674_type_parameter_defaults_that_break_constraints | diagnostics | 1 | ci-46 |
| W1-m2 | the mismatch of handlers is reported at the event | a/errors/event_accessor_param_mismatch | diagnostics | 1 | ci-22 |
| W1-m3 | a bare assignment in a dataclass is reported at its name | a/errors/dataclass_no_type | diagnostics | 1 | ci-22 |
| W2-m1 | SPY0290 stands at the receiver | r161_member_through_an_alias_of_object | diagnostics | 4 | ci-22 |
| W2-m2 | a row without a common type is reported at its first operand | a/builtins/iterable_acceptance_scope | diagnostics | 8 | ci-22 |
| W2-m3 | a property is reported at its first half | r707_properties_without_an_initializer | diagnostics | 1 | ci-46 |
| W2-m4 | continue is reported with the code of break | r598_return_in_an_except_star_handler | diagnostics | 7 | ci-46 |
| W3-m1 | the negative shift count reports at the shift, not at the count | a/expressions/shift_negative_constant_count | diagnostics | 1 | ci-22 |
| W3-m2 | a void comparison operand always reports at the left operand | a/errors/void_call_comparison | diagnostics | 1 | ci-22 |
| W3-m3 | `maybe` reports at its operand | a/errors/invalid_maybe_expression | diagnostics | 2 | ci-22 |
| W3-m4 | an impossible coercion reports at the target type | a/errors/invalid_cast | diagnostics | 2 | ci-22 |
| W4-m1 | the handler type is reported at the assignment: 9:9 for 9:25 | a/events/event_handler_type_mismatch_error_0001 | diagnostics | 1 | ci-22 |
| W4-m2 | `yield from 5` is reported at the statement: 36:5 for 36:16 | crowded/00/0003 | diagnostics | 140 (full) | ci-22 |
| W4-m3 | `with 5` is reported at the statement: 20:5 for 20:10 | a/async/async_with_outside_async_error | diagnostics | 5 | ci-22 |
| W4-m4 | `X ??= 3` on a constant is reported at the target: line and column equal, only the span differs (the carets of the rendered error) | r561_coalesce_store_to_a_constant | diagnostics | 4 | ci-46 |
| W5-m1 | the refusal of an out argument points at the modifier | limits/probes/r526_modified_operands_by_what_they_resolve_to | diagnostics | 13 | ci-50 |
| W5-m2 | the report of an arm points at the match | r523_match_expression_arms_that_widen | diagnostics | 6 | ci-50 |
| W5-m3 | the undefined name loses the data of its suggestion | limits/errors/did_you_mean_function | diagnostics | 195 | ci-50 |
| W5-m4 | the report of a field points at the pattern | limits/pattern_matching/match_property_unknown_field_0001 | diagnostics | 10 | ci-50 |
| W5-m5 | the report of a comprehension target points at the clause | r750_places_of_reports | diagnostics | 1 | ci-50 |
| W6-m1 | a parent field read through super() is reported at the super() node (span only) | shapes/name-enums-super/edited | diagnostics | 7 (full) | ci-22 |
| W6-m2 | a wrong dict key gets another code | a/collections/dict_key_refuse_bool_1620 | diagnostics | 5 | ci-22 |
| W6-m3 | super() in a regular method is reported at the member access (span only) | r217_property_called_like_a_method | diagnostics, _errorRecoveryNodes | 2 | ci-22 |
| S2-G1.1 | the look-up of a field on the ancestor is gone | shapes/name-enums-field-nested/edited | diagnostics, CompilationUnit.Phase | 4 | ci-41 |
| S2-G4.3 | the loop over a cached variadic function type has no exit | shapes/path-v5-call/edited | diagnostics, failures | 7 | ci-41 |
| S2-G4.4 | the count of optional parameters may be negative: "2 to 1" | shapes/path-oneg-call/edited | diagnostics | 7 | ci-41 |

## Stack depth (D10)

A claim of three measuring runs, base `93e125e19`, tip d8bf2a677. The first two covered the 92 trial commits and P11.8, which was dropped after them; the third measured only what dropping it and sparing `CheckPattern` in W5 moves. The second run repeated what the change of the stack after the first one touches; for a commit whose tree is the same, and for a row that no changed frame can move, the figures are those of the first. Each commit was also measured against its own parent. The stack of the compiling thread is painted first and the deepest changed word read afterwards, for 305 kinds of nesting, in Debug and in optimised Release (`DOTNET_TieredCompilation=0`), and for base and tip in tier-0 Release. Frame sizes come from the JIT listing of every method of the compiler, with the saved registers and the return address. A method is recursive when the call graph of the IL has a cycle through it.

Noise: the search with the real CLI stops within 0.5 %. A depth inferred from the bytes per level repeats to 1 % in Debug and 1.5 % in optimised Release for most kinds; `x not`, `**` chains, generic overloaded method chains, nested `isinstance` tuples, dotted union patterns and lambdas around a def move more in single runs and come back.

**No kind, repeated in itself, overflows earlier at the tip, in Debug, in tier-0 Release or in optimised Release.** Kinds inside one another were measured only within a range loop. The verification found one mixed shape that does: a long member chain inside hundreds of nested `try`, since `CheckTry` takes 64 bytes more and a member chain costs the parser no depth. CLI, 2 MB, optimised Release without tiering, links accepted inside 900 `try`/`finally` 1646 -> 1552 (-5.7 %), inside 100 2175 -> 2171, inside 20 2228 -> 2233, in no block 2244 = 2244. With the default tiering and in Debug the parser overflows on 900 nested `try` alone, base and tip. The patterns that go through `CheckPattern` are the closest case, measured with the CLI, a third time, after the last change of the stack:

| Nesting, optimised Release, 2 MB stack, CLI | Base | PX.1 | W5 | Tip |
|---|---|---|---|---|
| chain of and-patterns | 2830 | 2896 | 2885 | 2896 |
| chain of `as` in a pattern | 3027 | 3093 | 3104 | 3104 |
| and-pattern in an and-pattern | 2863 | 2929 | 2929 | 2940 |
| or-pattern in an or-pattern | 2743 | 2798 | 2808 | 2808 |
| class pattern; union case | 2426; 2404 | | | 2623; 2546 |
| list pattern; tuple pattern | 1895; 1928 | | | 1895; 1928 |

- `CheckPattern` takes 608 bytes at the base and at P11.5 042f8c4cc, 592 at PX.1 35383b138, at W5 c2d66d91f and at the tip. With P11.8 and a W5 that converted its reports it was 640, and those patterns lost 4 %: P11.8 was dropped and W5 leaves the method alone.
- P9.3 7c0bbbd0f no longer lowers a depth: nested `with` 3177 = 3177 around it and 3187 = 3187 base and tip, the same with dunder methods, 3177 = 3177 with a .NET manager. Without `NoInlining` on `NewVariable` it was 2962: the JIT inlined its arguments into `CheckWith`.
- P10.3 f13484c7a: the walk over the body of a `for` over a non-negative `range` has one frame more per level, 48 bytes in Debug and 32 in optimised Release. The checker takes several times as much over the same body, so no depth is lost. Measured with 295 kinds of nesting put inside such a loop, against its parent: Debug within 0.6 %, optimised Release within 1.7 %, which is the noise. CLI, 2 MB, optimised Release: a long expression in such a loop 2699 -> 3520 at the tip, nested blocks 2546 = 2546, nested range loops 3027 = 3027.
- By default the CLI starts in tier 0, where none of the 305 kinds loses depth. The same search with the default tiering gives `with` 907 -> 911 at 2 MB. For and-patterns it decides nothing: the depth depends on when the JIT swaps in the optimised method.
- P11.6 and P11.7 were dropped as well. P11.6 allocated an iterator of 80 bytes per node for each and-pattern above it, +62,400 bytes for a chain of 40. P11.7 made `CheckPattern` 656 bytes in optimised Release, and-patterns 2819 -> 2644.

The largest depth accepted by the CLI, Debug, 8 MB main thread:

| Nesting | Base -> tip | | Nesting | Base -> tip |
|---|---|---|---|---|
| chain of fields `a.n.n`, of `?.` fields | 1305 -> 1360 | | chain of `+` | 3126 -> 3845 |
| chain of properties | 1305 -> 1356 | | chain of `??` | 3126 -> 3845 |
| chain of method calls, of `str` methods | 705 -> 735 | | chain of slices | 3126 -> 4092 |
| curried calls `f(1)(2)` | 354 -> 368 | | chain of `and`, of `or` | 2623 -> 3038 |
| index, then method | 1706 -> 1792 | | chain of and-patterns | 2081 -> 2623 |
| pipe `x \|> f \|> g` | 1851 -> 2491 | | nested type annotations | 1775 = 1775 |
| pipe into calls | 1846 -> 2491 | | nested function types | 1749 = 1749 |
| store to a member of a chain | 1305 -> 1360 | | chain of type aliases | 2885 = 2885 |

Debug, 2 MB, nested blocks. The parser is the deepest phase for most, and their figures agree within the noise:

| Nesting | Base -> tip | | Nesting | Base -> tip |
|---|---|---|---|---|
| nested `def` | 617 -> 700 | | `if`, `else` | 691 = 691 |
| nested `def`, generic | 614 -> 702 | | `while` | 801 -> 799 |
| `with` | 657 -> 779 | | `for` | 792 -> 794 |
| `for` over a range with an expression | 762 -> 938 | | `try`/`except`, `finally` | 472 -> 470 |
| `defer` | 816 -> 819 | | `match` | 693 -> 691 |
| class in class | 801 = 801 | | struct in struct | 810 -> 806 |

Inferred for all 288 kinds that have a slope in Debug: 75 gain more than 1 %, 213 stay within 1 %, none loses.

Checker bytes per level, Debug:

| Nesting | Base | Tip | | Nesting | Base | Tip |
|---|---|---|---|---|---|---|
| field chain | 6,368 | 6,128 | | `if` | 2,048 | 1,408 |
| method chain | 11,744 | 11,280 | | `for` | 2,560 | 1,760 |
| nested calls | 6,957 | 6,720 | | `with` | 3,088 | 2,368 |
| curried calls | 23,488 | 22,560 | | `try` | 2,864 | 2,048 |
| pipe | 4,496 | 3,328 | | `match` | 1,984 | 1,362 |
| chain of `+` | 2,656 | 2,160 | | nested `def` | 3,253 | 2,457 |
| chain of slices | 2,656 | 2,032 | | class in class | 1,664 | 1,184 |
| walrus | 3,920 | 3,200 | | chain of and-patterns | 4,000 | 3,168 |
| dict literal | 2,119 | 1,984 | | list literal | 1,952 | 2,032 |

The list literal is the only kind that takes more per level in Debug (P8.2 21ca4c3a6: +336, of which 80 remain). The parser needs far more there and refuses expressions nested deeper than 120 (SPY0119), so no depth is lost.

Release, fully optimised, checker bytes per level: field chain 912 = 912, method chain 1,872 -> 1,875 (noise), curried calls 3,744 = 3,744, chain of `+` 752 -> 578, chain of `and` 944 -> 752, `with` 624 -> 627 (noise). Patterns take 16 bytes less per level than at the base (inferred from the frame). Larger, but below the parser, so that no depth is lost: `try`, with `finally` or `else`, 608 -> 704, `except` 608 -> 640 and `while` 257 -> 288 (P10.1 99ca7cf6e), list literal 304 -> 352 (P8.2 21ca4c3a6), class in class 256 -> 272 (P3.7 835987ab4).

Frames of recursive methods that are larger at the tip or new, bytes, base -> tip; "=" is unchanged:

| Method | Debug | Optimised Release |
|---|---|---|
| `CheckWith` | 1,648 -> 1,472 | 432 -> 464 (P9.3) |
| `CheckTry` | 1,424 -> 1,056 | 416 -> 480 (P10.1, P9.3) |
| `CheckModifiedArgument` | 1,504 -> 1,344 | 224 -> 272 (P9.3) |
| `CheckVariableDeclaration` | 1,728 -> 1,376 | 512 -> 528 (P9.2) |
| `TryResolveClassBodySiblingRead` | 736 -> 656 | 224 -> 256 (P2.1) |
| `BindUnpackingLeaf` | = | 128 -> 144 (P8.1) |
| `CheckDictLiteral` | 880 -> 976 (P8.4) | 224 -> 208 |
| `CheckTruthinessTest` | 240 -> 288 (P12.3) | 128 -> 112 |
| `CheckUnpackingTargets` | 896 -> 928 (P8.1) | = |
| `CloseGenericCall` | 224 -> 240 (P14.6) | = |
| `CheckListOrSetLiteral`, for two methods | 720 -> 1,024 (P8.2) | 160 -> 208 |
| `CheckListOrSetComprehension`, for two methods | 528 -> 640 (P8.3) | 144 -> 192 |
| `CheckBooleanOp`, for two methods | 272 -> 288 (P5.1) | 64 = 64 |
| `CheckPropertyBody` | new, 496 (P4.1) | new, 272 |
| `CheckMatchSubject` | new, 176 (P7.5) | new, 80 |
| `CheckUnpackedValue` | new, 160 (P11.3) | new, 96 |
| `AstHelper.ContainsDescendant`, for a loop with a stack (P2.6) | recursion, not measured apart | the same |
| `TargetLeaves`, for an iterator | new, 144 (P2.5) | new, 48 |
| `CheckClassOrStructBody` | new, 128 (P3.7) | new, 64 |
| `CheckBlockAndExitScope` | new, 96 (P10.1) | new, 64 |
| `ReportEscapingControlTransfer.Descend` | new, 48 (P10.2) | new, 8 |
| `ReassignmentFinder.Visit`, for six methods | 64 -> 48, but at every level (P10.3) | 32 or 48 -> 32 |

The frames around the new ones shrink by more in Debug: `CheckExpression` 1,232 -> 1,008, `CheckStatementCore` 1,360 -> 816, `CheckBinaryOp` 1,424 -> 1,152, `CheckIdentifier` 2,640 -> 2,080, `CheckFunction` 1,808 -> 1,536, `CheckFor` 1,120 -> 768, `CheckPipeForwardWithFunctionCall` 3,856 -> 2,528, `ExtractNarrowedTypes` 1,360 -> 384.

In between, frames that a commit makes larger than at its parent and that a later one shrinks again: `CheckFunction` in optimised Release 304 -> 384 at P3.2, 304 again at P4.5, and in Debug 1,632 -> 1,648 at P4.5; `CheckWith` in Debug 1,648 -> 1,696 at P10.7; `CheckSliceAccess` in Debug 1,424 -> 1,472 at P8.5; `CheckStarValueElements` in Debug 544 -> 576 at P9.2; `CheckEvent` in Debug 400 -> 416 at P4.11. Inferred depths that fall against the parent in Debug and are regained at the tip: `with` -1.5 % (P10.7), chain of slices -1.8 % (P8.5), chain of `and` and `or` -1.8 % (P12.3), `for` -1.2 % (P10.1).

Not measured: platforms other than Linux x64; optimised code after promotion with profile data in a deep recursion; the threads of the language server and of `sharpyc project`; `run` (the emitter is not changed). The CLI search was made for base and tip and around P9.3, P10.1, PX.1 and W5; for the other commits the depth is inferred from the bytes per level. Chains of supertypes reached the time limit at 10,198 classes and 1,749 interfaces without an overflow.

## Allocations (D8)

From the first two runs; the third changed no allocation (read in the source). Bytes allocated by the thread around the checker and around the whole compile, after a warm-up and on the same sequence of hash codes. All 3,889 fixtures, base -> tip, with the same verdict, number of diagnostics and first message in every one:

| | Checker | Whole compile | Fixtures up / down |
|---|---|---|---|
| Debug | 596,486,696 -> 592,501,464 (-0.67 %) | 38,991,758,320 -> 38,986,841,064 (-0.01 %) | 62 / 3,762 |
| optimised Release | 592,011,824 -> 588,287,960 (-0.63 %) | 38,770,033,048 -> 38,766,444,768 (-0.01 %) | 56 / 3,768 |

**Nothing new per expression.** P10.3 f13484c7a allocates what its parent does, to the byte, in 43 programs, in Debug and in optimised Release, but for a few cache jumps in either direction: bodies of 50 to 200 statements of eleven kinds, and range loops nested 10, 20 and 40 deep. In its first form it asked the shared walk `AstHelper.ContainsDescendant`, which takes an iterator per node: 72 to 120 bytes per statement of the body, and +99,680 of 617,464 bytes for 40 loops in one another.

Every place that allocates what its parent did not:

| Commit | What | When | Measured |
|---|---|---|---|
| P4.4 | a closure | per type parameter with a default | +40 bytes |
| P2.9 | a closure and its delegate | per nested type; per field without an annotation | +96 bytes; not seen in the shapes measured |
| P3.9 | a delegate | per method of a class or struct | +64 bytes |
| P6.5 | closures, and from the second type on a delegate and an iterator | per `try[A \| B]` and bound `except (A, B) as e`; an unbound tuple: 0 | +128 bytes for two types, +232 for three |
| P13.5 | a set | per `super().x` | +80 bytes |
| P10.8 | a closure and a delegate, for a copied set | per context manager of a `with` | +32 bytes refused or .NET, -80 `IDisposable` |
| P14.5 | a delegate, and per method that returns `object` its signature | per member read of an imported generic | up to +106 bytes, near the noise there (60 bytes) |
| P2.6 | a predicate | only in a program with a refused declaration, where the base made a stack | read in the source, not measured |
| P2.5 | lists of one leaf and iterators | per target in a function with an N6 declaration | no rise; -48 bytes for a nonlocal `for` target |
| P7.1 | an enumerator of the facts | per value the slot does not directly admit | not above the noise |
| P1.2, P2.8, P5.1, P6.3 | the text of a report, joined from parts | only in a refused program | read in the source, not measured |
| P11.1 | small arrays | once per checker | read in the IL, not measured |
| P10.2 | an array of one statement | per decorated statement in a `finally` or `defer` | not reached by the programs measured |

At the tip, bytes per occurrence and all commits together, over 274 constructs without the call shapes, whose cache jumps are larger than the effect: 163 allocate at least 7 bytes less in Debug and in optimised Release, 17 at least 7 bytes more, all of them from the table (one, a refused augmented assignment, is within its noise). More: a bound `except` of three types +230, of two +127, a read of a field through `super()` +112, a nested type +96, a method of a class +40, a type parameter with a default +24. Less: a tuple literal -384 to -544, a nested list literal -592, a dict literal -424, a `with` item -352, a call -120 (P7.4, first run). The largest saving is P12.1 c980721d1: a long chain of narrowings no longer copies its facts at every step; a function with 800 of them goes from 8,810,456,592 to 134,355,496 bytes.

Noise: a program can jump by a few hundred bytes when a cached type is made in another place; the commit that changes only comments (d8bf2a677) shows +10,168 bytes over 727 programs, one of them +19,616. A rise per occurrence counts here only when it stays over the commits that follow.

Not measured: the bytes of each commit in optimised Release, except P10.3 and P9.3; how far each commit moves the 3,889 fixtures (every eighth one was measured per commit, in Debug, in the first run). That the commits after the changed ones allocate as before is read in the IL: each adds and removes the same allocations as in the first run.
