# Coverage and gate record for plan-607bbb

NOT a plan. For every trial commit of `docs/process/plans/plan-607bbb.md`: what the inputs run of the statements it replaces, and what its gate said. The work list is `docs/process/plans/notes-plan-607bbb-candidates.md`.

## How it was measured

- **Coverage.** One full record of the base 025d763b8 with line coverage, taken with the recorder at db02472f1 (run 51665065251 on `claude/slv-ci-44`). The probes r80 to r84 came later and can only reach more. A *statement* is a range of the coverage tool that touches a base line which the commit deletes or changes. *New* counts replaced ranges that an earlier commit of the same branch wrote: they have no base line, and the coverage row of that commit accounts for them. Four base lines are in files the tool does not collect: B6.7 in `AstTraversalContext.cs`, and three lines of a doc comment in `StatementExtensions.cs` (B3.9).
- **Gate.** One job per commit compares a full record with that of the base; `differing/missing/problems` must be 0/0/0. Runs are named by their throwaway branch `claude/slv-ci-<n>`: ci-45 is run 51668148217, ci-51 is 51684920966, ci-52 is 51684987029, each over 40,934 inputs with the recorder at c63ae7fa4. ci-28 (51640376231) ran the scans of 19 commits whose later gate run left them out; its record used an earlier recorder and is not counted here.
- **Scans.** The source-scanning classes and the unit tests of `Lowering/` and `Semantic/Validation/`, passed of the same total; no test failed or was skipped. The filter leaves out two classes, `ScopeMeaningDifferentialTests` (its table is edited by B4.1) and `InitializerDependencyDifferentialTests` (the subject of B4.4): only the whole-solution runs below hold them.
- **Probe r84.** The recorder's last commit, c9a810ac2, added one probe, two inputs. ci-54 (51690452093) compares those two alone per commit. It completes the full gate; on its own it proves nothing.
- **B3.9 and the last join.** ci-53 (51690051409) recorded them as `8c8dbfe1a` and `131760d0b`; `dd57b8354` and `0d9107156` differ from those in one test file only, `src/Sharpy.Compiler.Tests/Semantic/DeclarationKindDispatchTotalityTests.cs`. ci-55 (51690450191) repeated both with the recorder at c9a810ac2. The re-pointed fact in that file was in no recorder job; the whole-solution run of `0d9107156` holds it.

## Per commit

Statements: covered / partly covered / unreached.

| Group | Id | Commit | Base lines | Statements | New | Gate | Scans passed | r84 |
|---|---|---|---|---|---|---|---|---|
| W0 | W0 | `44380d56d` | 10 | 0 / 0 / 3 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| LOW | B1.2 | `293c07172` | 52 | 0 / 1 / 12 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| LOW | B1.1 | `8ae7d8bfc` | 179 | 65 / 2 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.3 | `6b0905053` | 58 | 45 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.4 | `52fb4f714` | 31 | 4 / 0 / 6 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.5 | `4255ff759` | 31 | 21 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.7 | `0eb0e7611` | 17 | 11 / 1 / 1 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.8 | `46b46ed1e` | 22 | 8 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.11 | `5738fe2cb` | 20 | 6 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| LOW | B1.10 | `71e3975b1` | 28 | 24 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| DECO | B10.2 | `3d7742959` | 6 | 4 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.3 | `a377a64df` | 17 | 3 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.4 | `f0dc82696` | 17 | 8 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.1 | `f354d2d27` | 114 | 46 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.2 | `d2addea8a` | 39 | 24 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.6 | `a07590060` | 21 | 14 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.7 | `d2d700458` | 20 | 13 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B2.8 | `603dd172c` | 30 | 18 / 0 / 1 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| DECO | B10.1 | `a34af7eee` | 224 | 57 / 0 / 0 | 14 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B10.2 | `48a239bb0` | 18 | 12 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| MEMB | B3.1 | `15caf73ab` | 53 | 38 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| MEMB | B3.4 | `1678fc16c` | 44 | 34 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| MEMB | B3.3 | `23809510e` | 64 | 36 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B3.2 | `9ad8bb0ec` | 24 | 31 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B3.5 | `2084b73f7` | 16 | 13 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B3.6 | `0d4eeae6c` | 33 | 8 / 1 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B3.7 | `547ab45ce` | 30 | 35 / 1 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B10.1 | `b7f1e286d` | 54 | 17 / 0 / 1 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| MEMB | B3.9 | `dd57b8354` | 27 | 14 / 0 / 0 | 0 | 0/0/0 (ci-53) | 2484 (ci-53) | 0/0/0 |
| CONST | B10.2 | `9097e8b67` | 5 | 3 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| CONST | B4.7 | `ad9cc94fa` | 12 | 2 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| CONST | B4.4 | `070420fef` | 47 | 51 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| CONST | B4.8 | `951632c91` | 14 | 14 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| CONST | B4.1 | `65a66a73a` | 39 | 32 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| CONST | B4.2 | `ae8f54ae2` | 44 | 26 / 0 / 0 | 0 | 0/0/0 (ci-51) | 2485 (ci-51) | 0/0/0 |
| CONST | B4.5 | `97bb810ef` | 33 | 20 / 2 / 0 | 0 | 0/0/0 (ci-51) | 2485 (ci-51) | 0/0/0 |
| CONST | B10.1 | `efb16810d` | 3 | 3 / 0 / 0 | 5 | 0/0/0 (ci-51) | 2485 (ci-51) | 0/0/0 |
| SIGA | B10.2 | `08a57a264` | 9 | 6 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| SIGA | B5.1 | `b87709729` | 134 | 94 / 0 / 6 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| SIGA | B5.2 | `2bbc53f46` | 29 | 13 / 1 / 1 | 1 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGA | B5.3 | `e16c12062` | 39 | 20 / 2 / 1 | 2 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGA | B5.4 | `6c6b9d35d` | 86 | 47 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGA | B5.5 | `dca15ca01` | 26 | 24 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGA | B10.1 | `f78b18820` | 15 | 5 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B10.2 | `8af07b2c0` | 21 | 14 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| SIGB | B6.5 | `6de2f40e2` | 38 | 22 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| SIGB | B6.1 | `bd022c7e6` | 22 | 23 / 0 / 0 | 2 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B6.2 | `d1f191a4b` | 57 | 31 / 3 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B6.3 | `ae6488a02` | 33 | 32 / 0 / 2 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B6.4 | `ea1601add` | 36 | 44 / 0 / 0 | 0 | 0/0/0 (ci-52) | 2484 (ci-28) | 0/0/0 |
| SIGB | B6.6 | `02b044fc1` | 31 | 21 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B6.7 | `82ae38e0f` | 115 | 34 / 0 / 12 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B6.8 | `d02a5d66d` | 36 | 5 / 0 / 3 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| SIGB | B10.1 | `01be19c75` | 61 | 22 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| FLOW | B7.1 | `041366eaf` | 78 | 63 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| FLOW | B7.2 | `da66339d7` | 131 | 77 / 1 / 0 | 2 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| FLOW | B7.3 | `2b4e93f56` | 131 | 102 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| FLOW | B7.4 | `917d4712c` | 30 | 21 / 0 / 0 | 3 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| FLOW | B7.5 | `398460073` | 15 | 9 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| FLOW | B10.1 | `4eef0c1a3` | 30 | 12 / 0 / 0 | 5 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.1 | `992b7864f` | 93 | 64 / 0 / 1 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.2 | `aeca34b85` | 25 | 21 / 0 / 0 | 1 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.3 | `679b727bd` | 121 | 146 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.4 | `dfaeb4660` | 59 | 38 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.5 | `41523c140` | 10 | 3 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.6 | `f9beb9fd5` | 34 | 29 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.7 | `624ced143` | 39 | 37 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B8.8 | `35bddd05c` | 57 | 78 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| NAME | B10.1 | `5b9020ea5` | 9 | 3 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B10.2 | `2f0297129` | 19 | 12 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.1 | `c485bec9c` | 27 | 17 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.2 | `7b45265e5` | 43 | 39 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.3 | `cde241bf2` | 35 | 24 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.4 | `75ba61efa` | 26 | 10 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.5 | `e62cc191a` | 27 | 11 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.7 | `6745e826c` | 35 | 3 / 5 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B9.8 | `7d7fcfcbd` | 20 | 5 / 0 / 0 | 0 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| TYPE | B10.1 | `f196ef8d5` | 38 | 10 / 0 / 1 | 6 | 0/0/0 (ci-45) | 2485 (ci-45) | 0/0/0 |
| JOIN | B2.5 | `f9ee60a81` | 16 | 6 / 0 / 0 | 0 | 0/0/0 (ci-51) | 2485 (ci-51) | 0/0/0 |
| JOIN | B7.1b | `e40913436` | 23 | 20 / 0 / 0 | 0 | 0/0/0 (ci-51) | 2485 (ci-51) | 0/0/0 |
| all | 80 commits | | 3455 | 2077 / 20 / 51 | 41 | | | |

A statement that two commits replace counts twice here and once below.

## Whole trees

| Tree | What it is | Recorder | Whole solution |
|---|---|---|---|
| `0d9107156` (`claude/slv-l`) | the tree that lands: nine merges and JOIN | 0/0/0 (ci-53), and with the recorder's tip over 40,936 (ci-55); scans 2484 | 89,719 passed, 0 failed, 10 skipped (.NET run 51694418855); Python run 51694422259: success |
| `e40913436` (`claude/slv-j2`) | the same without B3.9 | 0/0/0 (ci-51), scans 2485 | .NET run 51684263581 and Python run 51684266950: success |
| `3cd82f317` (`claude/slv-j`) | an earlier join: B4.6 still in it, B3.9 not yet | 0/0/0 (ci-45), scans 2485 | 89,719 passed, 0 failed, 10 skipped (run 51665330739) |
| `025d763b8` against itself | the A/A | 0/0/0 over 40,934 (run 51668152087) and over 40,936 (run 51690454975) | |

A merge of two branches replaces no statement of its own: `git merge-tree` gives the same trees, without a conflict.

## Partial and unreached statements

Each statement once, with the commits that replace it. Paths are relative to `src/Sharpy.Compiler/`, lines @ 025d763b8. "Dead by proof" is a reading of the code, not a measurement. A line can hold several ranges and each brace is one, so the 51 unreached ranges are 37 rows.

| Base statement | Text | Coverage | Commits | Account |
|---|---|---|---|---|
| `Lowering/IrExpressions.cs:102` | `TextSpan Span) : IrExpression(Type, Span)` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrExpressions.cs:109-110` | `var builder = ImmutableArray.CreateBuilder<IrNode>(` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrExpressions.cs:111` | `if (Receiver is not null)` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrExpressions.cs:112` | `builder.Add(Receiver);` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrExpressions.cs:113` | `foreach (var argument in Arguments)` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrExpressions.cs:114` | `builder.Add(argument);` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrExpressions.cs:115` | `return builder.ToImmutable();` | unreached | B1.2 | Dead: `IrCall` is never constructed (no `new IrCall(` in the compiler). |
| `Lowering/IrTreeRewriter.cs:57-59` | `return childrenChanged` | partial | B1.1 | Partial: a rebuilt node whose children are unchanged and whose type changed did not occur. |
| `Lowering/LoweringPass.cs:290-291` | `state.WithItems[item] = new IrWithItem(contextExpr, lowering.Kind, lowering.ExitShape,` | partial | B1.2 | Partial: the trailing argument is a constant null; both branches of the statement run. |
| `Lowering/LoweringPass.cs:855` | `public IrNode this[Node key] => _map[key];` | unreached | B1.4 | Forwarding members of the interface. No product code calls them: consumers use `TryGetValue`, which is covered. The recorder enumerates the map through the interface. |
| `Lowering/LoweringPass.cs:858` | `public IEnumerable<Node> Keys => _map.Keys;` | unreached | B1.4 | Forwarding members of the interface. No product code calls them: consumers use `TryGetValue`, which is covered. The recorder enumerates the map through the interface. |
| `Lowering/LoweringPass.cs:861` | `public IEnumerable<IrNode> Values => _map.Values;` | unreached | B1.4 | Forwarding members of the interface. No product code calls them: consumers use `TryGetValue`, which is covered. The recorder enumerates the map through the interface. |
| `Lowering/LoweringPass.cs:864` | `public int Count => _map.Count;` | unreached | B1.4 | Forwarding members of the interface. No product code calls them: consumers use `TryGetValue`, which is covered. The recorder enumerates the map through the interface. |
| `Lowering/LoweringPass.cs:867` | `public bool ContainsKey(Node key) => _map.ContainsKey(key);` | unreached | B1.4 | Forwarding members of the interface. No product code calls them: consumers use `TryGetValue`, which is covered. The recorder enumerates the map through the interface. |
| `Lowering/LoweringPass.cs:873` | `public IEnumerator<KeyValuePair<Node, IrNode>> GetEnumerator() => _map.GetEnumerator();` | unreached | B1.4 | Forwarding members of the interface. No product code calls them: consumers use `TryGetValue`, which is covered. The recorder enumerates the map through the interface. |
| `Lowering/Passes/ComprehensionFusionPass.cs:49-52` | `var rebuilt = childrenChanged` | partial | B1.1 | Partial: a loop whose children were rewritten by the walk below it did not occur in the fusion pass. |
| `Lowering/Passes/ConstFoldPass.cs:166` | `if (TryDouble(left, out var cda) && TryDouble(right, out var cdb))` | partial | B1.7 | Partial: the operand that is no number is excluded by the type test before it. |
| `Lowering/Passes/ConstFoldPass.cs:225` | `_ => false,` | unreached | B1.7 | Dead by proof: the callers fold ordering comparisons only, and the four arms above name all of them. |
| `Semantic/Validation/AstTraversalContext.cs:32` | `public FunctionSymbol? CurrentFunction => _functionStack.Count > 0 ? _functionStack.Peek() : null;` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/AstTraversalContext.cs:37` | `public bool InLoop => _loopStack.Count > 0 && _loopStack.Peek();` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/AstTraversalContext.cs:42` | `public int LoopDepth => _loopStack.Count(l => l);` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/AstTraversalContext.cs:58` | `_functionStack.Push(symbol);` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/AstTraversalContext.cs:59` | `return new StackPopper<FunctionSymbol?>(_functionStack);` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/AstTraversalContext.cs:67` | `_loopStack.Push(true);` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/AstTraversalContext.cs:68` | `return new StackPopper<bool>(_loopStack);` | unreached | B6.7 | Dead: `CurrentFunction`, `InLoop`, `LoopDepth`, `EnterFunction` and `EnterLoop` have no caller; only `CurrentClass` and `EnterClass` do. |
| `Semantic/Validation/ConstantPositionValidator.cs:789` | `return leftType != null && TypeUtils.IsString(leftType);` | partial | B4.5 | Partial: no input had a left operand without a recorded type. |
| `Semantic/Validation/ConstantPositionValidator.cs:958` | `var because = reason == null ? "" : $" ({reason})";` | partial | B4.5 | Partial: no input had a refused constant without a reason. |
| `Semantic/Validation/DecoratorValidator.Modifiers.cs:133` | `return;` | unreached | B2.8 | Dead by proof: the only caller has already seen that the method carries `@virtual`. |
| `Semantic/Validation/ExhaustivenessValidator.cs:77` | `if (scrutineeType == null \|\| scrutineeType is UnknownType)` | partial | B7.2 | Partial: no input had a scrutinee without a recorded type; the other half of the condition runs. |
| `Semantic/Validation/ISemanticValidator.cs:74` | `context.Diagnostics.AddHint(message, span, line, column, context.CurrentFilePath, code: code, phase: CompilerPhase.Validation);` | unreached | 44380d56d | Dead: no validator that derives from `SemanticValidatorBase` reports a hint; the hints go through `ValidatingAstWalker.AddHint`, which is covered. |
| `Semantic/Validation/ModuleLevelValidator.cs:134-137` | `AddError(_context,` | unreached | B10.1 | Dead by proof: the parser builds a `VariableDeclaration` without a type only for `const` (Parser.Definitions.cs:1885), which the condition excludes; `let` is claimed by the arm before. |
| `Semantic/Validation/NamingConventionValidator.cs:238` | `return;` | unreached | B8.1 | LIVE in a Release build only: an empty name in backticks (#2916). A Debug build, which the recorder is, stops at an assertion of AstValidator before it. 320 programs with one empty name each, run through Release builds of the base and of the joined stacks: same diagnostics. |
| `Semantic/Validation/OperatorValidator.cs:104` | `if (line == null && column == null)` | partial | B5.3 | Dead by proof: every operator site has a line and a column. |
| `Semantic/Validation/OperatorValidator.cs:105` | `return false;` | unreached | B5.3 | Dead by proof: every operator site has a line and a column. |
| `Semantic/Validation/OperatorValidator.cs:392` | `return type is BuiltinType \|\| TypeChecker.OperandView(type) == SemanticType.Str;` | partial | B5.3 | Partial: the second operand decides only for a `str` that is no `BuiltinType`. |
| `Semantic/Validation/OperatorValidator.cs:414` | `if (symbol is TypeSymbol { TypeKind: TypeKind.Enum })` | partial | B5.2 | No program found. The comment names a field type of an imported class without a symbol; such fields carry their symbol today (probed: comparison of an imported enum field, of a method result and through a module). |
| `Semantic/Validation/OperatorValidator.cs:415` | `return true;` | unreached | B5.2 | No program found. The comment names a field type of an imported class without a symbol; such fields carry their symbol today (probed: comparison of an imported enum field, of a method result and through a module). |
| `Semantic/Validation/OperatorValidator.cs:460` | `_ => null` | unreached | B5.1 | Dead by proof: `not` returns before the call, and the other three operators have arms. |
| `Semantic/Validation/OperatorValidator.cs:472` | `BinaryOperator.FloorDivide => "//",` | unreached | B5.1 | Dead by proof: `BinaryOperatorToDunder` maps neither `//` nor `**`, so `ValidateArithmeticOrComparisonOp` returns before a text is built. |
| `Semantic/Validation/OperatorValidator.cs:474` | `BinaryOperator.Power => "**",` | unreached | B5.1 | Dead by proof: `BinaryOperatorToDunder` maps neither `//` nor `**`, so `ValidateArithmeticOrComparisonOp` returns before a text is built. |
| `Semantic/Validation/OperatorValidator.cs:487` | `_ => op.ToString()` | unreached | B5.1 | Dead by proof: every operator that `BinaryOperatorToDunder` admits has an arm. |
| `Semantic/Validation/OperatorValidator.cs:497` | `UnaryOperator.Not => "not",` | unreached | B5.1 | Dead by proof: `not` returns before the report, and the other three operators have arms. |
| `Semantic/Validation/OperatorValidator.cs:499` | `_ => op.ToString()` | unreached | B5.1 | Dead by proof: `not` returns before the report, and the other three operators have arms. |
| `Semantic/Validation/PropertyValidator.cs:252` | `if (typeSymbol?.RefusedDeclarations.Contains(propDef) == true)` | partial | B3.7 | Partial: no input had a type body without a symbol. |
| `Semantic/Validation/PropertyValidator.cs:338-342` | `AddError(_context,` | unreached | B10.1 | Masked: a second accessor of one kind draws SPY0204 and is a refused declaration, which line 252 leaves out of the group. |
| `Semantic/Validation/PropertyValidator.cs:629-636` | `AddError(_context,` | partial | B3.6 | Partial: no input had a null `baseOwner`; the report itself runs. |
| `Semantic/Validation/SemanticContext.cs:225-236` | `return new SemanticContext(SymbolTable, Builtins, SemanticInfo, TypeResolver, Logger)` | unreached | B6.8 | Dead: `CreateForFile` has no caller. |
| `Semantic/Validation/SignatureValidator.cs:227` | `return false;` | unreached | B6.3 | Dead by proof: the type arguments of an annotation are never null. |
| `Semantic/Validation/SignatureValidator.cs:375` | `return;` | unreached | B6.3 | Dead by proof: the caller asked `ProtocolRegistry.IsProtocolDunder` for the same name. |
| `Semantic/Validation/SignatureValidator.cs:438-442` | `AddError(_context,` | partial | B6.2 | Partial: the parser gives every parameter a span, so `?? funcDef.Span` is not taken; the report itself runs. |
| `Semantic/Validation/SignatureValidator.cs:448-452` | `AddError(_context,` | partial | B6.2 | Partial: the parser gives every parameter a span, so `?? funcDef.Span` is not taken; the report itself runs. |
| `Semantic/Validation/SignatureValidator.cs:458-462` | `AddError(_context,` | partial | B6.2 | Partial: the parser gives every parameter a span, so `?? funcDef.Span` is not taken; the report itself runs. |
| `Semantic/Validation/SourceGeneratorValidator.cs:99-106` | `AddError(` | partial | B9.7 | Partial: the parser gives every class and method the position of its name, so the fallback to the start of the declaration is not taken; the report itself runs. |
| `Semantic/Validation/SourceGeneratorValidator.cs:125-132` | `AddError(` | partial | B9.7 | Partial: the parser gives every class and method the position of its name, so the fallback to the start of the declaration is not taken; the report itself runs. |
| `Semantic/Validation/SourceGeneratorValidator.cs:141-148` | `AddError(` | partial | B9.7 | Partial: the parser gives every class and method the position of its name, so the fallback to the start of the declaration is not taken; the report itself runs. |
| `Semantic/Validation/SourceGeneratorValidator.cs:169-176` | `AddError(` | partial | B9.7 | Partial: the parser gives every class and method the position of its name, so the fallback to the start of the declaration is not taken; the report itself runs. |
| `Semantic/Validation/SourceGeneratorValidator.cs:206-213` | `AddError(` | partial | B9.7 | Partial: the parser gives every class and method the position of its name, so the fallback to the start of the declaration is not taken; the report itself runs. |
