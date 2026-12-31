# Coverage, gate, mutants, depth and allocation for plan-bbe06b

NOT a plan. For every trial commit of `docs/process/plans/plan-bbe06b.md`: what the inputs run of the statements it replaces, what its gate said, which mutants the recorder and the tests see, and what the change costs in stack, memory and time. Tables with a row per commit, statement, range or mutant were made by script from the commits and the records.

## How it was measured

- **Base, recorder, trial.** The merge base of all is 4b5d8cd73. The recorder is `claude/sxd-recorder-3` e8885c4ac, 23 commits on it that touch tests only. The trial is `claude/sxd-trial-4`, 115 commits on the recorder, tip be62c5a9e. Every sha in the tables is one of that chain. Every line number of the base is one at 4b5d8cd73.
- **Four chains.** The trial was rebased and repaired while it was measured, and a measurement stands for a later commit only where the patch is equal (`git range-diff`):

| Chain | On | Tip | What changed |
|---|---|---|---|
| `claude/sxd-trial` (trial 1) | `claude/sxd-recorder` b762794e2, 45,672 inputs | a896a0650, 116 commits | the first; its last commit, C7f, is whitespace of C7 |
| `claude/sxd-trial-2` | the same | fef570845, 115 | C7f folded into C7; patches of C1 C7 C9 B15 E3 X2 D16 D15 H13 H15 F8 K; code changed in H13, H15 and F8 |
| `claude/sxd-trial-3` | `claude/sxd-recorder-2` eeb8e29d8, 45,760 inputs | b67710889, 115 | rebased, 115 of 115 patches equal |
| `claude/sxd-trial-4` | `claude/sxd-recorder-3` e8885c4ac, 45,783 inputs | be62c5a9e, 115 | rebased on 4b5d8cd73; 109 equal; code changed in X8 and E5; a message in H13; only context in C11, F3 and F16 |

  The first three stand on 6cfe47c62. "Trial 1" in a table means: measured there.
- **Gate.** One job per commit compares a full record with that of its base: `differing/missing/problems`. Each record has `unanswered=7`: seven shapes in which a class is its own ancestor, that neither side finishes within the limit (`name-ring-field`, `name-timer-ring`, `outside-import-ring`, `outside-ring-field`, `-init`, `-suggest`, `outside-self-base`). They are listed and not compared; the comparison stays green if one of them answers, so the list is read.
- **The gate sees a loss.** Mutants of the slice ran as jobs of the same runs, and each was red: A3 without `_requiresInstanceImpl` 300 inputs, D4 with a new overload list at each call 5,199, E9 without the test for a builtin 4, H7 273 (ci-41 to ci-44); F8 64, F4 32, F1 346 and 12 (ci-45); G6 56, C10 4,291, G15 7,024, G13 9, G12 317 (ci-46); F8 with its first supertype lost 367 (ci-89 and ci-100); H15 with `<<` lost 10 (ci-90 and ci-101).
- **Scans.** The classes that read the sources, in the same job: 2,074 tests; 2,073 from G17 on, which deletes one fact.
- **Coverage.** Two full records under line coverage on trial 1, base (ci-49) and tip (ci-50), and the test suite on both (ci-51, 55,585 tests; ci-52, 55,584). A *statement* is a range of the coverage tool that touches a base line which the commit deletes or changes; at the tip, one that touches a line the slice wrote. **It was not measured again**: the programs r1074 to r1118, which came after it, and the later forms of the commits are in no coverage figure below.
- **Mutants.** How each verdict was reached is above the tables.
- **Runs**, all of the repository's own workflows:

| Name | Run | What |
|---|---|---|
| `claude/sxd-ci-1` | 52444975857 | coverage of 6cfe47c62 with the recorder as slice 3 left it, 45,171 inputs, 17,802 units |
| `claude/sxd-ci-41` to `-44` | 52555936206, 52555926581, 52555935315, 52555945249 | gate on trial 1, A1 to H15 |
| `claude/sxd-ci-45`, `-46`, `-47` | 52592775041, 52608986160, 52609988697 | gate on trial 1, F9 to R1, then K and K91 against R1 |
| `claude/sxd-ci-49` to `-52` | 52631139348, 52631147332, 52631154073, 52631160391 | coverage: recorder at base and tip, suite at base and tip |
| `claude/sxd-ci-54`, `-56`, `-62`, `-84` to `-88` | 52632227303, 52632280592, 52632870889, 52748334830, 52749270498, 52754930805, 52757349663, 52789198369 | mutants of A, B (but B4 and B14), C, I, X12, Z1 |
| `claude/sxd-ci-61` | 52632800693 | mutants of D, E, X, B4, G14, Z2 |
| `claude/sxd-ci-75`, `-79`, `-80`, `-83` | 52640808764, 52659477079, 52667239791, 52707291270 | mutants of F, G, H, B14 |
| `claude/sxd-ci-65` to `-70`, `-73` | 52634358161, 52634402600, 52634411375, 52634417840, 52634424446, 52634430841, 52636313411 | depth, frames, bytes and time on trial 1 |
| `claude/sxd-ci-72` | 52634921865 | plants on trial 1 |
| `claude/sxd-ci-89`, `-90` | 52808714520, 52808723007 | gate on trial 3 |
| `claude/sxd-ci-92` | 52809334862 | 15 mutants at the tip of trial 3 |
| `claude/sxd-ci-93`, `-94` | 52809391034, 52809398683 | depth, frames and bytes on trial 3 |
| `claude/sxd-ci-100`, `-101` | 52851649099, 52851658020 | gate on trial 4 |
| `claude/sxd-ci-102` | 52851665285 | 13 mutants at the tip of trial 4 |
| `claude/sxd-ci-103` | 52851671472 | the build of each commit of trial 4 |
| `claude/sxd-ci-104` to `-107` | 52851678705, 52851685413, 52851692334, 52851698779 | depth, frames and bytes, CLI depth, time on trial 4 |
| `claude/sxd-ci-108` | 52908251058 | plants on the final trees: 64 patches, and ten of them again with the tip built |

  ci-46, ci-89 and ci-100 end as "failure" because of R1's job alone; ci-67 and ci-69 because the search of `decl/type-list*` ran into the time limit, for the base too. ci-87 ends as "cancelled": four mutants met the limit of the job, and ci-88 ran them again.

## Per commit

In the order of the chain. Net: product lines removed less lines added, counted from the commit; it equals the `Net:` of all 115 messages. Base lines: lines of the merge base that the commit deletes or changes. New: lines among those it removes that an earlier commit of the chain wrote. Statements: covered / partly covered / unreached.

The statements were counted on trial 3 with the coverage of the base under b762794e2 (ci-49). Six commits differ between trial 3 and trial 4. X8 and E5 changed in code, so their counts are those of the earlier form. C11, F3, F16 and H13 delete the same base lines in both, so theirs hold. A sum of base lines or statements counts one twice that two commits touch.

Run: the latest gate run of an equal patch. ci-41 to ci-46 are of trial 1, ci-89 of trial 3, ci-100 and ci-101 of trial 4.

| Id | Commit | Net | Base lines | Statements | New | Gate | Run | Scans |
|---|---|---|---|---|---|---|---|---|
| A1 | `3550090ae` | 175 | 277 | 447 / 0 / 2 | 0 | 0/0/0 | ci-41 | 2074 |
| A4 | `65cedb666` | 21 | 29 | 25 / 0 / 2 | 0 | 0/0/0 | ci-41 | 2074 |
| A6 | `b297208e2` | 3 | 3 | 0 / 0 / 2 | 0 | 0/0/0 | ci-41 | 2074 |
| A2 | `ab0713089` | 31 | 53 | 12 / 0 / 39 | 0 | 0/0/0 | ci-41 | 2074 |
| A3 | `06ab1ec06` | 10 | 30 | 50 / 0 / 10 | 0 | 0/0/0 | ci-41 | 2074 |
| A5 | `305c12e1e` | 19 | 47 | 10 / 0 / 20 | 0 | 0/0/0 | ci-41 | 2074 |
| A7 | `75d97a226` | 7 | 7 | 0 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| C1 | `47e352613` | 47 | 84 | 51 / 0 / 0 | 0 | 0/0/0 | ci-89 | 2074 |
| C2 | `01470ef25` | 38 | 55 | 30 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| C3 | `56e15367b` | 35 | 85 | 4 / 8 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| I1 | `329cdcc91` | 60 | 79 | 52 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| C5 | `a6d84bfe2` | 26 | 47 | 7 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| Z1.3 | `72b73d4c0` | 2 | 16 | 15 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| C6 | `e5d1c67f2` | 7 | 23 | 24 / 0 / 0 | 2 | 0/0/0 | ci-41 | 2074 |
| C7 | `cb4444bc7` | 7 | 47 | 15 / 0 / 2 | 0 | 0/0/0 | ci-89 | 2074 |
| C8 | `a1e8317c5` | 16 | 24 | 5 / 1 / 5 | 0 | 0/0/0 | ci-41 | 2074 |
| C9 | `27db249ca` | 36 | 61 | 30 / 0 / 14 | 0 | 0/0/0 | ci-89 | 2074 |
| C11 | `ee43deab8` | 8 | 28 | 17 / 1 / 0 | 0 | 0/0/0 | ci-100 | 2074 |
| C12 | `594a02513` | 9 | 10 | 10 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| X12 | `65740c198` | 13 | 14 | 2 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| I2 | `5afaea25e` | 28 | 36 | 23 / 1 / 2 | 0 | 0/0/0 | ci-41 | 2074 |
| I3 | `8d153ac19` | 19 | 23 | 18 / 0 / 0 | 0 | 0/0/0 | ci-41 | 2074 |
| B5 | `ddffd0434` | 24 | 26 | 17 / 2 / 1 | 0 | 0/0/0 | ci-42 | 2074 |
| B6 | `c99042c63` | 24 | 40 | 19 / 3 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B8 | `7aac4491f` | 15 | 16 | 12 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B9 | `d07784c02` | 4 | 21 | 14 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B11 | `c2c3d4d3a` | 47 | 67 | 34 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B12 | `cf4231677` | 27 | 38 | 20 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B10 | `05ae0ed59` | 15 | 31 | 23 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B2 | `e43aca26d` | 26 | 56 | 20 / 6 / 4 | 0 | 0/0/0 | ci-42 | 2074 |
| B13 | `7caf1a901` | 6 | 16 | 6 / 3 / 1 | 0 | 0/0/0 | ci-42 | 2074 |
| B15 | `9e26ce2b4` | 55 | 62 | 30 / 2 / 5 | 0 | 0/0/0 | ci-89 | 2074 |
| B16 | `bd270deb9` | 12 | 17 | 12 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| Z1.6 | `b276633a8` | 9 | 10 | 4 / 1 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B3 | `964f2b597` | 54 | 124 | 74 / 0 / 5 | 0 | 0/0/0 | ci-42 | 2074 |
| E3 | `0e67fe314` | 63 | 99 | 50 / 4 / 8 | 0 | 0/0/0 | ci-89 | 2074 |
| E4 | `5876bda88` | 11 | 20 | 10 / 0 / 0 | 2 | 0/0/0 | ci-42 | 2074 |
| E5 | `f2fb1639d` | 11 | 28 | 26 / 0 / 0 | 0 | 0/0/0 | ci-100 | 2074 |
| E6 | `f47290790` | 24 | 32 | 20 / 0 / 8 | 0 | 0/0/0 | ci-42 | 2074 |
| E7 | `4e2e9f5e9` | 20 | 27 | 25 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| E9 | `2dc28d7df` | 15 | 22 | 11 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| E12 | `1285b05db` | 11 | 12 | 14 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| E13 | `53c0b851f` | 14 | 18 | 6 / 0 / 0 | 0 | 0/0/0 | ci-42 | 2074 |
| B4 | `c3690692f` | 59 | 109 | 103 / 3 / 9 | 0 | 0/0/0 | ci-42 | 2074 |
| D1 | `fe6990370` | 108 | 152 | 61 / 4 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| D2 | `a5fcef5d5` | 35 | 55 | 20 / 4 / 0 | 2 | 0/0/0 | ci-43 | 2074 |
| D4 | `2b3470aa0` | 16 | 30 | 16 / 0 / 14 | 0 | 0/0/0 | ci-43 | 2074 |
| D5 | `2b4845c04` | 39 | 41 | 26 / 0 / 3 | 0 | 0/0/0 | ci-43 | 2074 |
| D6 | `fa2b09553` | 14 | 30 | 9 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| D8 | `cf17b20fd` | 65 | 78 | 15 / 0 / 8 | 0 | 0/0/0 | ci-43 | 2074 |
| D9 | `2a0b8df09` | 35 | 49 | 22 / 2 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| D13 | `5acb4b5dd` | 4 | 18 | 14 / 1 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| D14 | `429817edc` | 13 | 23 | 7 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| Z2 | `3f6769f2c` | 9 | 11 | 6 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| E1 | `9ad8a8836` | 58 | 84 | 40 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| E2 | `92165fa75` | 65 | 107 | 21 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| X2 | `20b5b1e3b` | 68 | 117 | 10 / 0 / 0 | 2 | 0/0/0 | ci-89 | 2074 |
| X3 | `f2a2c8734` | 10 | 32 | 6 / 0 / 0 | 1 | 0/0/0 | ci-43 | 2074 |
| X4 | `349ddf89a` | 24 | 52 | 11 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| D16 | `aa6ec59f1` | 11 | 32 | 4 / 0 / 0 | 0 | 0/0/0 | ci-89 | 2074 |
| X6 | `2eb918f30` | 17 | 43 | 5 / 0 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| D15 | `42c801c34` | 87 | 183 | 73 / 2 / 0 | 0 | 0/0/0 | ci-89 | 2074 |
| X8 | `b8d9d15a1` | 10 | 38 | 2 / 0 / 0 | 0 | 0/0/0 | ci-100 | 2074 |
| D12 | `f36fc67e2` | 32 | 57 | 54 / 0 / 0 | 1 | 0/0/0 | ci-43 | 2074 |
| G14 | `70975a893` | 14 | 51 | 26 / 2 / 0 | 0 | 0/0/0 | ci-43 | 2074 |
| H1 | `1124573b9` | 50 | 59 | 45 / 0 / 11 | 0 | 0/0/0 | ci-44 | 2074 |
| B14 | `83ca6fede` | 28 | 44 | 23 / 4 / 4 | 0 | 0/0/0 | ci-44 | 2074 |
| F14a | `d57bf74e4` | 26 | 32 | 24 / 0 / 1 | 0 | 0/0/0 | ci-44 | 2074 |
| H5 | `8c3250975` | 12 | 12 | 2 / 0 / 1 | 0 | 0/0/0 | ci-44 | 2074 |
| H2 | `0cd96dfb8` | 28 | 54 | 29 / 2 / 5 | 0 | 0/0/0 | ci-44 | 2074 |
| H3 | `b8221922c` | 25 | 44 | 24 / 2 / 6 | 0 | 0/0/0 | ci-44 | 2074 |
| H4 | `9fd619f3a` | 47 | 88 | 48 / 1 / 1 | 0 | 0/0/0 | ci-44 | 2074 |
| H6 | `d3b8a1d9e` | 29 | 40 | 27 / 0 / 2 | 0 | 0/0/0 | ci-44 | 2074 |
| H7 | `759a21575` | 14 | 33 | 20 / 0 / 0 | 0 | 0/0/0 | ci-44 | 2074 |
| H8 | `fb2e4b23c` | 29 | 42 | 15 / 0 / 19 | 0 | 0/0/0 | ci-44 | 2074 |
| H9 | `6d5e33870` | 15 | 21 | 21 / 0 / 0 | 0 | 0/0/0 | ci-44 | 2074 |
| H10 | `583b065d8` | 34 | 51 | 25 / 1 / 8 | 0 | 0/0/0 | ci-44 | 2074 |
| H12 | `407818f3e` | 9 | 38 | 19 / 3 / 6 | 0 | 0/0/0 | ci-44 | 2074 |
| H13 | `dea16172e` | 45 | 116 | 61 / 0 / 8 | 0 | 0/0/0 | ci-89 | 2074 |
| H14 | `82b0d3cd6` | 33 | 45 | 10 / 0 / 2 | 0 | 0/0/0 | ci-44 | 2074 |
| H15 | `52a382f27` | 17 | 46 | 37 / 0 / 0 | 0 | 0/0/0 | ci-89 | 2074 |
| F9 | `5ecea5e8a` | 8 | 10 | 6 / 2 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F15 | `0d9fb1339` | 25 | 27 | 21 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F7 | `ba5b6a35b` | 49 | 75 | 46 / 0 / 2 | 0 | 0/0/0 | ci-45 | 2074 |
| F8 | `17cf03eb5` | 29 | 75 | 50 / 0 / 3 | 2 | 0/0/0 | ci-89 | 2074 |
| F2 | `dad67d1e8` | 24 | 32 | 14 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| D17 | `fd444eb90` | 8 | 19 | 19 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F3 | `3915903d8` | 26 | 31 | 22 / 0 / 0 | 0 | 0/0/0 | ci-100 | 2074 |
| F1 | `a44e2ef6f` | 37 | 86 | 26 / 0 / 2 | 0 | 0/0/0 | ci-45 | 2074 |
| F4 | `74fd07b20` | 51 | 83 | 54 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F10 | `77f66f021` | 11 | 14 | 16 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F11 | `918a7929d` | 29 | 45 | 27 / 2 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F12 | `5fc66de4b` | 20 | 42 | 16 / 1 / 1 | 6 | 0/0/0 | ci-45 | 2074 |
| F5 | `f9545df54` | 47 | 63 | 40 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F6 | `dc8ca72fd` | 28 | 58 | 30 / 1 / 5 | 1 | 0/0/0 | ci-45 | 2074 |
| F13a | `9f49b4731` | 7 | 18 | 12 / 0 / 0 | 0 | 0/0/0 | ci-45 | 2074 |
| F13b | `566e21110` | 10 | 31 | 17 / 0 / 0 | 1 | 0/0/0 | ci-45 | 2074 |
| F16 | `b598b0b0d` | 11 | 30 | 30 / 0 / 0 | 0 | 0/0/0 | ci-100 | 2074 |
| F18 | `077484ad7` | 12 | 19 | 2 / 2 / 0 | 1 | 0/0/0 | ci-45 | 2074 |
| G1 | `55c9e3fbc` | 59 | 105 | 103 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G2 | `1403d5467` | 25 | 31 | 24 / 0 / 0 | 1 | 0/0/0 | ci-46 | 2074 |
| G5 | `a6e6e482c` | 30 | 61 | 40 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G6 | `39c7c31b6` | 23 | 42 | 24 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G7 | `f218e768b` | 13 | 23 | 10 / 0 / 2 | 13 | 0/0/0 | ci-46 | 2074 |
| G8 | `21358c959` | 19 | 28 | 21 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G10 | `2d1b4d121` | 13 | 30 | 27 / 1 / 5 | 0 | 0/0/0 | ci-46 | 2074 |
| G11 | `215b2abec` | 29 | 48 | 15 / 1 / 36 | 0 | 0/0/0 | ci-46 | 2074 |
| G12 | `3a0e9805c` | 22 | 42 | 15 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G13 | `093069721` | 17 | 35 | 14 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G15 | `c72531745` | 11 | 19 | 9 / 0 / 0 | 0 | 0/0/0 | ci-46 | 2074 |
| G17 | `6438d1417` | 19 | 20 | 10 / 0 / 2 | 0 | 0/0/0 | ci-46 | 2073 |
| C10 | `5224fa535` | 12 | 25 | 20 / 0 / 0 | 1 | 0/0/0 | ci-100 | 2073 |
| R1 | `1c49629cb` | 82 | 93 | 11 / 0 / 28 | 0 | 0/0/7 | ci-100 | 2073 |
| K | `34b0aa50b` | 41 | 177 | 0 / 0 / 0 | 0 | 0/0/0 | ci-101 | 2073 |
| K91 | `be62c5a9e` | 0 | 0 | 0 / 0 / 0 | 0 | 0/0/0 | ci-101 | 2073 |
| **Sum** | 115 commits | 3185 | 5554 | 3066 / 73 / 324 | 36 | | | |

- Counted once each, the statements are 3,054 / 72 / 324.
- R1 loses seven rows of the public surface and nothing else, as the owner ruled: `SemanticBinding.OverridesClrBaseMember`, `.GetForwardingConstructors`, `.GetSelfInterfaceBridges`, `.GetSynthesizedInterfaces`; `SemanticInfo.IdentifierSymbolCount` with its getter, and `.GetBracketAttributeResolvedNamespace`.
- K and K91 are compared with R1, so that the seven rows do not hide another.
- A7 changes no statement, K comments only, K91 a test only.
- The slice's 103 files go from 37,256 to 34,321 lines. In the product 90 files change, +2,359 -5,544; in the tests 13, +40 -67.

## Whole trees

| Tree | What | Result |
|---|---|---|
| `claude/sxd-recorder-3` e8885c4ac | A/A of the base, 45,783 inputs, 18,225 units, 201 probes | 0/0/0, `unanswered=7`; scans 2,074 of 2,074 (ci-100) |
| the same | whole solution | 90,060 passed, 0 failed, 10 skipped (run 52851643663); Python tests green (run 52851648070) |
| C10 `5224fa535`, the last before R1 | against the recorder, all inputs | 0/0/0; scans 2,073 of 2,073 (ci-100) |
| R1 `1c49629cb` | against the recorder, all inputs | 0/0/7, the seven rows above; scans 2,073 (ci-100) |
| K `34b0aa50b` | against R1, all inputs | 0/0/0; scans 2,073 (ci-101) |
| K91 `be62c5a9e`, the tip | against R1, all inputs | 0/0/0; scans 2,073 (ci-101) |
| the same | whole solution | 90,059 passed, 0 failed, 10 skipped (run 52851643280); Python tests green (run 52851647617). One test less: G17 deletes one fact |
| the same | against the recorder, every leg, local, with 42 programs more: 46,259 inputs | three inputs differ, all of the 42, in the order of the replayed warnings of sibling modules; the base differs from itself in the same way, and with the lines sorted all are equal |
| each of the 115 commits | `dotnet build sharpy.sln` | 115 of 115 without a warning (ci-103); the control, an unused field, gives CS0169 |
| each of the 115 commits | whitespace of the C# files it touches, 276 in all, local | no finding |
| `claude/sxd-trial-3` b67710889 | whole solution | 89,845 / 0 / 10 (run 52808408593) |

## Partial and unreached statements

At the base 324 statements are unreached and 73 partly covered, over 57 commits. At the tip of trial 1 the lines that the slice wrote hold 1,189 covered, 29 partly covered and 52 unreached. The statements of one commit that share an account share a row; the text is that of the first.

DEAD: no source can reach it, by a proof in the commit, a refusal that comes earlier, or a list that is closed. GUARD: it fires only when the compiler has a bug. HANDLER: it needs an exception that no input raises. OUTSIDE: a host other than the compiler reaches it. NOT FOUND: live as far as we know, and no input reaches it. "In that run" marks a statement for which a program came later. "Half" means that one value of a condition is missing. Where no mutant, fact or program is named, the account is by reading.

"The suite runs it" is of the test suite at the base (ci-51), in full unless it says "in part". Nothing is said where the suite does no better than the recorder.

### Of the base

| Base statement | Text | Coverage | Commit | Account |
|---|---|---|---|---|
| `SemanticInfo.cs:2841-2842` | `var kvp` and 1 more | unreached; the suite runs them | A1 `3550090ae` | GUARD: the store of statements that a source generator makes; no input runs one, tests do. |
| `SemanticInfo.cs:2992-2993` | `return symbol;` and 1 more | unreached | A4 `65cedb666` | NOT FOUND: the second source (identifiers). It answered only for a symbol that no reference names; `SetIdentifierSymbol` records a reference beside it, unless the name has no span. Fact: `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn`. |
| `SemanticInfo.cs:1886-1887` | `AddClrType(constructorReference.Symbol?.ClrType);` and 1 more | unreached | A6 `b297208e2` | DEAD: an arm for a type that is nowhere recorded as the type of an expression; the proof is in the commit's message. |
| `SemanticBinding.cs:204-206, 231-233, 254-256, 275-277, 296-298, 311-313, 333-335, 391-393, 414-416, 427-429, 446-448, 468-470, 796-798` | `AssertNotFrozen("CodeGenInfo", symbol.Name);` and 38 more | unreached; the suite runs 26 of them | A2 `ab0713089` | GUARD: thirteen gates, each a brace, `AssertNotFrozen(...)` and a brace. A write to a frozen store is a bug of the compiler. The tests make each throw; the closing brace behind a throw is run by nothing. |
| `SemanticBinding.cs:707-708, 710-711, 713-714, 716-717, 719-720` | `var (stmt, path)` and 9 more | unreached | A3 `06ab1ec06` | DEAD in a program: five import tables that a file's own binding never holds, since they are written straight to the project's. Fact: `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue`, a case for each table. |
| `DualWriteAssertions.cs:160-163, 172-175, 189, 191-198, 200, 203-210, 212-213` | `throw new InvalidOperationException(` and 19 more | unreached; the suite runs them | A5 `305c12e1e` | GUARD: assertions that a symbol and the binding agree. No program breaks them; their own tests do. |
| `CodeGenInfoComputer.cs:1427-1434, 1468-1476, 1646-1654, 1721-1730, 1743-1750, 1870-1878, 2003-2010, 2014-2020` | `_diagnostics.AddError(` and 7 more | partial | C3 `56e15367b` | DEAD half: the `?.` of a position that is null. Every member and every statement that these eight reports name has one. |
| `ConstEligibility.cs:831-832` | `false` and 1 more | unreached | C7 `cb4444bc7` | NOT FOUND for the first (a chain of comparisons), DEAD for the second (another kind of node; the classifier asks only about operators). r1092 was added later and reaches the first at the tip (program run by hand, no coverage run). |
| `CodeGenInfoComputer.cs:519-527` | `SetCodeGenInfo(export, existing != null` | unreached | C8 `a1e8317c5` | NOT FOUND: the exported variable has its record already in every compile that was read. |
| `CodeGenInfoComputer.cs:670-674` | `if (isNetModule && symbol is VariableSymbol)` and 4 more | 4 unreached, 1 partial; the suite runs 1 of them | C8 `a1e8317c5` | NOT FOUND: a variable of a .NET module in the from-import speller. The general code gives the same name (proof in the message). |
| `CodeGenInfoComputer.cs:1677-1678, 1680-1681, 1683-1684, 1686-1687, 1689-1690, 1692-1693, 1695-1696` | `yield return (v.Name, NameCasing.ResolveField(v.Name, v.IsNameBacktickEscap...` and 13 more | unreached | C9 `27db249ca` | DEAD: seven arms (field, property, event, class, struct, enum, interface). The parser admits only functions and cases in a union. |
| `StaticStorageFacts.cs:109-111` | `requirement.IsImported && requirement.FilePath != null` | partial | C11 `ee43deab8` | DEAD half: an entry without a path. The one caller has handled a load entry and skipped a missing path before it asks. |
| `FunctoolsPartialHelper.cs:39-40` | `return false;` and 1 more | unreached | I2 `5afaea25e` | DEAD: the one caller hands over a field that is never null. |
| `FunctoolsPartialHelper.cs:97` | `if (fixedPositionalCount < 0 \|\| fixedPositionalCount > targetType.Parameter...` | partial | I2 `5afaea25e` | DEAD half: a negative count. The caller passes a length minus one after it has refused an empty argument list. |
| `OperatorValidator.cs:198-199` | `if (op is BinaryOperator.Equal or BinaryOperator.NotEqual)` and 1 more | 1 unreached, 1 partial | B5 `ddffd0434` | NOT FOUND: an `==` or `!=` over a type parameter that comes as far as the validator's own question. |
| `OperatorValidator.cs:207` | `if (constraint is TypeConstraint tc && tc.Type.Name.Contains("Comparable",...` | partial | B5 `ddffd0434` | NOT FOUND half: one value of the `&&`, an ordering over a type parameter whose constraint is no type. |
| `TypeChecker.Expressions.Operators.cs:2550` | `var symbol = udt.Symbol ?? (udt.Name != null ? _symbolTable.Lookup(udt.Name...` | partial | B6 `c99042c63` | DEAD half: a user type without a symbol and without a name. The look-up by name itself is reached. |
| `TypeInferenceService.cs:182` | `var symbol = udt.Symbol ?? (udt.Name != null ? _symbolTable.Lookup(udt.Name...` | partial | B6 `c99042c63` | DEAD half: the same. |
| `TypeInferenceService.cs:2234` | `if (symbol is TypeSymbol { TypeKind: TypeKind.Enum })` | partial | B6 `c99042c63` | NOT FOUND half: a type without a symbol whose name is no enum, or is one; no input gives both. |
| `TypeInferenceService.cs:1544, 1546, 1625, 1627, 1724, 1726, 1741, 1743` | `if (unpeeled != SemanticType.Unknown && unpeeled != SemanticType.Void)` and 7 more | 4 unreached, 4 partial | B2 `e43aca26d` | NOT FOUND: a producer of an unknown type or of `None`. r1081 and r1082 were added later for `__iter__` of a declared type (mutant B2.7); for the other arms no program is known. |
| `TypeInferenceService.cs:1732, 1736-1737` | `if (type is GenericType && TypeChecker.TryGetGenericHostCore(type, _symbolT...` and 1 more | partial | B2 `e43aca26d` | NOT FOUND half: a `__reversed__` of a constructed generic that is missing or names no producer. |
| `TypeChecker.Expressions.Literals.cs:873-875` | `if (TypeInferenceService.OperatorReceiverSymbol(viewType) is { } receiverSy...` | partial | B13 `7caf1a901` | DEAD half: the same, for a slice. |
| `TypeInferenceService.cs:1761` | `return operatorOverloads;` | unreached | B13 `7caf1a901` | DEAD: the chain is asked for `__getitem__` only, which is never filed in the operator table (mutant B13.3). |
| `TypeInferenceService.cs:1843-1845, 1880-1881` | `if (typeSymbol != null &&` and 1 more | partial | B13 `7caf1a901` | DEAD half: the same. |
| `IntegerConstantEvaluator.cs:134, 165-167, 180-182` | `return false;` and 6 more | 5 unreached, 2 partial | B15 `9e26ce2b4` | DEAD: an empty literal and a digit outside its base; the lexer refuses both (SPY0009, SPY0010, tried). |
| `BuiltinReturnTypeInference.cs:25` | `typeInference.InferHashType(argTypes[0]) ?? SemanticType.Unknown` | partial | Z1.6 `b276633a8` | DEAD half: `InferHashType` never answers null, so the fallback is never applied. |
| `GenericTypeInferenceService.cs:306` | `return okResult;` | unreached | B3 `964f2b597` | NOT FOUND in that run: a conflict in the ok half of a result type. r1084 was added later and reaches it (program run by hand). |
| `GenericTypeInferenceService.cs:351, 408, 753` | `return InferenceResult.Succeeded(new List<SemanticType>());` and 2 more | unreached | B3 `964f2b597` | NOT FOUND with 14 calls tried: a synthetic type parameter bound before, unequal counts of one definition, a constraint of no known kind. Each gave an empty success and gives null now. |
| `GenericTypeInferenceService.cs:515` | `return false;` | unreached | B3 `964f2b597` | NOT FOUND in that run: a call with an interface that the argument does not implement. r1085 was added later and reaches it (program run by hand). |
| `AsyncGuardedUseAnalyzer.cs:195-200` | `_info.GetExpressionType(receiver) switch` and 3 more | unreached; the suite runs 3 of them | E3 `0e67fe314` | NOT FOUND: an access whose member is not bound to an owner. It decides only whether an internal check runs (mutant E3-s1). Tests reach it, but not the null arm. |
| `ExceptHandlerReachability.cs:257` | `null` | unreached | E3 `0e67fe314` | NOT FOUND: a handler whose type is neither a user type nor a constructed generic. |
| `GenericTypeInferenceService.cs:857-859` | `if (own is Parser.Ast.TypeConstraint ownConstraint` | partial | E3 `0e67fe314` | NOT FOUND half: a type parameter whose own constraint is no type, or does not resolve, or does not satisfy; no input gives all. |
| `TypeChecker.Expressions.Literals.cs:873-875` | `if (TypeInferenceService.OperatorReceiverSymbol(viewType) is { } receiverSy...` | partial | E3 `0e67fe314` | DEAD half: the row of B13, which E3 changes again. |
| `TypeInferenceService.cs:788` | `if (dunder == null \|\| OperatorReceiverSymbol(left) is not { } leftSymbol)` | partial | E3 `0e67fe314` | NOT FOUND half: an operator without a dunder. |
| `TypeInferenceService.cs:1839` | `gt.GenericDefinition` | unreached | E3 `0e67fe314` | NOT FOUND: the indexer of a constructed generic. A generic host is answered earlier (mutant E3-s20). |
| `InitializerCycleValidator.cs:743-748` | `if ((info.GetDenotedType(receiver) ?? (info.IsTypeReference(receiver) ? inf...` and 2 more | 2 unreached, 1 partial; the suite runs them | E3 `0e67fe314` | NOT FOUND: a type as a receiver that is not a plain name. Tests reach it. The value is asked only where the member access has already answered (mutant E3-s22, 17 spellings). |
| `SemanticType.cs:1206` | `return CanonicalKey == other.CanonicalKey;` | unreached; the suite runs it | E6 `f47290790` | NOT FOUND: two different references to one generic function compared. A test reaches it. |
| `SemanticType.cs:1318-1324` | `if (other is null)` and 6 more | unreached; the suite runs 6 of them | E6 `f47290790` | DEAD in a program: `UnionType` is made only by the reader of the cache, from a `UnionType` written to it. A test reaches it. |
| `TypeChecker.Expressions.Access.Calls.Overloads.cs:275-276` | `if (typeParameters.Count == 0 \|\| typeParameters.Count != instantiation.Type...` and 1 more | 1 unreached, 1 partial | B4 `c3690692f` | DEAD: unequal counts. SPY0224 refuses them first and the type becomes unknown (mutants B4-6, B4-s15, B4-s16). |
| `TypeChecker.Expressions.Access.Calls.cs:4213-4214` | `if (typeParameters == null \|\| typeParameters.Count == 0 \|\| typeParameters.C...` and 1 more | 1 unreached, 1 partial | B4 `c3690692f` | DEAD: the same. |
| `TypeInferenceService.cs:890-891` | `if (typeParameters.Count == 0 \|\| typeParameters.Count != instantiation.Type...` and 1 more | 1 unreached, 1 partial | B4 `c3690692f` | DEAD: the same. |
| `StructRulesValidator.cs:122-125` | `var substitution = new Dictionary<string, SemanticType>();` and 5 more | unreached; the suite runs them | B4 `c3690692f` | NOT FOUND in that run: a struct that holds itself through a generic struct. r1102 was added later and reaches it (mutant B4-s12); tests did before. |
| `ImportResolver.ModuleLoading.cs:98-101, 371-374` | `_diagnostics.AddRootCauseError(importAlias.Name,` and 1 more | partial; the suite runs 1 of them | D1 `fe6990370` | OUTSIDE half: no path of the file under check. The command line and the project always set one; tests do not. |
| `ImportResolver.cs:212-217, 276-278` | `_diagnostics.AddError(` and 1 more | partial; the suite runs 1 of them | D1 `fe6990370` | OUTSIDE half: the same. |
| `ImportResolver.ModuleLoading.cs:38-42, 58-62, 279-283, 323-327` | `AddError(` and 3 more | partial | D2 `a5fcef5d5` | DEAD half: the `??` behind the span of an import's name. The parser always sets the span. |
| `ImportResolver.ModuleLoading.cs:783-786, 788-794` | `var functions = _moduleRegistry.GetModuleFunctions(moduleName);` and 13 more | unreached; the suite runs 4 of them | D4 `2b3470aa0` | DEAD in a program: a .NET namespace that is a loaded module class too. The framework and the library have none. The loop never turns even in a test, since a module with functions always has its class name set (mutant D4-7). |
| `ModuleLoader.cs:1457, 1484-1485` | `return fileName;` and 2 more | unreached | D5 `2b4845c04` | DEAD: a file without a directory, and an `__init__.spy` whose directory does not hold it. |
| `ImportResolver.cs:268-271` | `_diagnostics.AddWarning(message, span, line, column, _currentModulePath,` and 2 more | unreached | D8 `cf17b20fd` | DEAD: `AddWarning` has no caller. |
| `ModuleInfo.cs:43` | `ExportedSymbols.Types` | unreached | D8 `cf17b20fd` | DEAD: the property has no reader. |
| `ModuleLoader.cs:1591, 1595-1596` | `var cycleStartIndex = entries.FindIndex(e => e.ModulePath == cycleStartModu...` and 3 more | unreached | D8 `cf17b20fd` | NOT FOUND: the text of a cycle is made only where a file that was read a moment before is gone. Fact: `ModuleLoaderTests.LoadModule_ACycleWhoseFileIsGone_NamesTheFilesInTheOrderOfTheImports`. |
| `ModuleLoader.cs:789-790, 793-794` | `(nested ??= new List<TypeSymbol>()).Add(` and 1 more | partial; the suite runs them | D9 `2a0b8df09` | NOT FOUND half: one value of the `??=`, for a nested union and for a nested delegate. Tests hold both. |
| `ImportResolver.ModuleLoading.cs:551-552` | `if (moduleInfo.ExportedSymbols.TryGetValue(symbolName, out var importedSymbol)` | partial | D13 `5acb4b5dd` | DEAD half: a name that the module does not export; it is refused before. |
| `ModuleLoader.cs:1416-1422, 1427-1441` | `var merged = existing with` and 1 more | partial | D15 `42c801c34` | NOT FOUND half: one value among the `\|\|`, `?:` and `Any` of each initialiser. The first and the joined event are both made. |
| `NameResolver.Members.cs:54, 81` | `if (existingSymbol is FunctionSymbol && existingSymbol.DeclarationSpan == f...` and 1 more | partial; the suite runs 1 of them | G14 `70975a893` | NOT FOUND half: one value of the `&&`, and of the `==` over spans that may be null. Every parsed function has a span. |
| `PrimitiveCatalog.cs:196` | `return 0;` | unreached | H1 `1124573b9` | DEAD: a priority for `void`; the table is asked only for numbers. |
| `PrimitiveCatalog.cs:210-212` | `31` and 2 more | unreached; the suite runs them | H1 `1124573b9` | NOT FOUND: a `ushort`, a `short` or a `byte` beside a float or a decimal (two integers never reach the table). Tests run all three. |
| `PrimitiveCatalog.cs:214` | `0` | unreached | H1 `1124573b9` | DEAD: the priority of a type that is no number. |
| `PrimitiveCatalog.cs:288-291, 295-296` | `SemanticType.SByte` and 5 more | unreached | H1 `1124573b9` | DEAD: two small integers promote to `int32`, so no small integer is ever the promoted type; nor is a type without a CLR type. |
| `ConstEligibility.cs:803` | `if (info != null && IsIntegerKind(info))` | partial | B14 `83ca6fede` | NOT FOUND half: a declared type that the catalog does not know. |
| `IntegerConstantEvaluator.cs:119` | `return null;` | unreached | B14 `83ca6fede` | DEAD: the parser refuses a const without a value (SPY0104). |
| `IntegerPowerRules.cs:52-53` | `if (leftInfo == null \|\| rightInfo == null)` and 1 more | 1 unreached, 1 partial | B14 `83ca6fede` | DEAD: `IsInteger` has answered a line earlier. |
| `PrimitiveCatalog.cs:381-382` | `if ((from.Kind is NumericKind.SignedInteger or NumericKind.UnsignedInteger) &&` | partial | B14 `83ca6fede` | NOT FOUND half: an integer beside something that is no integer. |
| `PrimitiveCatalog.cs:420-421, 423-424` | `if (from.ClrType == typeof(char) &&` and 1 more | unreached; the suite runs them in part | B14 `83ca6fede` | DEAD in a program: `CanExplicitlyConvert` has no caller in the compiler. Tests: `PrimitiveCatalogTests.CanExplicitlyConvert_ReturnsExpectedResult`. |
| `TypeInferenceService.cs:2019` | `return IntegerPowerRules.Classify(left, right)?.ResultType ?? ApplyIntegerF...` | partial | B14 `83ca6fede` | DEAD half: the answer is null only for a pair that is not two integers. |
| `TypeResolver.cs:841` | `}` | unreached | F14a `d57bf74e4` | DEAD: the closing brace behind a CLR type that no semantic type names. The catalog holds none. |
| `BuiltinRegistry.cs:200` | `continue;` | unreached | H5 `8c3250975` | DEAD: the skip is never the reason. Mutant H5.c registers the skipped rows too and is seen. |
| `CachedModuleDiscovery.cs:301-306` | `if (typeKind == TypeKind.Delegate && clrType != null)` and 5 more | 5 unreached, 1 partial | H2 `0cd96dfb8` | NOT FOUND: a delegate of a referenced library. Fact: `LibraryReferenceMatrixTests.ADelegateOfAReferencedLibrary_IsImportable_ColdAndWarm`. |
| `BuiltinRegistry.cs:1237-1241` | `var kind = clrType.IsInterface ? TypeKind.Interface` | partial; the suite runs it | H2 `0cd96dfb8` | NOT FOUND half: a kind that the closed list of builtins does not have. Tests run it. |
| `BuiltinRegistry.cs:932-942` | `signature.Parameters.Add(new ParameterSignature` | partial | H3 `b8221922c` | DEAD half: a parameter without a name. |
| `BuiltinRegistry.cs:1006-1007, 1012-1013, 1015-1017` | `if (value == null \|\| value == DBNull.Value)` and 6 more | 6 unreached, 1 partial | H3 `b8221922c` | DEAD: the defaults of the methods of `str` in Core are texts, integers and null. `OverloadIndexBuilder.ConvertDefaultValue`, which stays, has the same eight arms (read). |
| `BuiltinRegistry.cs:550, 555` | `if (typeParams.Count == 0 \|\| clrSource is not { IsGenericTypeDefinition: tr...` and 1 more | 1 unreached, 1 partial | H4 `9fd619f3a` | DEAD: the registry is built once from a closed list, and no row has other counts. |
| `BuiltinRegistry.cs:815, 822` | `methods.Add(MakeParseMethod(SemanticType.Int));` and 1 more | unreached | H6 `d3b8a1d9e` | DEAD: the registry is built once, and the list is empty there. |
| `ModuleRegistry.cs:206-209, 211-214, 230-233, 235-238, 258, 262-263` | `catch (KeyNotFoundException ex)` and 18 more | unreached | H8 `fb2e4b23c` | HANDLER of an exception that no input raises. |
| `ModuleRegistry.cs:450, 486, 605, 618` | `continue;` and 3 more | 3 unreached, 1 partial | H10 `583b065d8` | DEAD: every caller passes a type, a generic type has arguments, and the bridge never answers null. |
| `TypeChecker.Expressions.Access.cs:3535-3539` | `var fieldSymbol = ModuleRegistry.CreateTypeSymbolFromClrType(fieldType);` and 4 more | unreached | H10 `583b065d8` | NOT FOUND: a field of a submodule that is a .NET type. No field of a module that can be loaded has such a name. |
| `ProtocolMembership.cs:204-205, 233-235, 237-238` | `if (symTableType.ClrType is { IsGenericTypeDefinition: true } openDef` and 2 more | partial; the suite runs 2 of them | H12 `407818f3e` | NOT FOUND half: a definition that is not generic, or has another count. Tests hold two of the three. |
| `ProtocolMembership.cs:214` | `return true;` | unreached | H12 `407818f3e` | NOT FOUND: a closed form that has the protocol where the open one has not. None in 440 definitions of .NET, Core and Stdlib (mutant H12.a). |
| `ProtocolMembership.cs:248-250, 253-254` | `catch (ArgumentException)` and 4 more | unreached; the suite runs them | H12 `407818f3e` | HANDLER: arguments that a constraint forbids. Tests reach it. |
| `ProtocolMembership.cs:307` | `return true;` | unreached | H13 `dea16172e` | NOT FOUND: a `Sharpy.Iterator` that is no `IEnumerable`. The twelve types below it all are (mutant H13.m). |
| `ProtocolMembership.cs:355, 360, 368` | `return true;` and 2 more | unreached; the suite runs 1 of them | H13 `dea16172e` | NOT FOUND in that run: an `IDictionary`, a type with a generic `IDictionary` below it, a type with an `IReadOnlyDictionary` below it. r1114 was added later for the first two; `ProtocolMembershipTests.AnInterfaceBelowIReadOnlyDictionary_HasGetItem_AndNoSetItem` for the third. |
| `ProtocolMembership.cs:410-412, 417` | `if (HasClrProtocolInterface(clrType, SharpyProtocolInterfaces.BoolConvertib...` and 3 more | unreached; the suite runs 1 of them | H13 `dea16172e` | DEAD in a program: nothing in the product asks `__bool__` or `__reversed__` here. A test asks `__reversed__`. |
| `BuiltinReturnTypeInference.cs:269-274` | `return new GenericType` and 1 more | unreached; the suite runs them | H14 `82b0d3cd6` | DEAD in a program: `map` of a generic function is refused (SPY0335) before. A test reaches it. |
| `SelfTypeAnalysis.cs:21` | `g.TypeArguments.Any(ContainsSelfAnywhere)` | partial; the suite runs it | F9 `5ecea5e8a` | NOT FOUND half: one part of the expression. Which one was not looked into; tests run both. |
| `SelfTypeAnalysis.cs:26` | `f.ParameterTypes.Any(ContainsSelfAnywhere) \|\| ContainsSelfAnywhere(f.Return...` | partial | F9 `5ecea5e8a` | NOT FOUND half in that run: one part of the expression; the tests leave it too. r1104 was added later for a `Self` in a function type (mutant F9.a); whether it closes this half was not measured. |
| `GenericInstantiationWalker.cs:413` | `return baseRef.ResolvedTypeArguments;` | unreached; the suite runs it | F7 `ba5b6a35b` | NOT FOUND: a base whose arguments were resolved before. A test reaches it. |
| `SynthesizedInterfaceReader.cs:55` | `return iface.ResolvedTypeArguments.ToArray();` | unreached | F7 `ba5b6a35b` | DEAD: a synthesized reference is made from annotations only (mutant F7.e). |
| `GenericInstantiationWalker.cs:84` | `continue;` | unreached; the suite runs it | F8 `17cf03eb5` | NOT FOUND: an interface whose arguments cannot be converted. A test reaches it. |
| `GenericInstantiationWalker.cs:91` | `continue;` | unreached | F8 `17cf03eb5` | NOT FOUND in that run: an interface met twice. r1085 was added later and reaches it (program run by hand). |
| `GenericInstantiationWalker.cs:107` | `continue;` | unreached | F8 `17cf03eb5` | NOT FOUND: a base met twice. |
| `GenericReferenceResolver.cs:342, 422` | `return true;` and 1 more | unreached | F1 `a44e2ef6f` | NOT FOUND: a written type argument that breaks the constraint of a module's function, and one that breaks a method's. |
| `GenericReferenceResolver.cs:826-836, 864-868` | `parameters.Add(new ParameterSymbol` and 1 more | partial | F11 `918a7929d` | DEAD half: a parameter without a name. |
| `GenericReferenceResolver.cs:1197-1202` | `AddError(` | partial | F12 `5fc66de4b` | DEAD half: a refusal without a text. `Failed` always sets one. |
| `TypeResolver.cs:960-961` | `AddError("Function type requires at least a return type", annotation.LineSt...` | unreached | F12 `5fc66de4b` | DEAD: `function` without arguments; the type is refused before (SPY0202, tried). |
| `TypeResolver.cs:133-135` | `alias.TypeAnnotation != null` | partial | F6 `dc8ca72fd` | DEAD half: an alias without a body. The parser gives an alias exactly one. |
| `TypeResolver.cs:1120-1123, 1281-1282` | `AddError($"Type alias '{aliasSymbol.Name}' has no type definition",` and 4 more | unreached; the suite runs 3 of them | F6 `dc8ca72fd` | DEAD in a program: the same. Tests build such a tree for the plain alias, none for the generic one. |
| `TypeResolver.cs:472-474` | `if (typeSymbol?.ClrArityGroup is { } importArityGroup` | partial | F18 `077484ad7` | DEAD half: the test of the count is always true there (proof in the message). |
| `TypeResolver.cs:1029-1032` | `if (!escaped` | partial | F18 `077484ad7` | NOT FOUND half: one value of the four tests, among them a static class under a builtin's name. |
| `NameResolver.Members.cs:709-710, 716-717` | `AddError($"Type alias '{typeAlias.Name}' must have a type",` and 1 more | unreached | G7 `f218e768b` | DEAD: the parser gives an alias exactly one body. |
| `InheritanceResolver.cs:194` | `if (found != null && _symbolTable.TryDefine(found))` | partial | G10 `2d1b4d121` | NOT FOUND half: a missing interface that no loaded module has, or that is defined already. |
| `InheritanceResolver.cs:222-226` | `var mod` and 4 more | unreached | G10 `2d1b4d121` | DEAD: the global scope never holds a module (mutant G10.d, a control that throws). |
| `FunctionBlockBindings.cs:89` | `Add(decoratedDef.Name, blockKind ?? TopLevel, decoratedDef.NameLineStart);` | unreached | G11 `215b2abec` | DEAD: the parser wraps no function in a `DecoratedStatement`. |
| `FunctionBlockBindings.cs:94` | `Add(alias.Name, blockKind ?? TopLevel, alias.NameLineStart > 0 ? alias.Name...` | partial | G11 `215b2abec` | DEAD half: an alias without the line of its name. |
| `FunctionBlockBindings.cs:163-165, 167-168` | `foreach` and 7 more | unreached | G11 `215b2abec` | DEAD: a target in brackets or parentheses. The parser turns both into a tuple or the name. |
| `ReplSession.cs:542, 545-546, 548-550` | `switch (target)` and 8 more | unreached; the suite runs them | G11 `215b2abec` | OUTSIDE: the prompt. Tests reach it. |
| `ReplSession.cs:552-554, 556-558` | `foreach` and 11 more | unreached | G11 `215b2abec` | Not dead: `fill(out (x))` or `fill(out [x])` at the prompt gets here. `StoreTargetParts` has both arms, and base and tip print the same (local, verify pass 2). |
| `ReplSession.cs:560-562` | `foreach` and 5 more | unreached; the suite runs them | G11 `215b2abec` | OUTSIDE: the prompt. Tests reach it. |
| `NameResolver.Declarations.cs:683-684` | `System.Collections.Immutable.ImmutableArray<Decorator>.Empty` and 1 more | unreached | G17 `6438d1417` | DEAD: an alias has left the one caller before, and there is no eighth kind of nested declaration. |
| `SemanticAnalysisException.cs:9` | `base(message)` and 2 more | unreached | R1 `1c49629cb` | RULED OUT by the owner: the abort after too many errors. |
| `FileCompilationPipeline.cs:188-190` | `catch (SemanticAnalysisException)` and 2 more | unreached | R1 `1c49629cb` | RULED OUT: the same. |
| `ProjectCompiler.Phases.cs:963, 965-966, 969-974, 977-979` | `fileMetrics.EndPhase();` and 11 more | unreached | R1 `1c49629cb` | RULED OUT: the same. |
| `SemanticBinding.cs:241, 285, 306, 318` | `_clrBaseOverrides.ContainsKey(symbol)` and 3 more | unreached | R1 `1c49629cb` | RULED OUT: public questions without a caller in the product. |
| `SemanticInfo.cs:2070-2072, 2111` | `return _bracketAttributeResolvedNamespaces.TryGetValue(decorator, out var n...` and 3 more | unreached | R1 `1c49629cb` | RULED OUT: the same. |
| `TypeChecker.Utilities.cs:2784-2785` | `throw new SemanticAnalysisException("Type checking failed with too many err...` and 1 more | unreached | R1 `1c49629cb` | RULED OUT: the same. |

### Of the tip

Of the tip of trial 1, a896a0650, with its line numbers. The repairs of trial 2, and the later forms of X8 and E5, came after that run. "The suite" is that of ci-52.

| Tip statement | Text | Coverage | Commit | Account |
|---|---|---|---|---|
| `OverloadIndexBuilder.cs:485` | `return attribute.ConstructorArguments.Count > 0 ? attribute.ConstructorArgu...` | partial | H3 | DEAD half: a Core attribute without an argument. |
| `AsyncGuardedUseAnalyzer.cs:195` | `TypeUtils.DeclarationOf(_info.GetExpressionType(receiver))` | unreached | E3 | As the base row of E3. The suite runs it. |
| `CodeGenInfoComputer.cs:438-439` | `if (requirement.FilePath is not { } path` | partial | C11 | DEAD half: as the base row of C11. |
| `CodeGenInfoComputer.cs:507-515` | `SetCodeGenInfo(export, existing != null` | unreached | C8 | As the base row of C8. |
| `ConstEligibility.cs:817-818` | `false` and 1 more | unreached | C7 | As the base row of C7. r1092 reaches 817; 818 is dead. |
| `DualWriteAssertions.cs:167-168, 180-185, 189-194` | `AssertVariableTypeMaterialized(semanticBinding, field, typeSymbol);` and 9 more | 8 unreached, 2 partial | A5 | GUARD: as the base rows of A5. The suite runs them. |
| `FunctionBlockBindings.cs:89, 94` | `Add(decoratedDef.Name, blockKind, decoratedDef.NameLineStart);` and 1 more | 1 unreached, 1 partial | G11 | DEAD: as the base rows of G11. |
| `GenericReferenceResolver.cs:674-678` | `var remedy = extends.Count == 0` | partial | F2 | NOT FOUND half: a member that extends nothing at all. |
| `GenericReferenceResolver.cs:767-777` | `parameters.Add(new ParameterSymbol` | partial | F11 | DEAD half: a parameter without a name. |
| `GenericReferenceResolver.cs:1081-1083` | `AddError(` | partial | F12 | DEAD half: a refusal without a text. |
| `GenericTypeInferenceService.cs:324, 381, 474, 687` | `return null;` and 3 more | unreached | B3 | As the base rows of B3: null for an empty success. r1085 reaches 474. |
| `GenericTypeInferenceService.cs:791-793` | `if (own is Parser.Ast.TypeConstraint ownConstraint` | partial | E3 | As the base row of E3. |
| `ImportResolver.ModuleLoading.cs:38-39, 204-205` | `AddError(redirect.ModuleMessage, importAlias.LineStart, importAlias.ColumnS...` and 1 more | partial | D2 | DEAD half: the `??` of a span, as at the base. |
| `ImportResolver.ModuleLoading.cs:604-605` | `foreach` and 4 more | unreached | D4 | DEAD in a program: as the base row of D4. |
| `ImportResolver.cs:257` | `_currentModulePath != null ? $" (in {Path.GetFileName(_currentModulePath)})...` | partial | D1 | OUTSIDE half: as the base rows of D1; one place in place of four. |
| `IntegerConstantEvaluator.cs:117` | `if (initializer == null \|\| !Registry.PrimitiveCatalog.IsInteger(declaredType))` | partial | B14 | DEAD half: a const without a value. |
| `IterableElementDecider.cs:115` | `return element == SemanticType.Unknown \|\| element == SemanticType.Void ? nu...` | partial | B2 | NOT FOUND half in that run: an element that is unknown or none, one place in place of five. r1081 and r1082 were added later. |
| `ModuleLoader.cs:1208, 1212` | `var cycleStartIndex = entries.IndexOf(cycleStartModule);` and 1 more | unreached | D8 | NOT FOUND: as the base row of D8, with its fact. |
| `NameResolver.Members.cs:62, 74-77, 89` | `if (existingSymbol is FunctionSymbol && existingSymbol.DeclarationSpan == f...` and 4 more | 3 unreached, 2 partial | G14 | DEAD: functions are entered before every other name, so the other declaration makes the report; and a span is never null. Fact: `NameResolverTests.AFunctionOverAVariable_IsRefusedAndLeavesTheVariable`. |
| `NameResolver.Members.cs:529, 535-536` | `AddError($"Type alias '{typeAlias.Name}' must have a type", typeAlias, code...` and 1 more | unreached | G7 | DEAD: the parser gives an alias exactly one body. |
| `ProtocolMembership.cs:205` | `return true;` | unreached | H12 | NOT FOUND: as the base row of H12. |
| `ProtocolMembership.cs:217-219, 268-270` | `var resolvedDef = generic.ClrOriginTypeName is { Length: > 0 } originName` and 2 more | 1 unreached, 2 partial | H12 | NOT FOUND, whole or half: a definition that is not generic, or has another count. The suite runs it. |
| `ProtocolMembership.cs:349, 351, 353` | `return HasClrProtocolInterface(clrType, SharpyProtocolInterfaces.BoolConver...` and 2 more | unreached | H13 | DEAD in a program: `__bool__`, `__reversed__` and a dunder without an arm; nothing in the product asks them here. The suite asks `__reversed__`. |
| `BuiltinRegistry.cs:836-846` | `signature.Parameters.Add(new ParameterSignature` | partial | H3 | DEAD half: a parameter without a name. |
| `BuiltinReturnTypeInference.cs:242` | `return IteratorOf(genFuncType.FunctionSymbol.ReturnType);` | unreached | H14 | DEAD in a program: as the base row of H14. |
| `ModuleRegistry.cs:229, 233-234` | `return new List<T>();` and 2 more | unreached | H8 | HANDLER: one in place of three. |
| `PrimitiveCatalog.cs:247` | `return TypeResolver.ClrTypeToSemanticType(promoted.ClrType) ?? SemanticType...` | partial | H1 | DEAD half: a promoted type that no semantic type names. |
| `PrimitiveCatalog.cs:367, 369` | `if (from.ClrType == typeof(char) && IsIntegerKind(to))` and 1 more | unreached | B14 | DEAD in a program: as the base row of B14. |
| `Scope.cs:112` | `bool reassigns = existing is VariableSymbol { IsConstant: false } && symbol...` | partial | E9 | NOT FOUND half: a variable over a constant, a constant over a variable. Fact: `ScopeUpdateShadowingTests.Define_AVariableAndAConstantOfOneName_ThrowsAndLeavesTheFirst`. |
| `SemanticBinding.cs:152, 736` | `ThrowFrozen(storeName, symbol.Name);` and 1 more | unreached | A2 | GUARD: one throw in place of thirteen. The tests reach it; the coverage tool counts it in part there, since nothing runs behind a throw. |
| `SemanticInfo.cs:2781-2783` | `DeclaredAt(_symbolReferences.Keys, name, line, column)` | partial | A4 | NOT FOUND half: as the base row of A4. |
| `SemanticType.cs:1281` | `SameCanonicalKey(other)` | unreached | E6 | DEAD in a program: as the base row of E6. |
| `TypeChecker.Expressions.Access.Calls.cs:4185-4187` | `typeParameters is { Count: > 0 } && typeParameters.Count == typeArguments.C...` | partial | B4 | DEAD half: unequal counts, or no type parameters. |
| `TypeChecker.Expressions.Access.cs:3518` | `subModule.Exports.Add(fieldName, ModuleRegistry.CreateTypeSymbolFromClrType...` | unreached | H10 | NOT FOUND: as the base row of H10. |
| `TypeInferenceService.cs:690` | `if (dunder == null \|\| TypeUtils.DeclarationOf(left) is not { } leftSymbol)` | partial | E3 | NOT FOUND half: an operator without a dunder. |
| `TypeInferenceService.cs:2011` | `var symbol = udt.Symbol ?? (udt.Name != null ? symbolTable.Lookup(udt.Name)...` | partial | B6 | DEAD half: a type without a symbol and without a name. |
| `TypeResolver.cs:130, 201-203, 987-989, 1136` | `ResolveAliasBody(alias) ?? SemanticType.Unknown` and 4 more | 3 unreached, 2 partial | F6 | DEAD, whole or half: an alias without a body. The suite builds one for the plain alias. |
| `TypeResolver.cs:878-879` | `AddError("Function type requires at least a return type",` | unreached | F12 | DEAD: `function` without arguments. |
| `TypeResolver.cs:944-947` | `if (!escaped` | partial | F18 | NOT FOUND half: as the base row of F18. |
| `InitializerCycleValidator.cs:743` | `var named = info.GetDenotedType(receiver) ?? (info.IsTypeReference(receiver...` | partial | E3 | NOT FOUND half: as the base row of E3. The suite holds both halves. |
| `StructRulesValidator.cs:122-123` | `return StructHolds(` | unreached | B4 | NOT FOUND in that run: r1102 was added later and reaches it; the suite does too. |
| `ReplSession.cs:543-545` | `if (InitializerCycleValidator.StoreTargetParts(target) is { } parts)` and 2 more | unreached | G11 | OUTSIDE: the prompt. The suite runs it, 545 in part. |

## Report sites and branches of the 103 files

A *report site* is a line that calls `AddError`, `AddWarning`, `AddInfo` or another method that puts a diagnostic into a bag; the 103 files have 113. Full / in part / not run.

Before: 6cfe47c62 without a program of this slice (ci-1, 45,171 inputs). Now: the same product code with the recorder b762794e2 (ci-49, 45,672 inputs, 18,168 units). The programs r1074 to r1118 came later and are not counted, so "now" is a lower bound of what the recorder runs today.

| File | Sites before | Sites now | Ranges before | Ranges now |
|---|---|---|---|---|
| `AstPositionIndex.cs` | - | - | 0 / 0 / 75 | 0 / 0 / 75 |
| `AsyncGuardedUseAnalyzer.cs` | - | - | 109 / 7 / 37 | 124 / 5 / 24 |
| `AugmentedCollectionAssignment.cs` | - | - | 14 / 1 / 1 | 14 / 1 / 1 |
| `BuiltinNameShadowing.cs` | - | - | 30 / 2 / 1 | 32 / 1 / 0 |
| `BuiltinUnionCaseReservation.cs` | - | - | 4 / 0 / 0 | 4 / 0 / 0 |
| `CallableReferenceLowering.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `ClrBaseOverrideDetector.cs` | - | - | 32 / 1 / 8 | 32 / 1 / 8 |
| `ClrMemberCache.cs` | - | - | 38 / 0 / 46 | 38 / 0 / 46 |
| `ClrSignatureKey.cs` | - | - | 15 / 2 / 1 | 15 / 2 / 1 |
| `CodeGenInfo.cs` | - | - | 7 / 0 / 0 | 7 / 0 / 0 |
| `CodeGenInfoComputer.cs` | 4 / 7 / 7 | 9 / 9 / 0 | 909 / 32 / 73 | 953 / 32 / 29 |
| `CoercionPossibility.cs` | - | - | 59 / 4 / 4 | 62 / 3 / 2 |
| `Collections/SymbolDictionary.cs` | - | - | 0 / 0 / 12 | 0 / 0 / 12 |
| `Collections/SymbolSet.cs` | - | - | 0 / 0 / 18 | 0 / 0 / 18 |
| `ConstEligibility.cs` | - | - | 293 / 20 / 27 | 307 / 18 / 15 |
| `ConstructorReferenceLowering.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `DataclassSynthesis.cs` | - | - | 91 / 1 / 3 | 91 / 1 / 3 |
| `DualWriteAssertions.cs` | - | - | 53 / 1 / 54 | 67 / 1 / 40 |
| `ErrorRecoveryReason.cs` | - | - | 8 / 0 / 1 | 8 / 0 / 1 |
| `ExceptHandlerReachability.cs` | - | - | 123 / 7 / 7 | 128 / 4 / 5 |
| `ExecutionOrderAnalyzer.cs` | - | - | 57 / 2 / 3 | 62 / 0 / 0 |
| `FeatureGateChecker.cs` | 2 / 0 / 0 | 2 / 0 / 0 | 25 / 6 / 2 | 25 / 6 / 2 |
| `FormatSpecGrammar.cs` | - | - | 7 / 0 / 0 | 7 / 0 / 0 |
| `FormatTemplateGrammar.cs` | - | - | 110 / 5 / 10 | 125 / 0 / 0 |
| `FromImportBoundName.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `FunctionBlockBindings.cs` | - | - | 105 / 4 / 16 | 107 / 4 / 14 |
| `FunctoolsPartialHelper.cs` | - | - | 30 / 2 / 4 | 33 / 1 / 2 |
| `FunctoolsPartialSpec.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `GatedConstruct.cs` | - | - | 6 / 0 / 0 | 6 / 0 / 0 |
| `GenericInstantiationWalker.cs` | - | - | 224 / 3 / 13 | 227 / 1 / 12 |
| `GenericReferenceResolver.cs` | 8 / 1 / 1 | 9 / 1 / 0 | 423 / 5 / 16 | 431 / 5 / 8 |
| `GenericTypeInferenceService.cs` | - | - | 339 / 5 / 30 | 349 / 4 / 21 |
| `ImplicitConversions.cs` | - | - | 36 / 6 / 0 | 37 / 5 / 0 |
| `ImportBinding.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `ImportResolver.Helpers.cs` | - | - | 10 / 0 / 9 | 10 / 0 / 9 |
| `ImportResolver.ModuleLoading.cs` | 2 / 12 / 5 | 5 / 14 / 0 | 414 / 17 / 41 | 429 / 19 / 24 |
| `ImportResolver.Requirements.cs` | - | - | 48 / 7 / 3 | 49 / 7 / 2 |
| `ImportResolver.Symbols.cs` | 3 / 0 / 0 | 3 / 0 / 0 | 155 / 10 / 15 | 165 / 8 / 7 |
| `ImportResolver.cs` | 1 / 1 / 1 | 1 / 1 / 1 | 59 / 8 / 8 | 59 / 8 / 8 |
| `InheritanceResolver.cs` | - | - | 129 / 4 / 20 | 138 / 4 / 11 |
| `IntegerConstantEvaluator.cs` | - | - | 72 / 2 / 6 | 72 / 2 / 6 |
| `IntegerPowerRules.cs` | - | - | 12 / 3 / 2 | 12 / 3 / 2 |
| `InterfaceInstantiationGate.cs` | 1 / 0 / 0 | 1 / 0 / 0 | 86 / 0 / 6 | 87 / 0 / 5 |
| `InterfaceReference.cs` | - | - | 6 / 0 / 0 | 6 / 0 / 0 |
| `IterableElementDecider.cs` | - | - | 15 / 2 / 2 | 15 / 2 / 2 |
| `LiteralDerivation.cs` | - | - | 71 / 1 / 3 | 73 / 0 / 2 |
| `LocalBindingLedger.cs` | - | - | 14 / 0 / 0 | 14 / 0 / 0 |
| `LocalNameAllocator.cs` | - | - | 128 / 0 / 1 | 128 / 0 / 1 |
| `LoopTransferTarget.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `ModuleExports.cs` | - | - | 64 / 2 / 15 | 64 / 2 / 15 |
| `ModuleInfo.cs` | - | - | 8 / 0 / 1 | 8 / 0 / 1 |
| `ModuleLoader.cs` | 0 / 0 / 4 | 0 / 0 / 4 | 538 / 15 / 114 | 601 / 16 / 50 |
| `ModuleResolver.cs` | - | - | 125 / 3 / 37 | 151 / 1 / 13 |
| `N6Declaration.cs` | - | - | 5 / 0 / 11 | 5 / 0 / 11 |
| `NameResolver.Declarations.cs` | 9 / 0 / 0 | 9 / 0 / 0 | 255 / 0 / 3 | 255 / 0 / 3 |
| `NameResolver.Members.cs` | 9 / 0 / 3 | 9 / 0 / 3 | 344 / 9 / 15 | 348 / 9 / 11 |
| `NameResolver.cs` | 13 / 0 / 1 | 14 / 0 / 0 | 503 / 8 / 10 | 514 / 6 / 1 |
| `NotIterableDiagnostic.cs` | - | - | 4 / 0 / 0 | 4 / 0 / 0 |
| `OperatorSite.cs` | - | - | 12 / 2 / 1 | 12 / 2 / 1 |
| `PackageResolver.cs` | - | - | 0 / 0 / 107 | 0 / 0 / 107 |
| `PendingOverloadSelection.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `PrimitiveConversionResolver.cs` | - | - | 13 / 0 / 0 | 13 / 0 / 0 |
| `ProtocolMembership.cs` | - | - | 160 / 8 / 23 | 163 / 8 / 20 |
| `Registry/BuiltinRegistry.cs` | - | - | 537 / 9 / 47 | 537 / 9 / 47 |
| `Registry/BuiltinReturnTypeInference.cs` | - | - | 125 / 8 / 4 | 125 / 8 / 4 |
| `Registry/ModuleRegistry.cs` | 0 / 0 / 4 | 2 / 0 / 2 | 267 / 4 / 92 | 309 / 4 / 50 |
| `Registry/OperatorRegistry.cs` | - | - | 44 / 1 / 4 | 44 / 1 / 4 |
| `Registry/PrimitiveCatalog.cs` | - | - | 176 / 5 / 26 | 178 / 4 / 25 |
| `Registry/ProtocolRegistry.cs` | - | - | 34 / 0 / 16 | 34 / 0 / 16 |
| `RuntimeCheckedRead.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| `Scope.cs` | - | - | 123 / 2 / 19 | 128 / 1 / 15 |
| `ScopedTypeChecker.cs` | - | - | 0 / 0 / 11 | 0 / 0 / 11 |
| `ScopedValue.cs` | - | - | 7 / 0 / 0 | 7 / 0 / 0 |
| `SelfTypeAnalysis.cs` | - | - | 9 / 3 / 6 | 10 / 3 / 5 |
| `SemanticBinding.cs` | - | - | 239 / 6 / 75 | 243 / 5 / 72 |
| `SemanticInfo.cs` | - | - | 1291 / 20 / 35 | 1292 / 19 / 35 |
| `SemanticType.cs` | - | - | 506 / 7 / 89 | 513 / 6 / 83 |
| `SemanticTypeWalker.cs` | - | - | 39 / 0 / 2 | 39 / 0 / 2 |
| `SharpyReceiverSpelling.cs` | - | - | 63 / 0 / 5 | 66 / 0 / 2 |
| `StaticStorageFacts.cs` | - | - | 34 / 1 / 0 | 34 / 1 / 0 |
| `Symbol.cs` | - | - | 245 / 2 / 7 | 245 / 2 / 7 |
| `SymbolMemberCollections.cs` | - | - | 63 / 1 / 30 | 63 / 1 / 30 |
| `SymbolTable.cs` | - | - | 325 / 2 / 61 | 325 / 2 / 61 |
| `SynthesisAnalyzer.cs` | - | - | 92 / 2 / 3 | 92 / 2 / 3 |
| `SynthesizedInterfaceReader.cs` | - | - | 32 / 1 / 1 | 32 / 1 / 1 |
| `TrueDivisionRules.cs` | - | - | 54 / 10 / 12 | 60 / 9 / 7 |
| `TypeAnnotationHelper.cs` | - | - | 11 / 0 / 1 | 11 / 0 / 1 |
| `TypeAnnotationKey.cs` | - | - | 43 / 1 / 0 | 43 / 1 / 0 |
| `TypeBodyMembership.cs` | - | - | 75 / 0 / 0 | 75 / 0 / 0 |
| `TypeHierarchyService.cs` | - | - | 227 / 2 / 2 | 227 / 2 / 2 |
| `TypeInferenceService.cs` | - | - | 927 / 40 / 84 | 958 / 31 / 62 |
| `TypeNarrowingContext.cs` | - | - | 79 / 1 / 16 | 79 / 1 / 16 |
| `TypeResolver.cs` | 10 / 0 / 4 | 12 / 0 / 2 | 586 / 5 / 35 | 613 / 3 / 10 |
| `TypeSubstitution.cs` | - | - | 20 / 0 / 2 | 20 / 0 / 2 |
| `TypeUtils.cs` | - | - | 27 / 0 / 52 | 27 / 0 / 52 |
| `UnresolvedSynthesizedInterface.cs` | - | - | 1 / 0 / 0 | 1 / 0 / 0 |
| **All** | 62 / 21 / 30 | 76 / 25 / 12 | 12706 / 350 / 1652 | 13124 / 308 / 1276 |

7 files hold no range at all: `AnnotationPosition.cs`, `DunderNames.cs`, `IGlobalSymbolTable.cs`, `ITypeInfo.cs`, `ListBackingKind.cs`, `PatternCoverage.cs`, `SelfInterfaceBridgeSpec.cs`.

### Report sites that are left

| Site | Left | Account |
|---|---|---|
| `CodeGenInfoComputer.cs` 1139, 1427, 1468, 1646, 1721, 1743, 1870, 2003, 2014 | part | DEAD half: the `?.` of a position. Every member and statement named there has one. |
| `GenericReferenceResolver.cs` 1197 | part | DEAD half: a refusal without a text; `Failed` always sets one. |
| `ImportResolver.ModuleLoading.cs` 38, 58, 98, 117, 168, 227, 237, 279, 323, 371, 512, 532, 543, 554 | part | DEAD half: the `??` behind the span of an import's name, which the parser always sets; in 98 and 371 OUTSIDE half: no path of the file under check. |
| `ImportResolver.cs` 212 | part | OUTSIDE half: no path of the file under check. |
| `ImportResolver.cs` 269 | not run | DEAD: `AddWarning` has no caller. D8 deletes it. |
| `ModuleLoader.cs` 81 | not run | HANDLER: the stub of a module that was parsed a moment ago; building it does not throw. |
| `ModuleLoader.cs` 117 | not run | DEAD in a program: the resolver has just found the file. |
| `ModuleLoader.cs` 187 | not run | HANDLER: an exception while a module outside the project is read. Names declared twice, lexical and syntax errors were tried; none throws. |
| `ModuleLoader.cs` 1610 | not run | reached only from sites of that file that are not run. |
| `NameResolver.Members.cs` 104 | not run | DEAD: functions are entered before every other name, so only a function can hold the name. The fact `NameResolverTests.AFunctionOverAVariable_IsRefusedAndLeavesTheVariable` guards it since. |
| `NameResolver.Members.cs` 709, 716 | not run | DEAD: the parser gives an alias exactly one body. |
| `ModuleRegistry.cs` 149, 159 | not run | HANDLER: an exception while an assembly is loaded. |
| `TypeResolver.cs` 960 | not run | DEAD: `function` without arguments is refused before (SPY0202). |
| `TypeResolver.cs` 1121 | not run | DEAD in a program: an alias without a body. |

### Ranges that are left

1,276 unreached ranges and 308 in part, 1,584 in all. By reason: dead 492, no program found 362, half of a condition 282, guard 143, an early exit that no input takes 143, handler 61, the registry of the builtins 56, default arm 23, a constructor default 11, the server only 11.

Lines are at 4b5d8cd73. The accounts were given by reading, once per range, when the recorder was built. A range that a commit deletes or changes has a row in the section before; where the two differ, that one is later and holds.

| File | Lines | Account |
|---|---|---|
| `AstPositionIndex.cs` | 19-22, 24-31, 36, 44-46, 49-57, 59-63, 68-72, 75-80, 82-83, 92-93, 95-102, 105-107, 110-114, 116-120 | DEAD: class with no caller in the product; only AstPositionIndexTests |
| `AsyncGuardedUseAnalyzer.cs` | 61, 148-152, 191, 216, 221 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `AsyncGuardedUseAnalyzer.cs` | 155-161 | GUARD: the checker binds every such access |
| `AsyncGuardedUseAnalyzer.cs` | 168-171, 178-183 | GUARD: reached only for an access the checker bound no symbol to |
| `AsyncGuardedUseAnalyzer.cs` | 195-200, 248, 278-279, 287-289 | NOT FOUND: no program that was written reaches it |
| `AsyncGuardedUseAnalyzer.cs` | 199, 290 | DEFAULT arm of a switch whose cases are complete |
| `AsyncGuardedUseAnalyzer.cs` | 273 | NOT FOUND: an early exit whose condition was true for no input |
| `AugmentedCollectionAssignment.cs` | 65 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `AugmentedCollectionAssignment.cs` | 66 | NOT FOUND: an early exit whose condition was true for no input |
| `BuiltinNameShadowing.cs` | 189 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ClrBaseOverrideDetector.cs` | 42-44, 46-48 | DEAD: ShouldEmitClrOverride: no caller in the product |
| `ClrBaseOverrideDetector.cs` | 49-50 | NOT FOUND: no program that was written reaches it |
| `ClrBaseOverrideDetector.cs` | 113 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ClrBaseOverrideDetector.cs` | 114 | NOT FOUND: an early exit whose condition was true for no input |
| `ClrMemberCache.cs` | 89-92, 95-98, 104-105, 107-110, 113-114, 120-123, 127-129, 131-133, 135-137, 143-146, 149, 152-155, 157-160, 162-166, 168-170 | DEAD: GetImplementedInterfaces, ImplementsInterface, GetIndexerInfo, GetEnumerableElementType: only tests call them |
| `ClrSignatureKey.cs` | 54, 68 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ClrSignatureKey.cs` | 74 | NOT FOUND: no program that was written reaches it |
| `CodeGenInfoComputer.cs` | 30, 62-64, 109, 158, 199-203, 220, 233-236, 517, 547-550, 562, 602-604, 606-607, 670, 949, 1134-1136, 1139-1145, 1427-1434, 1468-1476, 1646-1654, 1721-1730, 1743-1750, 1855, 1870-1878, 1904, 1917-1918, 1953-1959, 1996-1997, 2003-2010, 2014-2020 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `CodeGenInfoComputer.cs` | 48-49 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `CodeGenInfoComputer.cs` | 249, 437, 451, 469, 563, 673, 1851, 1905, 1915 | NOT FOUND: an early exit whose condition was true for no input |
| `CodeGenInfoComputer.cs` | 519-528, 671-672, 674, 1856 | NOT FOUND: no program that was written reaches it |
| `CodeGenInfoComputer.cs` | 1677-1678, 1680-1681, 1683-1684, 1686-1687, 1689-1690, 1692-1693, 1695-1696 | DEAD: UnionBodyMemberNames: the parser takes only `case` and `def` in a union (SPY0104), so no body holds these |
| `CoercionPossibility.cs` | 141, 178 | NOT FOUND: an early exit whose condition was true for no input |
| `CoercionPossibility.cs` | 175, 177, 195 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Collections/SymbolDictionary.cs` | 23, 30, 47, 54 | DEAD: no caller in the product |
| `Collections/SymbolSet.cs` | 22, 29, 36, 52, 59, 66 | DEAD: no caller in the product |
| `ConstEligibility.cs` | 272, 425-427, 506-508, 536, 541-544, 557-559, 605, 617-620, 627-629, 642, 675-676, 678-680, 747, 803, 842, 845-846, 857-858 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ConstEligibility.cs` | 301, 340, 382, 463, 575, 595, 668, 677, 717, 798 | NOT FOUND: an early exit whose condition was true for no input |
| `ConstEligibility.cs` | 356, 492, 644, 831 | NOT FOUND: no program that was written reaches it |
| `ConstEligibility.cs` | 832 | DEFAULT arm of a switch whose cases are complete |
| `DataclassSynthesis.cs` | 106-108 | NOT FOUND: no program that was written reaches it |
| `DataclassSynthesis.cs` | 113 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `DualWriteAssertions.cs` | 40-43, 57-60, 68-71, 78-81, 84-87, 106-112, 116-119, 153, 160-163, 172-175, 185, 188-189, 191-198, 200, 203-210, 212-214 | GUARD: the message of an assertion that the two copies of a fact agree |
| `ErrorRecoveryReason.cs` | 79 | DEAD: a record member that nothing calls |
| `ExceptHandlerReachability.cs` | 43, 94, 182, 223 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ExceptHandlerReachability.cs` | 224, 235, 241 | NOT FOUND: an early exit whose condition was true for no input |
| `ExceptHandlerReachability.cs` | 232, 257 | DEFAULT arm of a switch whose cases are complete |
| `FeatureGateChecker.cs` | 42-43 | GUARD: a broken invariant of the compiler, no program |
| `FeatureGateChecker.cs` | 53, 82-83, 85-88 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `FeatureGateChecker.cs` | 54, 63 | NOT FOUND: an early exit whose condition was true for no input |
| `FunctionBlockBindings.cs` | 64, 94, 120, 190 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `FunctionBlockBindings.cs` | 89-90, 163-165, 167-168, 183-185, 191 | NOT FOUND: no program that was written reaches it |
| `FunctoolsPartialHelper.cs` | 39-40 | NOT FOUND: an early exit whose condition was true for no input |
| `FunctoolsPartialHelper.cs` | 97 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `GenericInstantiationWalker.cs` | 84, 91, 107, 178, 225, 413, 548 | NOT FOUND: an early exit whose condition was true for no input |
| `GenericInstantiationWalker.cs` | 466 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `GenericInstantiationWalker.cs` | 545-547, 549-550 | NOT FOUND: no program that was written reaches it |
| `GenericReferenceResolver.cs` | 342, 394, 422 | NOT FOUND: no program that was written reaches it |
| `GenericReferenceResolver.cs` | 535, 764, 923, 956, 961 | NOT FOUND: an early exit whose condition was true for no input |
| `GenericReferenceResolver.cs` | 727-729, 826-836, 864-868, 922, 1197-1202 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `GenericTypeInferenceService.cs` | 122, 150, 306, 407-408, 514-515, 531, 541, 779, 802 | NOT FOUND: an early exit whose condition was true for no input |
| `GenericTypeInferenceService.cs` | 349-351, 373-375, 378-380, 753 | NOT FOUND: no program that was written reaches it |
| `GenericTypeInferenceService.cs` | 376-377, 508-510, 512-513, 857-859 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ImplicitConversions.cs` | 47-50, 72-75, 106-107, 144-145, 151-152 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ImportResolver.Helpers.cs` | 31-33, 39-43 | DEAD: only PackageResolver calls it |
| `ImportResolver.ModuleLoading.cs` | 38-42, 58-62, 98-101, 117-118, 122, 132, 168-174, 204, 227-231, 237-241, 279-283, 323-327, 371-374, 426, 512-516, 532-535, 543-545, 551-552, 554-556 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ImportResolver.ModuleLoading.cs` | 637-640, 699-701, 782-786, 788-795 | NOT FOUND: no program that was written reaches it |
| `ImportResolver.ModuleLoading.cs` | 670 | NOT FOUND: an early exit whose condition was true for no input |
| `ImportResolver.Requirements.cs` | 39, 70, 88-90, 98-100, 106, 108, 129 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ImportResolver.Requirements.cs` | 114-115 | NOT FOUND: no program that was written reaches it |
| `ImportResolver.Symbols.cs` | 41-43, 513, 544-545 | NOT FOUND: no program that was written reaches it |
| `ImportResolver.Symbols.cs` | 76, 349-351, 367-371, 449, 491-493, 501-503, 516-518 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ImportResolver.Symbols.cs` | 546 | DEFAULT arm of a switch whose cases are complete |
| `ImportResolver.cs` | 28 | DEAD: LoadedSpyModules: see ModuleLoader |
| `ImportResolver.cs` | 58, 268 | NOT FOUND: no program that was written reaches it |
| `ImportResolver.cs` | 86, 161-162, 177, 207, 209, 212-217, 276-278 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ImportResolver.cs` | 101 | GUARD |
| `ImportResolver.cs` | 132, 173 | NOT FOUND: an early exit whose condition was true for no input |
| `ImportResolver.cs` | 238 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `ImportResolver.cs` | 269-271 | DEAD: AddWarning: no caller |
| `InheritanceResolver.cs` | 26-27 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `InheritanceResolver.cs` | 108, 194 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `InheritanceResolver.cs` | 121-123, 142-144, 222-226 | NOT FOUND: no program that was written reaches it |
| `IntegerConstantEvaluator.cs` | 119, 134 | NOT FOUND: an early exit whose condition was true for no input |
| `IntegerConstantEvaluator.cs` | 165, 167 | HANDLER: the handler of an exception that no input raises |
| `IntegerConstantEvaluator.cs` | 166 | NOT FOUND: no program that was written reaches it |
| `IntegerConstantEvaluator.cs` | 180-181 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `IntegerConstantEvaluator.cs` | 182 | GUARD: a broken invariant of the compiler, no program |
| `IntegerPowerRules.cs` | 47, 52, 70-71 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `IntegerPowerRules.cs` | 48, 53 | NOT FOUND: an early exit whose condition was true for no input |
| `InterfaceInstantiationGate.cs` | 71, 141 | NOT FOUND: an early exit whose condition was true for no input |
| `InterfaceInstantiationGate.cs` | 73-75 | NOT FOUND: no program that was written reaches it |
| `IterableElementDecider.cs` | 52-53, 80-81 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `IterableElementDecider.cs` | 58, 86 | NOT FOUND: no program that was written reaches it |
| `LiteralDerivation.cs` | 78, 154 | NOT FOUND: an early exit whose condition was true for no input |
| `LocalNameAllocator.cs` | 126 | NOT FOUND: no program that was written reaches it |
| `ModuleExports.cs` | 54-59, 146-148, 153, 165-166, 189 | NOT FOUND: no program that was written reaches it |
| `ModuleExports.cs` | 122 | DEAD: TryGetType: no caller in the product |
| `ModuleExports.cs` | 125 | DEAD: ContainsType: no caller in the product |
| `ModuleExports.cs` | 145, 162 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ModuleInfo.cs` | 43 | NOT FOUND: no program that was written reaches it |
| `ModuleLoader.cs` | 29-31 | DEAD: LoadedSpyModules: only ImportQueryAdapter reads it, which no reader asks |
| `ModuleLoader.cs` | 42 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `ModuleLoader.cs` | 77-82 | HANDLER: the stub of a module that was parsed a moment ago: building it does not throw |
| `ModuleLoader.cs` | 88, 116, 182, 429 | NOT FOUND: no program that was written reaches it |
| `ModuleLoader.cs` | 89-91 | GUARD: a loaded module is also in the cache, which is asked first |
| `ModuleLoader.cs` | 117-118 | HANDLER: the resolver has just found the file |
| `ModuleLoader.cs` | 160, 171, 245-248, 257-261, 337, 342, 347, 352, 362, 369, 424-425, 789-790, 793-794, 1416-1422, 1427-1441 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ModuleLoader.cs` | 181 | GUARD: cancellation: no input of the recorder cancels |
| `ModuleLoader.cs` | 183 | GUARD: a broken invariant of the compiler, no program |
| `ModuleLoader.cs` | 185-188 | HANDLER: an exception while a module outside the project is read: tried (at 6cfe47c62) with names declared twice and with lexical and syntax errors, none throws; a file that cannot be read is no input |
| `ModuleLoader.cs` | 1457 | NOT FOUND: a module in no search path and no package |
| `ModuleLoader.cs` | 1484-1485 | NOT FOUND: an early exit whose condition was true for no input |
| `ModuleLoader.cs` | 1584-1588, 1590-1591, 1593-1597, 1599, 1601, 1603, 1606-1612 | HANDLER: reached only by the two sites above |
| `ModuleResolver.cs` | 17 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `ModuleResolver.cs` | 55-57, 138-140, 145-147 | NOT FOUND: no program that was written reaches it |
| `ModuleResolver.cs` | 121, 254, 289-290 | NOT FOUND: an early exit whose condition was true for no input |
| `N6Declaration.cs` | 82-87, 89-90 | DEAD: Governing: no caller in the product |
| `NameResolver.Declarations.cs` | 593 | NOT FOUND: an early exit whose condition was true for no input |
| `NameResolver.Declarations.cs` | 683 | NOT FOUND: no program that was written reaches it |
| `NameResolver.Declarations.cs` | 684 | DEFAULT arm of a switch whose cases are complete |
| `NameResolver.Members.cs` | 54, 81, 640-642, 651, 837-839, 863-866, 873, 876 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `NameResolver.Members.cs` | 104-106 | GUARD: the pre-pass registers every function before any other declaration, so only a function can be there |
| `NameResolver.Members.cs` | 631-632 | GUARD: no property is resolved twice |
| `NameResolver.Members.cs` | 666, 708 | NOT FOUND: no program that was written reaches it |
| `NameResolver.Members.cs` | 709-711, 715-718 | GUARD: the parser sets exactly one of Type and FunctionType |
| `NameResolver.Members.cs` | 896 | DEFAULT arm of a switch whose cases are complete |
| `NameResolver.cs` | 34-35 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `NameResolver.cs` | 530 | NOT FOUND: a base or interface that failed to import |
| `NameResolver.cs` | 599-600, 619-620, 791, 871 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `OperatorSite.cs` | 28-30, 42 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `OperatorSite.cs` | 43 | NOT FOUND: an early exit whose condition was true for no input |
| `PackageResolver.cs` | 38, 40-44, 54, 56-57, 59, 64-68, 71-76, 78-87, 90-97, 99-102, 106-112, 115-118, 123-124, 126-128, 131-132, 135-136, 138, 140-142, 150-154, 158-159, 161-162, 164-166, 168-174, 176, 178-181, 183-184, 186-191, 198, 202, 208-210, 221, 226, 231, 238 | DEAD: class with no caller in the product; only PackageResolverTests |
| `ProtocolMembership.cs` | 139, 145, 154-155, 199, 204-205, 233-235, 237-238, 288 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `ProtocolMembership.cs` | 214, 289, 307, 355, 412, 418 | NOT FOUND: an early exit whose condition was true for no input |
| `ProtocolMembership.cs` | 248, 250, 253-255, 360, 368, 410-411, 413, 416-417, 419 | NOT FOUND: no program that was written reaches it |
| `ProtocolMembership.cs` | 249 | HANDLER: the handler of an exception that no input raises |
| `Registry/BuiltinRegistry.cs` | 137-138, 147-150, 154-157, 160-163, 200, 331, 350, 390, 528-529, 550, 555, 591, 628-630, 636, 657, 667, 686, 815, 822, 847, 855, 885-886, 888, 932-942, 955-963, 968-972, 1006-1007, 1012-1013, 1015-1017, 1091, 1099, 1237-1241 | BUILTINS: the registry is built once, the same for every program |
| `Registry/BuiltinReturnTypeInference.cs` | 23, 25, 36, 162, 166, 195, 204, 268 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Registry/BuiltinReturnTypeInference.cs` | 189, 269-274 | NOT FOUND: an early exit whose condition was true for no input |
| `Registry/BuiltinReturnTypeInference.cs` | 207 | NOT FOUND: no program that was written reaches it |
| `Registry/ModuleRegistry.cs` | 38 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `Registry/ModuleRegistry.cs` | 121, 130, 618 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Registry/ModuleRegistry.cs` | 134-136, 148, 158, 188, 207, 212, 231, 236, 256, 261, 373-376, 393-395 | NOT FOUND: no program that was written reaches it |
| `Registry/ModuleRegistry.cs` | 147, 149-150, 157, 159-160, 206, 208-209, 211, 213-214, 230, 232-233, 235, 237-238, 255, 257-258, 260, 262-263 | HANDLER: the handler of an exception that no input raises |
| `Registry/ModuleRegistry.cs` | 178, 434, 450, 486, 605, 702-703 | NOT FOUND: an early exit whose condition was true for no input |
| `Registry/OperatorRegistry.cs` | 77 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Registry/OperatorRegistry.cs` | 103, 123 | NOT FOUND: no program that was written reaches it |
| `Registry/OperatorRegistry.cs` | 104 | DEFAULT arm of a switch whose cases are complete |
| `Registry/OperatorRegistry.cs` | 118 | DEAD: GetAllOperators: no caller in the product |
| `Registry/PrimitiveCatalog.cs` | 134, 274, 346, 381-382 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Registry/PrimitiveCatalog.cs` | 196, 347 | NOT FOUND: an early exit whose condition was true for no input |
| `Registry/PrimitiveCatalog.cs` | 210-212, 288-291 | NOT FOUND: no program that was written reaches it |
| `Registry/PrimitiveCatalog.cs` | 214, 295-296, 323, 325 | DEFAULT arm of a switch whose cases are complete |
| `Registry/PrimitiveCatalog.cs` | 410, 412-413, 416-417, 420-425, 427-428 | DEAD: CanExplicitlyConvert: only tests call it |
| `Registry/ProtocolRegistry.cs` | 308 | DEAD: GetProtocolsByKind: no caller in the product |
| `Registry/ProtocolRegistry.cs` | 314 | DEAD: GetInterfaceName: no caller in the product |
| `Registry/ProtocolRegistry.cs` | 320, 332, 360-362, 364-365 | NOT FOUND: no program that was written reaches it |
| `Registry/ProtocolRegistry.cs` | 327 | DEAD: HasReturnTypeConstraint: no caller in the product |
| `Registry/ProtocolRegistry.cs` | 343-346 | DEAD: GetDunderForInterface: no caller in the product |
| `Registry/ProtocolRegistry.cs` | 353 | DEAD: IsAnyDunder: no caller in the product |
| `Registry/ProtocolRegistry.cs` | 363 | NOT FOUND: an early exit whose condition was true for no input |
| `Scope.cs` | 276-277 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Scope.cs` | 311 | DEFAULT arm of a switch whose cases are complete |
| `Scope.cs` | 432-437, 440, 445-446, 490, 495 | NOT FOUND: no program that was written reaches it |
| `Scope.cs` | 441-442, 491-492 | NOT FOUND: an early exit whose condition was true for no input |
| `ScopedTypeChecker.cs` | 32, 34-36, 38-40, 42-43, 45, 47 | OUTSIDE: the server's analysis of one edited function; the leg `lsp` opens whole documents |
| `SelfTypeAnalysis.cs` | 21, 26, 36 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SelfTypeAnalysis.cs` | 33 | DEFAULT arm of a switch whose cases are complete |
| `SelfTypeAnalysis.cs` | 35, 38-40 | NOT FOUND: no program that was written reaches it |
| `SemanticBinding.cs` | 150-158, 160-167, 169 | GUARD: the text of PhaseViolationException |
| `SemanticBinding.cs` | 204, 206, 231, 233, 241, 254, 256, 264, 275, 277, 296, 298, 311, 313, 333, 335, 391, 393, 414, 416, 427, 429, 446, 448, 468, 470, 479-481, 668, 796, 798 | NOT FOUND: no program that was written reaches it |
| `SemanticBinding.cs` | 205, 232, 255, 276, 297, 312, 334, 392, 415, 428, 447, 469, 797 | GUARD: a broken invariant of the compiler, no program |
| `SemanticBinding.cs` | 285 | DEAD: GetForwardingConstructors: no caller in the product |
| `SemanticBinding.cs` | 306 | DEAD: GetSelfInterfaceBridges: no caller in the product |
| `SemanticBinding.cs` | 318 | DEAD: GetSynthesizedInterfaces: no caller in the product |
| `SemanticBinding.cs` | 593-594, 599-600, 605-606, 667, 816 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SemanticBinding.cs` | 707-708, 710-711, 713-714, 716-717, 719-720 | DEAD: MergeFrom arms for stores that the per-file bindings never hold |
| `SemanticInfo.cs` | 746, 763, 1886-1887, 2022 | NOT FOUND: no program that was written reaches it |
| `SemanticInfo.cs` | 764-766 | GUARD |
| `SemanticInfo.cs` | 809-810, 812 | GUARD: the text of a merge conflict |
| `SemanticInfo.cs` | 1086, 1193, 1217, 1416, 1478, 1510, 1780, 1851, 1977, 1985-1987, 2005, 2209, 2247, 2414, 2459, 2912, 3597-3599, 3607, 3609-3611 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SemanticInfo.cs` | 1889-1891 | DEAD: UnionType: only the reader of the cache makes one, and only from a UnionType written to it |
| `SemanticInfo.cs` | 2014, 2018-2021 | DEAD: generator bindings: only the hover asks for them |
| `SemanticInfo.cs` | 2051-2053, 2070-2072, 2086-2088 | DEAD: no caller in the pipeline |
| `SemanticInfo.cs` | 2106, 2111 | DEAD: no caller in the product |
| `SemanticInfo.cs` | 2841-2842 | NOT FOUND: generated statements of a source generator, merged |
| `SemanticInfo.cs` | 2908-2909 | DEAD: a record member that nothing calls |
| `SemanticInfo.cs` | 2992-2993 | NOT FOUND: an early exit whose condition was true for no input |
| `SemanticType.cs` | 84, 288, 512-515, 571-574, 729, 1163 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SemanticType.cs` | 196, 222-223, 225-226, 232-233, 235-236, 242-243, 245-246, 556-557, 559-560, 609, 626, 628-629, 632, 634-635, 697, 699-700, 727, 845, 1110-1113, 1177, 1194-1197, 1206, 1212-1216, 1271-1272, 1274, 1432-1433 | NOT FOUND: no program that was written reaches it |
| `SemanticType.cs` | 224, 234, 244, 516-517, 542, 558, 1040 | NOT FOUND: an early exit whose condition was true for no input |
| `SemanticType.cs` | 1114 | DEFAULT arm of a switch whose cases are complete |
| `SemanticType.cs` | 1209, 1326 | DEAD: a record member that nothing calls |
| `SemanticType.cs` | 1308-1312, 1315, 1318-1324, 1328, 1331-1335 | DEAD: UnionType: only the reader of the cache makes one, and only from a UnionType written to it |
| `SemanticTypeWalker.cs` | 36-38 | NOT FOUND: no program that was written reaches it |
| `SemanticTypeWalker.cs` | 70-72 | DEAD: UnionType: only the reader of the cache makes one, and only from a UnionType written to it |
| `SharpyReceiverSpelling.cs` | 163-164 | NOT FOUND: no program that was written reaches it |
| `StaticStorageFacts.cs` | 109-111 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Symbol.cs` | 65-68, 216-218 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `Symbol.cs` | 171, 173, 175 | DEAD: a record member that nothing calls |
| `Symbol.cs` | 206-207, 228 | NOT FOUND: no program that was written reaches it |
| `Symbol.cs` | 229-230 | GUARD: a broken invariant of the compiler, no program |
| `SymbolMemberCollections.cs` | 40-42, 52, 55, 72, 87-90, 93-96, 101-103, 124, 133, 145, 153, 155, 171-174, 177-180, 189-191 | GUARD: mutators and views of the frozen member list that no phase uses; guards |
| `SymbolTable.cs` | 128-130, 166-167, 658 | GUARD |
| `SymbolTable.cs` | 183, 189 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SymbolTable.cs` | 184 | NOT FOUND: an early exit whose condition was true for no input |
| `SymbolTable.cs` | 388 | DEFAULT arm of a switch whose cases are complete |
| `SymbolTable.cs` | 405 | DEAD: IsFunctionLikeScope: no caller in the product |
| `SymbolTable.cs` | 628-629, 731, 809-815, 822-824 | NOT FOUND: no program that was written reaches it |
| `SymbolTable.cs` | 828 | DEAD: GetLedger: no caller in the product |
| `SymbolTable.cs` | 853-854, 856-860, 862, 864-874, 876-880, 882-885, 887-888 | DEAD: MergeFrom: only tests call it |
| `SynthesisAnalyzer.cs` | 57, 146 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SynthesisAnalyzer.cs` | 89 | DEFAULT arm of a switch whose cases are complete |
| `SynthesisAnalyzer.cs` | 109, 148 | NOT FOUND: an early exit whose condition was true for no input |
| `SynthesizedInterfaceReader.cs` | 49 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `SynthesizedInterfaceReader.cs` | 55 | NOT FOUND: an early exit whose condition was true for no input |
| `TrueDivisionRules.cs` | 49, 54, 58, 69-70, 97-101, 129-132, 137, 140 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `TrueDivisionRules.cs` | 103, 106-108, 116 | NOT FOUND: no program that was written reaches it |
| `TrueDivisionRules.cs` | 124, 127 | NOT FOUND: an early exit whose condition was true for no input |
| `TypeAnnotationHelper.cs` | 22 | NOT FOUND: an early exit whose condition was true for no input |
| `TypeAnnotationKey.cs` | 57 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `TypeHierarchyService.cs` | 76, 365 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `TypeHierarchyService.cs` | 77 | NOT FOUND: an early exit whose condition was true for no input |
| `TypeHierarchyService.cs` | 454 | DEFAULT arm of a switch whose cases are complete |
| `TypeInferenceService.cs` | 78 | OUTSIDE: a constructor default; the pipeline always passes the argument |
| `TypeInferenceService.cs` | 140-142, 167, 182, 312, 540, 737, 788, 890, 919, 921, 941, 1031, 1037, 1239, 1298, 1422, 1425, 1544, 1625, 1724, 1732, 1736-1737, 1741, 1818, 1843-1845, 1880-1881, 1913, 1967, 2019, 2234 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `TypeInferenceService.cs` | 168, 295, 310, 313, 551, 554, 671, 828, 891, 911, 922, 1017, 1062, 1233, 1327, 1382, 1413, 1454-1455, 1460-1461, 1681, 1761, 1819-1820, 1831-1832, 1909 | NOT FOUND: an early exit whose condition was true for no input |
| `TypeInferenceService.cs` | 200, 473-474, 550, 553, 556, 717, 722, 839-840, 942-943, 1032-1034, 1404, 1429-1430, 1472, 1546, 1627, 1726, 1743-1744, 1766, 1815, 1839, 1914, 2206 | NOT FOUND: no program that was written reaches it |
| `TypeInferenceService.cs` | 1496, 2171, 2207 | DEFAULT arm of a switch whose cases are complete |
| `TypeInferenceService.cs` | 1975, 1977-1978 | DEAD: InferMembershipType: no caller in the product |
| `TypeNarrowingContext.cs` | 56, 121-122, 125-126, 135 | NOT FOUND: no program that was written reaches it |
| `TypeNarrowingContext.cs` | 123 | GUARD: a broken invariant of the compiler, no program |
| `TypeNarrowingContext.cs` | 166-168, 170-171 | DEAD: ClearNarrowings: no caller in the product |
| `TypeNarrowingContext.cs` | 178-181 | DEAD: ClearAllNarrowings: no caller in the product |
| `TypeNarrowingContext.cs` | 247 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `TypeResolver.cs` | 133-135, 472-474, 1029-1032 | HALF: one value of a condition, or of a `?.` or `??`, that no input gives |
| `TypeResolver.cs` | 841, 959, 1120, 1281-1282 | NOT FOUND: no program that was written reaches it |
| `TypeResolver.cs` | 960-962 | GUARD: the caller asks only for annotations with type arguments |
| `TypeResolver.cs` | 1121-1123 | GUARD: the parser sets one of Type and FunctionType |
| `TypeResolver.cs` | 1163 | NOT FOUND: an early exit whose condition was true for no input |
| `TypeSubstitution.cs` | 75-80 | DEAD: UnionType: only the reader of the cache makes one, and only from a UnionType written to it |
| `TypeUtils.cs` | 51-56, 58-59, 81-84, 90-92, 98-100, 106-108, 114-116, 124-133, 139-142, 144-145, 151-155, 161, 163-164, 167-170, 172-173 | DEAD: helpers that only TypeUtilsTests call |
| `TypeUtils.cs` | 192 | GUARD for an operator that is no comparison |

## Mutants

**976 mutants**, counted by script from the tables of the three runs: 818 as one commit each on the tip of trial 1, a896a0650, and 158 by one switched build. Each is a way in which its candidate could plausibly have gone wrong.

| Group | Mutants | Recorder or its unit classes | A named test alone | A scan alone | Holes | Change nothing | Route not reached |
|---|---|---|---|---|---|---|---|
| A, B (but B4 and B14), C, I, X12, Z1 | 238 | 195 | 2 | 0 | 27 | 14 | 0 |
| the same, A1 and A2 swept | 158 | 0 | 158 | 0 | 0 | 0 | 0 |
| D, E, X, B4, G14, Z2 | 264 | 224 | 5 | 0 | 18 | 17 | 0 |
| F, G, H, B14 | 316 | 262 | 11 | 1 | 23 | 18 | 1 |
| **All** | **976** | **681** | **176** | **1** | **68** | **49** | **1** |

- **The sweep** (ci-56): each of the 89 calls of `MergeTable` in A1 left out, each of its 4 comparers dropped, and for each of the 13 gates of A2 the gate absent and the wrong flag or store name, 65 in all. All 158 are red, in `SemanticInfoMergeConformanceTests` and in `AWrite_IsClosedByItsOwnFreezeAlone`; the control is green, 64 of 64.
- **All 68 holes are closed** by a program or a fact of the recorder, and none is left open. The table below names them.
- **Every commit has a red mutant** but three: A7 has one that changes nothing, R1 deletes only, K changes comments. K91's is in its message: the planted method is let through by the row (5 of 5) and named without it (4 of 5). A6's three were holes, red only against the fact that closes them. H5 deletes only; its mutant registers the skipped rows too and is seen.
- **They were run on trial 1.** The rules that changed after it, H13, H15, F8, X8 and E5, have mutants of their own below.

### The holes and what closes them

The guards as committed were run against the mutants in a switched build of a896a0650, not on the mutants' own commits; the first forms of those for A, B, C, I, X12 and Z1 ran on the commits too (ci-62, ci-84, ci-85). All 77 are red, 70 that the recorder had missed (68 holes and the two that a test alone held) and 7 that something saw thinly, marked optional. The control is green first and last. `r1082` guards B2.7 beside `r1081`; `r1085` and `r1092` guard no mutant, they reach statements.

| Guard | Mutants |
|---|---|
| `BuiltinRegistryTests.AStrMethod_KeepsTheDefaultOfItsParameter` | H3.c |
| `ImportErrorRecoveryTests.ResolveFromImport_MarksAMissingModuleAsErrorRecovery_AndNotARefusedOne` | D1-6 |
| `LibraryReferenceMatrixTests.ADelegateOfAReferencedLibrary_IsImportable_ColdAndWarm` | H2.e |
| `ModuleLoaderTests.LoadModule_ACycleWhoseFileIsGone_NamesTheFilesInTheOrderOfTheImports` | D8-6 |
| `ModuleRegistryTests.GetUsedAssemblyPaths_CountsFunctions_AndNotAnEmptyAnswer` | H8.d, H8.e |
| `NameResolverTests.AFunctionOverAVariable_IsRefusedAndLeavesTheVariable` | G14-3 |
| `PrimitiveCatalogTests.CanExplicitlyConvert_ReturnsExpectedResult` | B14.h, B14.i |
| `ReferencedClrTypeNamesTests.ATypeInsideAnotherType_IsNamed` | A6.1, A6.2, A6.3 |
| `ReplSessionTests.PromptStore_StarOverAModuleVariable_WritesIt` | G11.5 |
| `ScopeUpdateShadowingTests.Define_AVariableAndAConstantOfOneName_ThrowsAndLeavesTheFirst` | E9-3, E9-3b |
| `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` | A3.d8, A3.d9, A3.d10, A3.d11, A3.d12, A3.2, A3.3 |
| `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn` | A4.4, A4.5, A4.6 |
| `r1074` | B9.6 |
| `r1075` | B12.7 |
| `r1076` | B12.5 |
| `r1077` | B6.5 |
| `r1078` | B13.4 |
| `r1079` | B2.8 |
| `r1080` | B12.6 |
| `r1081` | B2.7 |
| `r1083` | B3.13 (a test saw it already) |
| `r1084` | B3.12 |
| `r1086` | C7.8 |
| `r1087` | C7.5 |
| `r1088` | C7.9 |
| `r1089` | C2.6 |
| `r1090` | C9.7 |
| `r1091` | C9.5 (a test saw it already) |
| `r1093` | D14-7 (optional) |
| `r1094` | D15-2 |
| `r1095` | D15-11, X8-5, D12-5, D12-6 |
| `r1096` | X3-3 (optional) |
| `r1097` | E1-7 (optional) |
| `r1098` | E3-s18 |
| `r1099` | E3-s5 |
| `r1100` | E3-s7 (optional) |
| `r1101` | E4-s1, E4-s4, E4-s6, E4-s7, E4-s8 |
| `r1102` | B4-s12 |
| `r1103` | F18.b |
| `r1104` | F9.a |
| `r1105` | F4.d |
| `r1106` | F5.e |
| `r1107` | F6.c (optional) |
| `r1108` | F5.d (optional) |
| `r1109` | G12.e |
| `r1110` | G12.g |
| `r1111` | G1.a |
| `r1112` | B14.a |
| `r1113` | B14.f (optional) |
| `r1114` | H13.b, H13.d, H13.g, H13.i, H13.j |
| `r1115` | B14.1 |
| `r1116` | H13.o |
| `r1117` | H2.f |

### Mutants that change nothing

The full record of 45,672 inputs shows none of the 49. The basis says what the claim rests on beside that.

| Mutant | Why it changes nothing | Basis |
|---|---|---|
| A7.1 | a variadic parameter has the type `array[T]`, which is answered before the backing is asked | a program, reading |
| B2.6 | an element `None` is refused (SPY0614) and unknown, and a generator's becomes `object` | programs, reading |
| B9.5 | the CLR type of a user type is its symbol's, whose maker took the kind from it | a program, reading |
| B13.3 | `__getitem__` and `__setitem__` are never filed as operators | reading |
| C1.8 | the parser never wraps one of these kinds in a `DecoratedStatement` | reading |
| C7.11 | the parser refuses a const without a value (SPY0104) | reading |
| C9.4 | the same name gives the same place, and the bag drops the second report | a program |
| C10.4 | every writer of the record writes the same type on the symbol, and `DualWriteAssertions` checks it | reading |
| C10.5 | the slot matters only for a narrowed `T?`, a local or a parameter, and their makers record | a program, reading |
| C10.6, C10.7, C10.8 | the entries are consts of the module under check; each write of their type writes the record too | reading |
| C10.9 | the type is printed only for a cause that the same binding recorded | reading |
| C11.9 | the one caller makes one computer per module and calls it once | reading |
| D4-7 | a module with functions always has its class name set, so it never comes to this arm | reading |
| D6-4 | nothing in the product reads `SearchPath` of a relative result | reading |
| E3-s1 | the value decides only whether an internal check runs, and the check passes everywhere | the record |
| E3-s2 | the caller has asked before that neither side is a constructed generic | reading |
| E3-s9 | a bare name gives a constructed type only through an alias, and then its symbol is the alias | six spellings |
| E3-s20 | a generic host is answered earlier, a builtin generic with arguments too | reading |
| E3-s22 | the value is asked only where the member access has already answered | 17 spellings; **not proved** |
| E4-s2 | the caller calls itself again while a side is nullable | reading |
| E7-3 | the enclosing names in the other order are as distinct, and the key is compared for equality only | reading |
| E7-4 | `DefiningModule` is never the empty text | reading of its writers |
| E12-4 | the only caller that asks during the walk writes nothing | reading |
| G14-5 | the later test on the declaration's position catches the same function | reading |
| B4-6, B4-s15, B4-s16 | unequal counts are refused first (SPY0224) and the type becomes unknown | programs |
| B4-7 | `[T, T]` crashes at the definition at the base (SPY0909), so no such module is stored | programs |
| B4-s5 | a type parameter that is still open there was inferred as itself | about 30 spellings; **not proved** |
| B14.b, B14.c | the loader makes a type without a symbol of every narrow name, so both questions answer alike | a shape |
| F14a.a | both tables are keyed by the same name | a control that throws, unseen |
| H8.f | nothing below throws `KeyNotFoundException` | the control; read, **not proved** |
| H12.a | the open definition and its closed forms answer the same | 440 definitions, 1,089 closed forms, 7 dunders: 0 differ |
| H13.k | no caller asks `__bool__` here | the control |
| H13.l | no caller in the product asks `__reversed__` here | **reading alone** |
| H13.m | the twelve types with `Sharpy.Iterator` below them are all `IEnumerable` | the same sweep |
| H14.d | a generic function that is no callee is refused (SPY0335) and unknown | the control |
| F7.e | a synthesized reference is made from annotations only | the control |
| F1.f | the symbol that is bound carries the spelling | 12 calls, reading |
| F11.d, F11.e | nothing reads the return type or the CLR method of the staged symbol | programs, reading |
| F5.c | the four callers are in the checker, outside every push | the control |
| G10.d | no module with types stands in the global scope | the control, in 288 unit tests too |
| G12.d | an event is refused before its C# name is read | a control that writes a wrong name, unseen |
| G13.e | `None` is a keyword, and an escaped name returns before | the control |
| G17.DelegateDef | the parser refuses a decorator on a delegate (SPY0105) | the parser |

Not proved equivalent, only not reached: **H10.c**, the submodule without the type that was found. No field of a loaded module has the name of a .NET type of its namespace; the control is unseen.

The eleven controls of the H, F and G rows were one compiler that throws on these routes (ci-83): 0 of 45,672 inputs differ.

### Later mutants

**At the tip of trial 3** (ci-92, five small legs, 5,640 inputs, then the full record; then 543 named tests): 15 mutants of the repaired rules. Eleven are seen by the recorder, four were holes and are closed by facts of 5e2ebdebd.

| Mutant | Recorder | Named tests |
|---|---|---|
| H15 `<<` is a comparison | 6 | green |
| H15 `~` is a conversion | 8 | 2 red |
| H15 the null test gone: unary, comparison, conversion (three) | missed | green; closed below |
| H13 `__len__` without `ICollection<>` | 1 (r1114) | green |
| H13 `__len__` without `IReadOnlyCollection<>` | 2 (r1072, r1114) | green |
| H13 `__getitem__` without `IDictionary<,>` | 1 (r1114) | green |
| H13 `__getitem__` without `IReadOnlyDictionary<,>` | missed | green; closed below |
| H13 the helper ignores its first interface | 2 | 3 red |
| H13 the helper ignores its second interface | 2 (r1072, r1114) | green |
| F8 the first supertype lost | 39, and 367 in the full record | 104 red |
| F8 the last supertype lost | 34 | 104 red |
| F8 only the first supertype | 13 | 24 red |
| F8 the walk ends after the first level | 12 | 41 red |

**At the final tip** (ci-102, four small legs, 2,557 inputs, then the full record; then 651 named tests): 13 mutants, none unseen by both.

| Mutant | Recorder | Named tests |
|---|---|---|
| X8 the loader's property loses the escape | 6 (r1095, outside the project only) | green |
| X8 the resolver's property loses the escape | 4 (r1095, in the project) | green |
| X8 the second half is not joined, loader | 29 | 1 red, `ModuleLoaderTests.LoadModule_SplitModulePropertyHalves_AreOneExportWithBothAccessors` |
| X8 the same, resolver | 46 | 3 red, `NameResolverTests.ModuleLevelProperty_*` |
| E5 the index counts the skipped leading parameter | 41 | green |
| E5 no variadic parameter is found | 2,342 | green |
| C11 an import without a sweep clears the flag | 48 | green |
| F3 a .NET export is not folded | 3 | green |
| F16 an escaped spelling keeps the registry's symbol | 6 | green |
| H15 the null test gone: unary, comparison, conversion (three) | missed | 1 red each, `OperatorRegistryTests.TheThreeKindQuestions_AnswerFalseForNull` |
| H13 `__getitem__` without `IReadOnlyDictionary<,>` | missed | 1 red, `ProtocolMembershipTests.AnInterfaceBelowIReadOnlyDictionary_HasGetItem_AndNoSetItem` |

**X8, each member for each caller** (local, a switched build of the final tip, 57 inputs, control 0 first and last). The maker sets 13 members besides `Name` and `Kind`. Lost at the loader, 13 of 13 are seen, by 6 to 29 inputs. Lost at the resolver, 11 of 13 are seen, by 4 to 30; `Type` and `AccessLevel` change nothing there, since the resolver passes Unknown and Public, which is what the mutant writes. The first or the second half dropped: loader 29 and 16, resolver 29 and 14.

**The recorder's last commits** state their own mutants. 5e2ebdebd: 13, one red case each. e8885c4ac: a half of a module property dropped, in the loader and in the resolver; the getter's level from the wrong half (5) and the setter's level overwritten; the setter's level not restored; three reads of the module roots. All are red. The last three are red in the shape `module-far-folders` alone.

A second reader's controls at the final tip, over 37 inputs: a default lost in X8's maker 23, an automatic half taken for another 22, E5's index one too high 30, no mutant 0.

### Every mutant

On trial 1; the shas are those of the final chain. A plain number is the count of inputs that differ. It is a lower bound: a mutant that a small leg showed did not run over the full record.

- A, B (but B4 and B14), C, I, X12, Z1: ci-54, the legs `wrong` and `probes` (1,235 inputs), or `lsp` (1,153), or three unit classes ("tests"); then the full record.
- D, E, X, B4, G14, Z2: ci-61, the small legs `wrong`, `probes`, `d`, `shapes`, `registry` (2,277 inputs); then the full record. In brackets the inputs per leg, and `problems` where the gate counted some beside.
- F, G, H, B14: local, on the programs of these groups, unless a run is named; what that missed ran over more legs.

"Changes nothing" has its reason in the table above.

**A1** `3550090ae`

| Mutant | What it does | Seen by |
|---|---|---|
| A1.1 | the merge leaves the table at a key both hold | 89 |
| A1.2 | the call of _targetBindings left out | 32 |
| A1.3 | _sequenceMaterializations filled from _argumentSlotCasts | 40 |
| A1.4 | the comparer of _generatorBindings left out | tests, 1 red |
| A1.5 | the name of the table not passed on | 3 |
| A1.6 | an unequal entry is not refused | 3 |
| A1.7 | _typeAnnotations merged after every other table | 3 |
| A1.8 | the comparer of _importRequirements left out | tests, 1 red |
| A1.9 | the comparer of _inferredTypeArguments left out | tests, 1 red |
| A1.10 | the comparer of _fromImportBoundNames left out | tests, 1 red |

**A4** `65cedb666`

| Mutant | What it does | Seen by |
|---|---|---|
| A4.1 | the third source (module scopes) left out | 26 (lsp) |
| A4.2 | the column not compared | 1 (lsp) |
| A4.3 | the first source (references) left out | 2 (lsp) |
| A4.4 | the second source (identifiers) left out | **hole**, closed by `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn` |
| A4.5 | the line not compared | **hole**, closed by `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn` |
| A4.6 | the name not compared | **hole**, closed by `SemanticQueryTests.ASymbolIsFoundByNameLineAndColumn` |

**A6** `b297208e2`

| Mutant | What it does | Seen by |
|---|---|---|
| A6.1 | the arm of GenericFunctionType taken out instead | **hole**, closed by `ReferencedClrTypeNamesTests.ATypeInsideAnotherType_IsNamed` |
| A6.2 | the arm of UnionType taken out instead | **hole**, closed by `ReferencedClrTypeNamesTests.ATypeInsideAnotherType_IsNamed` |
| A6.3 | the type arguments of a GenericType not walked | **hole**, closed by `ReferencedClrTypeNamesTests.ATypeInsideAnotherType_IsNamed` |

**A2** `ab0713089`

| Mutant | What it does | Seen by |
|---|---|---|
| A2.1 | the test turned round | 1230 |
| A2.2 | the gate of SetCodeGenInfo asks _inheritanceFrozen | 2 |
| A2.5 | symbol.Name read on every write | tests, 1 red |

**A3** `06ab1ec06`

| Mutant | What it does | Seen by |
|---|---|---|
| A3.d1 | the copy of _clrBaseOverrides left out | 9 |
| A3.d2 | the copy of _requiresInstanceImpl left out | 11 |
| A3.d3 | the copy of _forwardingConstructors left out | 37 |
| A3.d4 | the copy of _selfInterfaceBridges left out | 14 |
| A3.d5 | the copy of _synthesizedInterfaces left out | 58 |
| A3.d6 | the copy of _compileTimeConstants left out | 97 |
| A3.d7 | the copy of _variableTypes left out | 1186 |
| A3.d8 | the copy of _resolvedModulePaths left out | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |
| A3.d9 | the copy of _resolvedModuleFilePaths left out | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |
| A3.d10 | the copy of _reExportedSymbols left out | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |
| A3.d11 | the copy of _importChains left out | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |
| A3.d12 | the copy of _moduleHasSweep left out | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |
| A3.2 | _resolvedModulePaths filled from _resolvedModuleFilePaths | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |
| A3.3 | the last value stays instead of the first | **hole**, closed by `SemanticBindingMaterializationTests.MergeFrom_CopiesWhatIsMissing_AndKeepsTheFirstValue` |

**A5** `305c12e1e`

| Mutant | What it does | Seen by |
|---|---|---|
| A5.1 | the symbol's direction left out | tests, 2 red |
| A5.2 | the binding's direction left out | tests, 4 red |
| A5.3 | the caller hands over no owner for a field | tests, 3 red |
| A5.4 | "Field" for a module variable | tests, 1 red |
| A5.5 | "for" without "field" | tests, 1 red |

**A7** `75d97a226`

| Mutant | What it does | Seen by |
|---|---|---|
| A7.1 | a variadic parameter is a SharpyList | nothing; changes nothing |

**C1** `47e352613`

| Mutant | What it does | Seen by |
|---|---|---|
| C1.1 | FindMemberPosition answers for a delegate and a union | 1 |
| C1.2 | no PropertyDef arm at module level | 2 |
| C1.3 | an explicit implementation counts as the member | 1 |
| C1.4 | layout seeds: the statement's position | 1 |
| C1.5 | module walk: the statement's position | 4 |
| C1.6 | string enum named like a synthesized member: the statement's position | 1 |
| C1.7 | FindMemberPosition: the statement's position | 11 |
| C1.8 | FindMemberPosition: the wrapper's position | nothing; changes nothing |

**C2** `01470ef25`

| Mutant | What it does | Seen by |
|---|---|---|
| C2.1 | an interface passes its own name for CS0542 | 4 |
| C2.2 | an interface computes synthesized interfaces | 1 |
| C2.3 | the collisions before the members | 22 |
| C2.4 | a class passes no enclosing name | 18 |
| C2.5 | a struct is walked as an interface | 11 |
| C2.6 | the synthesized interfaces after the members | **hole**, closed by `r1089` |

**C3** `56e15367b`

| Mutant | What it does | Seen by |
|---|---|---|
| C3.1 | first and second position swapped | 10 |
| C3.2 | the long steer for an enum member | 2 |
| C3.3 | SPY0522 for SPY0525 at the enclosing type | 20 |
| C3.4 | an empty list for no related place | 1 |
| C3.5 | the related place dropped | 10 |
| C3.6 | SPY0522 for SPY0525 at a string enum named like a synthesized member | 1 |
| C3.7 | SPY0522 for SPY0523 at the members class | 3 (full record) |
| C3.8 | no position: a member against a synthesized protocol member | 3 |
| C3.9 | no position: a member against the one of __format__ | 1 |
| C3.10 | no position: an enum member against a synthesized one | 1 |
| C3.11 | no position: a type against a class the module emits | 1 |
| C3.12 | the phase of the report changed | 32 (run 52754930805) |
| C3.13 | (line N) left out | 10 |

**I1** `329cdcc91`

| Mutant | What it does | Seen by |
|---|---|---|
| I1.1 | an assignment after the declaration counts | 1 |
| I1.2 | the const names not asked for an assignment | 1 |
| I1.3 | the second declaration not flagged | 3 |
| I1.4 | the walk does not unwrap | 1 |
| I1.5 | no test for a name in constant case | 1 |
| I1.6 | the consts collected during the walk | 1 |

**C5** `a6d84bfe2`

| Mutant | What it does | Seen by |
|---|---|---|
| C5.1 | __init__ overrides | 29 |
| C5.2 | __eq__ in the protocol table | 29 |
| C5.3 | __repr__ returns object | 29 |
| C5.4 | __eq__ without other | 29 |
| C5.5 | __hash__ returns long | 29 |
| C5.6 | a synthesized member has no place | 29 |

**Z1.3** `72b73d4c0`

| Mutant | What it does | Seen by |
|---|---|---|
| Z1.3.1 | the rows of the core protocols without the dunder | 26 |
| Z1.3.2 | __next__ alone gives the row of __iter__ too | 3 |
| Z1.3.3 | no row for __format__ | 5 |
| Z1.3.4 | the interface's name in place of the dunder's | 61 |
| Z1.3.5 | the row of __eq__ names __hash__ | 28 |
| Z1.3.6 | the row of __iter__ beside __next__ names __next__ | 10 |

**C6** `e5d1c67f2`

| Mutant | What it does | Seen by |
|---|---|---|
| C6.1 | __iter__ gives the row beside __next__ too | 5 |
| C6.2 | no generator half | 19 |
| C6.3 | __reversed__ after __iter__ | 9 |
| C6.4 | no roster half | 3 |
| C6.5 | the row of __reversed__ names __iter__ | 11 |
| C6.6 | the annotation of a non-generator not unpeeled | 3 |

**C7** `cb4444bc7`

| Mutant | What it does | Seen by |
|---|---|---|
| C7.1 | the escape ignored in ConstInScope | 4 |
| C7.2 | every const in scope is taken for a compile-time one | 1 |
| C7.3 | no hook for a member const | 2 |
| C7.4 | an ineligible type gets another cause | 15 |
| C7.5 | the declaration look-up ignores the escape | **hole**, closed by `r1087` |
| C7.6 | the fold look-up ignores the escape | 2 |
| C7.7 | the classifier look-up ignores the escape | 2 |
| C7.8 | ConstInScope takes a variable that is no const | **hole**, closed by `r1086` |
| C7.9 | the fold does not ask the symbol table | **hole**, closed by `r1088` |
| C7.10 | the declaration does not ask the symbol table | 1 |
| C7.11 | an initializer that is missing gets another cause than an ineligible type | nothing; changes nothing |

**C8** `a1e8317c5`

| Mutant | What it does | Seen by |
|---|---|---|
| C8.1 | every name of a .NET module verbatim | 1 |
| C8.2 | no test for constant case | 1 |
| C8.3 | sourceIsNetModule false | 65 |

**C9** `27db249ca`

| Mutant | What it does | Seen by |
|---|---|---|
| C9.1 | the union's own members not asked | 2 |
| C9.2 | FunctionCSharpName knows no dunder | 316 |
| C9.3 | the union's source name in place of its C# name | 1 |
| C9.4 | no set of reported names | nothing; changes nothing |
| C9.5 | a union's method: the escape ignored | `MemberEnclosingTypeCollisionMatrixTests.EscapedDeclarationAndUses_Run` (ci-87); later `r1091` |
| C9.6 | a union's dunder not mapped | 1 |
| C9.7 | a nested host: the source name in place of its C# name | **hole**, closed by `r1090` |
| C9.8 | FunctionCSharpName ignores the escape | 19 |

**C11** `ee43deab8`

| Mutant | What it does | Seen by |
|---|---|---|
| C11.1 | an import without a sweep clears the flag | 32 |
| C11.2 | isImported turned round | 3 |
| C11.3 | a guarded value of the module's own not counted | 169 |
| C11.4 | a module function is not module level | 1225 |
| C11.5 | the entry file is not asked for its main | 1195 |
| C11.6 | the sweep of a load entry not noted | 24 |
| C11.7 | the sweep of a required module not noted | 4 |
| C11.8 | a required module without a record reads false | 3 |
| C11.9 | the flag stays from the module before | nothing; changes nothing |
| C11.10 | the sweep of a bound import not noted | 2 (full record) |

**C12** `594a02513`

| Mutant | What it does | Seen by |
|---|---|---|
| C12.1 | the type itself is asked | 8 |
| C12.2 | the direct owner only | 1 |
| C12.3 | always false | 5 |

**X12** `65740c198`

| Mutant | What it does | Seen by |
|---|---|---|
| X12.1 | IsOperatorDunder in place of the comparison test | 42 |
| X12.2 | the test negated | 339 |
| X12.3 | __eq__ alone counts | 19 |

**I2** `5afaea25e`

| Mutant | What it does | Seen by |
|---|---|---|
| I2.1 | no canonical module name | 3 |
| I2.2 | parentheses not unwrapped | 2 |
| I2.3 | the member's name not tested | 3 |
| I2.4 | the first parameters kept | 2 |
| I2.5 | >= for > | 2 |

**I3** `8d153ac19`

| Mutant | What it does | Seen by |
|---|---|---|
| I3.1 | without a colon the whole field is the spec | 2 |
| I3.2 | the nested split before the outer index | 1 |
| I3.3 | a deeper nesting accepted | 1 |
| I3.4 | the test for a brace turned round | 5 |

**B5** `ddffd0434`

| Mutant | What it does | Seen by |
|---|---|---|
| B5.1 | the validator reads the answer turned round | 8 |
| B5.2 | the validator swaps the operands | 1 |
| B5.3 | an ordering without the bound | 2 |
| B5.4 | equality answers null | 1 |
| B5.5 | the validator takes every operator on a type parameter | 1 (full record) |

**B6** `c99042c63`

| Mutant | What it does | Seen by |
|---|---|---|
| B6.1 | no look-up by name | 1 |
| B6.2 | a string enum counts as int-backed | 3 |
| B6.3 | every user type is an enum | 12 |
| B6.4 | IntBackedEnumOf takes off no nullable layer | 1 |
| B6.5 | the right operand of a cross-enum test keeps its nullable | **hole**, closed by `r1077` |
| B6.6 | every named type is an enum symbol | 19 |
| B6.7 | two string enums count as different | 13 (full record) |

**B8** `7aac4491f`

| Mutant | What it does | Seen by |
|---|---|---|
| B8.1 | no element of a CLR iterator | 114 |
| B8.2 | no walk over the base type | 114 |
| B8.3 | the inference does not ask it (this caller only) | 83 |

**B9** `d07784c02`

| Mutant | What it does | Seen by |
|---|---|---|
| B9.1 | the None side is returned | 7 |
| B9.2 | no test of the operator | 4 |
| B9.3 | a struct is taken for a reference type | 1 |
| B9.4 | an interface is no reference type | 1 |
| B9.5 | AdmitsNullPattern does not read the CLR type | nothing; changes nothing |
| B9.6 | AdmitsNullPattern: a type of no known kind is a reference | **hole**, closed by `r1074` |
| B9.7 | a delegate is no reference type | 1 |
| B9.8 | the CLR rule is asked for a user operand too (the None side of the CLR rule only) | 2 |

**B11** `c2c3d4d3a`

| Mutant | What it does | Seen by |
|---|---|---|
| B11.1 | CLR before the declared type | 8 |
| B11.2 | no tuple arm | 1 |
| B11.3 | no named method | 1 |
| B11.4 | no CLR arm for a unary operator | 4 |
| B11.5 | no declared arm for a unary operator | 9 |
| B11.6 | no arm for a type parameter | 1 |
| B11.7 | no enum arm | 5 |
| B11.8 | the enum arm takes every operator | 3 |
| B11.9 | CLR before the declared type, unary | 4 |

**B12** `cf4231677`

| Mutant | What it does | Seen by |
|---|---|---|
| B12.1 | a shift promoted by the right operand | 10 |
| B12.2 | a comparison of numbers without the promotion test | 2 |
| B12.3 | < of two str dropped | 7 |
| B12.4 | a bitwise operator promotes the left operand alone | 3 |
| B12.5 | every operator over a bounded type parameter | **hole**, closed by `r1076` |
| B12.6 | >= over a bounded type parameter dropped | **hole**, closed by `r1080` |
| B12.7 | the comparisons of bytes dropped | **hole**, closed by `r1075` |

**B10** `05ae0ed59`

| Mutant | What it does | Seen by |
|---|---|---|
| B10.1 | an optional right keeps a nullable left too | 1 |
| B10.2 | never the left | 2 |
| B10.3 | the payload of the right not asked | 5 |
| B10.4 | the payloads compared the wrong way | 2 |
| B10.5 | the first test the wrong way | 2 |
| B10.6 | a nullable right keeps an optional left only | 1 |

**B2** `e43aca26d`

| Mutant | What it does | Seen by |
|---|---|---|
| B2.1 | the producer test dropped | 7 |
| B2.2 | Void tested before the unpeeling | 1 |
| B2.3 | no Substitute for __reversed__ | 2 |
| B2.4 | __reversed__ read from the type's own methods | 1 |
| B2.5 | no Substitute for __iter__ | 4 |
| B2.6 | an element of type None is handed out | nothing; changes nothing |
| B2.7 | an unknown element is handed out | **hole**, closed by `r1081` |
| B2.8 | a declared type: __iter__ through the base chain | **hole**, closed by `r1079` |

**B13** `7caf1a901`

| Mutant | What it does | Seen by |
|---|---|---|
| B13.1 | no protocol table | 12 |
| B13.2 | no walk over the base chain | 1 |
| B13.3 | no operator table | nothing; changes nothing |
| B13.4 | a slice reads the inherited overloads | **hole**, closed by `r1078` |
| B13.5 | a slice reads no declared overload | 3 |
| B13.6 | the typed indexers read no declared overload | 4 |
| B13.7 | an index on a declared type reads the setter | 4 |

**B15** `9e26ce2b4`

| Mutant | What it does | Seen by |
|---|---|---|
| B15.1 | no 0 before the hex digits | 2 |
| B15.2 | radix 8 for 0b | 2 |
| B15.3 | the evaluator refuses every literal | 451 |
| B15.4 | malformed text answers true in the evaluator | 1 |
| B15.5 | the no-0 in the evaluator only: a hex literal by its sign | 1 |
| B15.6 | radix 2 for 0o | 1 |

**B16** `bd270deb9`

| Mutant | What it does | Seen by |
|---|---|---|
| B16.1 | the loop starts at 1 | 72 |
| B16.2 | the loop runs to the count of the parameters | 13 |
| B16.3 | the last argument left out when all are given | 24 |

**Z1.6** `b276633a8`

| Mutant | What it does | Seen by |
|---|---|---|
| Z1.6.1 | hash() is long | 9 |

**B3** `964f2b597`

| Mutant | What it does | Seen by |
|---|---|---|
| B3.1 | case 8 without its second half | 3 |
| B3.2 | the tuple loop drops the failure | 1 |
| B3.3 | CheckConstraints returns after the first bound | 6 |
| B3.4 | CheckWrittenTypeArguments always succeeds | 2 |
| B3.5 | the CLR loop answers null on a failure | 1 |
| B3.6 | the loop over type arguments drops the failure | 2 |
| B3.7 | the loop over function parameters drops the failure | 5 |
| B3.8 | the return type of a function not unified | 22 |
| B3.9 | the loop over an instantiated supertype drops the failure | 2 |
| B3.10 | the constraints of inferred types not reported | 6 |
| B3.11 | UnifyTypes answers its bindings on a failure | 4 |
| B3.12 | case 8: the failure of the ok half dropped | **hole**, closed by `r1084` |
| B3.13 | the variance not handed on to a type parameter | `GenericTypeInferenceServiceTests.UnifyTypes_CovariantPosition_WidensToMoreGeneralType` (ci-88); later `r1083` |
| B3.14 | two types are compatible only when the new one fits the old | 7 |
| B3.15 | two types are compatible only when the old one fits the new | 6 |
| B3.16 | a failed supertype falls through to the CLR walk | 1 |
| B3.17 | the CLR walk not asked | 2 |
| B3.18 | written arguments called inferred | 2 |

**E3** `0e67fe314`

| Mutant | What it does | Seen by |
|---|---|---|
| E3-1 | a constructed generic names nothing | 25 (probes 4, wrong 21), 6 problems |
| E3-2 | a .NET type names nothing | 101 (probes 24, shapes 8, wrong 69), 49 problems |
| E3-3 | a nullable type names what it wraps | 1 (wrong 1) |
| E3-4 | a cast reads its target twice | 4 (probes 2, wrong 2), 4 problems |
| E3-5 | a constraint is asked of itself | 3 (wrong 3) |
| E3-s1 | no generic definition at one caller: guarded use in async | nothing; changes nothing |
| E3-s2 | no generic definition at one caller: cast, same declaration (source) | nothing; changes nothing |
| E3-s3 | no generic definition at one caller: cast, unrelated declarations (source) | 1 (wrong 1) |
| E3-s4 | no generic definition at one caller: cast, unrelated declarations (target) | 1 (wrong 1) |
| E3-s5 | no generic definition at one caller: except handler reachability | **hole**, closed by `r1099` |
| E3-s6 | no generic definition at one caller: the constraint | 1 (wrong 1) |
| E3-s7 | no generic definition at one caller: a constraint that a type parameter has itself | 25 (a 2, b 1, echo 1, variants 21; full record only), 7 problems; also `r1100` |
| E3-s8 | no generic definition at one caller: the type asked of a constraint | 2 (wrong 2) |
| E3-s9 | no generic definition at one caller: the symbol of a type argument | nothing; changes nothing |
| E3-s10 | no generic definition at one caller: format spec of a string hole | 2 (wrong 2) |
| E3-s11 | no generic definition at one caller: slice protocol | 1 (wrong 1) |
| E3-s12 | no generic definition at one caller: operator over an inherited dunder | 7 (probes 1, wrong 6) |
| E3-s13 | no generic definition at one caller: exception subtype | 5 (wrong 5) |
| E3-s14 | no generic definition at one caller: class pattern | 2 (wrong 2) |
| E3-s15 | no generic definition at one caller: binary operator | 15 (probes 5, wrong 10), 8 problems |
| E3-s16 | no generic definition at one caller: reflected comparison | 17 (a 2, b 1, crowded 1, lsp 1, variants 11, warm 1; full record only) |
| E3-s17 | no generic definition at one caller: whether the left operand has the dunder | 8 (probes 4, wrong 4) |
| E3-s18 | no generic definition at one caller: comparison with None | **hole**, closed by `r1098` |
| E3-s19 | no generic definition at one caller: unary operator | 3 (probes 2, wrong 1), 4 problems |
| E3-s20 | no generic definition at one caller: index read | nothing; changes nothing |
| E3-s21 | no generic definition at one caller: index write | 1 (wrong 1) |
| E3-s22 | no generic definition at one caller: initializer cycle | nothing; changes nothing |

**E4** `5876bda88`

| Mutant | What it does | Seen by |
|---|---|---|
| E4-2 | Optional is unwrapped too | 6 (wrong 6) |
| E4-s1 | one layer only at one caller: two enums compared | **hole**, closed by `r1101` |
| E4-s2 | one layer only at one caller: comparison of nullables | nothing; changes nothing |
| E4-s3 | one layer only at one caller: iteration | 1 (wrong 1) |
| E4-s4 | one layer only at one caller: keys of a dict | **hole**, closed by `r1101` |
| E4-s5 | one layer only at one caller: index read | 1 (wrong 1) |
| E4-s6 | one layer only at one caller: index write | **hole**, closed by `r1101` |
| E4-s7 | one layer only at one caller: the overload that takes a key | **hole**, closed by `r1101` |
| E4-s8 | one layer only at one caller: the value an indexer takes | **hole**, closed by `r1101` |

**E5** `f2fb1639d`

| Mutant | What it does | Seen by |
|---|---|---|
| E5-1 | the index counts self | 38 (probes 4, shapes 31, wrong 3), 6 problems |
| E5-2 | 0 when there is none | 1156 (d 2, probes 154, shapes 397, wrong 603), 127 problems |
| E5-4 | no variadic at a call | 1125 (probes 139, shapes 567, wrong 419), 682 problems |
| E5-5 | no variadic at a pipe | 6 (probes 1, wrong 5), 3 problems |

**E6** `f47290790`

| Mutant | What it does | Seen by |
|---|---|---|
| E6-1 | display names compared | 5 (shapes 4, wrong 1) |
| E6-2 | UserDefinedType is equal only to itself | 52 (probes 14, shapes 11, wrong 27), 45 problems |
| E6-3 | TypeParameterType is equal only to itself | 3 (wrong 3) |
| E6-4 | GenericFunctionType is equal only to itself | test: `SemanticTypeIdentityTotalityTests.EqualPair_KeysAgree(GenericFunctionType)` |
| E6-5 | UnionType is equal only to itself | test: `SemanticTypeIdentityTotalityTests.EqualPair_KeysAgree(UnionType)` |
| E6-6 | null equals | 1297 (d 1, probes 112, registry 1, shapes 632, wrong 551), 272 problems |

**E7** `4e2e9f5e9`

| Mutant | What it does | Seen by |
|---|---|---|
| E7-1 | without the enclosing types | 3 (a 1, b 1, limits 1; full record only) |
| E7-2 | without the file | 3 (wrong 3) |
| E7-3 | enclosing types behind the name | nothing; changes nothing |
| E7-4 | an empty module falls through to the file | nothing; changes nothing |
| E7-5 | without the module | 2 (shapes 2) |

**E9** `2dc28d7df`

| Mutant | What it does | Seen by |
|---|---|---|
| E9-1 | only a builtin may be taken over | 94 (probes 15, shapes 2, wrong 77), 47 problems |
| E9-3 | a constant may be taken over | **hole**, closed by `ScopeUpdateShadowingTests.Define_AVariableAndAConstantOfOneName_ThrowsAndLeavesTheFirst` |
| E9-3b | a variable may become a constant | **hole**, closed by `ScopeUpdateShadowingTests.Define_AVariableAndAConstantOfOneName_ThrowsAndLeavesTheFirst` |
| E9-4 | the name is bound before the refusal | 87 (crowded 77, variants 10; full record only) |

**E12** `1285b05db`

| Mutant | What it does | Seen by |
|---|---|---|
| E12-1 | names from the outermost scope inwards | 12 (wrong 12) |
| E12-2 | names of the current scope only | 202 (shapes 71, wrong 131) |
| E12-4 | the names are read lazily | nothing; changes nothing |

**E13** `53c0b851f`

| Mutant | What it does | Seen by |
|---|---|---|
| E13-1 | a type of the catalog that is no number counts | 55 (d 1, probes 14, wrong 40), 30 problems |
| E13-3 | a number by its name | test: `TypeUtilsTests.IsNumeric_ABuiltinWithoutItsClrType_IsNotOne` |
| E13-4 | decimal is no number | 10 (probes 2, wrong 8), 4 problems |
| E13-5 | the narrow integers are no numbers | 11 (probes 1, wrong 10), 2 problems |

**B4** `c3690692f`

| Mutant | What it does | Seen by |
|---|---|---|
| B4-1 | the first parameter is left out | 327 (d 2, probes 30, shapes 127, wrong 168), 99 problems |
| B4-2 | arguments in the opposite order | 105 (d 1, probes 4, shapes 52, wrong 48), 56 problems |
| B4-3 | over the parameters alone | 35 (shapes 12, wrong 23), 10 problems |
| B4-4 | the walker takes unequal counts | 2 (probes 1, wrong 1) |
| B4-6 | a receiver with a wrong count binds | nothing; changes nothing |
| B4-7 | a name written twice throws | nothing; changes nothing |
| B4-s1 | an empty map at one caller: default of a type parameter | 2 (wrong 2) |
| B4-s2 | an empty map at one caller: generic alias | 9 (shapes 6, wrong 3), 5 problems |
| B4-s3 | an empty map at one caller: interface bridge | 1 (wrong 1) |
| B4-s4 | an empty map at one caller: walker over instantiations | 29 (probes 1, wrong 28), 2 problems |
| B4-s5 | an empty map at one caller: pending overload selection | nothing; changes nothing |
| B4-s6 | an empty map at one caller: written type arguments of a constructor | 11 (shapes 4, wrong 7) |
| B4-s7 | an empty map at one caller: inferred arguments of a generic function | 10 (wrong 10) |
| B4-s8 | an empty map at one caller: written binding of formals | 7 (wrong 7) |
| B4-s9 | an empty map at one caller: Invoke of a generic delegate | 13 (shapes 4, wrong 9) |
| B4-s10 | an empty map at one caller: substitution in the checker | 285 (d 2, probes 27, shapes 121, wrong 135), 92 problems |
| B4-s11 | an empty map at one caller: receiver | 15 (probes 2, wrong 13) |
| B4-s12 | an empty map at one caller: struct cycle | **hole**, closed by `r1102` |
| B4-s13 | an empty map at one caller: generic candidate of an overload set | 19 (probes 2, wrong 17), 4 problems |
| B4-s14 | the overload path closes nothing over the receiver | 8 (probes 1, wrong 7) |
| B4-s15 | a call with unequal counts binds what it can | nothing; changes nothing |
| B4-s16 | the checker substitutes with unequal counts | nothing; changes nothing |

**D1** `fe6990370`

| Mutant | What it does | Seen by |
|---|---|---|
| D1-1 | names of a failed from-import are no root cause | 2 (wrong 2) |
| D1-2 | placeholder exported under the imported name, not the alias | 4 (wrong 4) |
| D1-3 | flag false for a plain import that is not found | 5 (wrong 5) |
| D1-3b | flag false for a redirected plain import | 2 (wrong 2) |
| D1-3c | flag false for a from-import that is not found | test: `PackageResolverTests.ResolvePackage_ImportNonExistentModule_ContinuesProcessing` |
| D1-4 | log line per name dropped | 15 (shapes 3, wrong 12) |
| D1-5 | suffix without its leading space | 126 (registry 7, shapes 94, wrong 25) |
| D1-5b | the outside-of-project report loses the file | 92 (shapes 92) |
| D1-5c | the module-not-found report loses the file | 24 (registry 7, shapes 3, wrong 14) |
| D1-6 | flag true for every from-import | **hole**, closed by `ImportErrorRecoveryTests.ResolveFromImport_MarksAMissingModuleAsErrorRecovery_AndNotARefusedOne` |
| D1-7 | namedtuple answers without placeholders | 2 (wrong 2) |
| D1-8 | __future__ answers without placeholders | 4 (wrong 4) |
| D1-9 | typing/dataclasses answer without placeholders | 5 (wrong 5) |
| D1-10 | placeholder placed at the statement, not at its name | 18 (wrong 18) |
| D1-11 | path of the answer without the module name | 5 (wrong 5) |
| D1-12 | the missing module is reported, but is no root cause | 2 (wrong 2) |

**D2** `a5fcef5d5`

| Mutant | What it does | Seen by |
|---|---|---|
| D2-1 | dataclasses reports the code of typing | 4 (wrong 4) |
| D2-2 | names of dataclasses get the text of typing | 4 (wrong 4) |
| D2-3 | a star is told as a name | 1 (wrong 1) |
| D2-4 | a name is told at the statement | 5 (wrong 5) |
| D2-5 | a plain import is told at the statement | 2 (wrong 2) |
| D2-6 | the module text of typing for dataclasses | 2 (wrong 2) |

**D4** `2b3470aa0`

| Mutant | What it does | Seen by |
|---|---|---|
| D4-1 | the first function of a name is the export | 110 (probes 16, shapes 22, wrong 72) |
| D4-3 | a re-exported function is filed with its overloads | 20 (shapes 15, wrong 5) |
| D4-4 | overloads filed in the opposite order | 109 (probes 16, shapes 21, wrong 72) |
| D4-5 | the loader exports a function without its overloads | 252 (probes 10, shapes 198, wrong 44) |
| D4-6 | a .NET module exports a function without its overloads | 94 (probes 27, wrong 67), 8 problems |
| D4-7 | a .NET namespace that is a module class adds no function | nothing; changes nothing |

**D5** `2b4845c04`

| Mutant | What it does | Seen by |
|---|---|---|
| D5-1 | packages in the opposite order | 16 (probes 2, shapes 10, wrong 4) |
| D5-2 | the stem __init__ stays in the name | 22 (probes 6, shapes 11, wrong 5) |
| D5-3 | one parent package only | 16 (probes 2, shapes 10, wrong 4) |
| D5-4 | the loader names a module by its file alone | 30 (probes 8, shapes 14, wrong 8) |

**D6** `fa2b09553`

| Mutant | What it does | Seen by |
|---|---|---|
| D6-1 | the word package is never logged | 6 (probes 1, shapes 3, wrong 2) |
| D6-2 | no canonical name on a relative result | 15 (probes 3, shapes 10, wrong 2) |
| D6-3 | canonical name of the directory above | 15 (probes 3, shapes 10, wrong 2) |
| D6-4 | no search path on a relative result | nothing; changes nothing |
| D6-5 | a package reached by its name is logged as a file | 5 (probes 1, shapes 2, wrong 2) |

**D8** `cf17b20fd`

| Mutant | What it does | Seen by |
|---|---|---|
| D8-1 | only the top of the import chain is asked | no record: the compiler overflows its stack |
| D8-2 | the chain is not popped | 1009 (d 1, probes 15, shapes 892, wrong 101) |
| D8-3 | an ancestor loaded by reference counts as imported | 2 (probes 2) |
| D8-3b | an ancestor package counts as imported | 25 (probes 6, shapes 12, wrong 7) |
| D8-4 | the module name lost as the last operand | 596 (probes 8, shapes 449, wrong 139) |
| D8-5 | a stub is not marked as one | 9 (shapes 5, wrong 4) |
| D8-6 | the text of a cycle is not reversed | **hole**, closed by `ModuleLoaderTests.LoadModule_ACycleWhoseFileIsGone_NamesTheFilesInTheOrderOfTheImports` |

**D9** `2a0b8df09`

| Mutant | What it does | Seen by |
|---|---|---|
| D9-1 | a function joins the stub | 9 (shapes 7, wrong 2) |
| D9-2 | an alias joins the stub | 4 (shapes 3, wrong 1) |
| D9-3 | UnionDef left out of the stub | 9 (shapes 8, wrong 1), 7 problems |
| D9-4 | DelegateDef left out of the stub | 9 (shapes 8, wrong 1), 7 problems |
| D9-6 | EnumDef left out of the stub | 7 (shapes 6, wrong 1), 4 problems |
| D9-7 | StructDef left out of the stub | 6 (shapes 6), 4 problems |
| D9-8 | InterfaceDef left out of the stub | 7 (shapes 6, wrong 1), 4 problems |
| D9-5 | a nested delegate is not extracted | 2 (shapes 2) |
| D9-9 | a nested union is not extracted | 2 (shapes 2) |
| D9-10 | a nested enum is not extracted | 9 (shapes 7, wrong 2) |
| D9-11 | a nested struct is not extracted | 4 (probes 1, shapes 2, wrong 1) |
| D9-12 | a nested interface is not extracted | 2 (shapes 2) |

**D13** `5acb4b5dd`

| Mutant | What it does | Seen by |
|---|---|---|
| D13-1 | a refused private name is not re-exported | 2 (wrong 2) |
| D13-2 | the deferred name is the imported one, not the bound one | 4 (shapes 1, wrong 3) |
| D13-3 | re-exported under the imported name | 70 (probes 5, shapes 19, wrong 46), 2 problems |

**D14** `429817edc`

| Mutant | What it does | Seen by |
|---|---|---|
| D14-1 | an alias is cloned too | 29 (probes 1, shapes 21, wrong 7) |
| D14-2 | a clone forgets what it was made from | 430 (probes 21, shapes 354, wrong 55) |
| D14-3 | a star leaves out only names with two underscores | 14 (shapes 10, wrong 4) |
| D14-4 | a re-exporting star passes every name on | 11 (shapes 10, wrong 1) |
| D14-5 | a variable is not cloned | 272 (probes 3, shapes 246, wrong 23), 5 problems |
| D14-6 | the star of the importer binds every name | 13 (shapes 9, wrong 4) |
| D14-7 | an alias keeps the escape of the declaration | test: `ModuleMemberQualificationMatrixTests.CrossModule_ImportedMember_IsSpelledByItsDeclaration(escaped_property_aliased)`; also `r1093` |
| D14-8 | a clone is not marked as re-exported | 432 (probes 21, shapes 356, wrong 55) |
| D14-9 | a clone keeps the place of the declaration | 428 (probes 21, shapes 354, wrong 53) |

**Z2** `3f6769f2c`

| Mutant | What it does | Seen by |
|---|---|---|
| Z2-1 | the module registry is not kept | 2249 (d 2, probes 199, registry 7, shapes 1007, wrong 1034), 334 problems |
| Z2-2 | the binding store of the build is ignored | 2250 (d 2, probes 199, registry 7, shapes 1008, wrong 1034), 771 problems |
| Z2-3 | the dependency recorder is not kept | 2215 (d 2, probes 199, shapes 980, wrong 1034), 136 problems |
| Z2-4 | the loader does not log | 1009 (d 1, probes 15, shapes 892, wrong 101) |
| Z2-5 | the resolver does not log | 1061 (d 1, probes 19, shapes 914, wrong 127) |

**E1** `9ad8a8836`

| Mutant | What it does | Seen by |
|---|---|---|
| E1-1 | type parameters of a class defined before its scope | 167 (probes 16, shapes 13, wrong 138), 15 problems |
| E1-2 | left out for a union | 1 (wrong 1) |
| E1-3 | defined after the members of an interface | 1 (wrong 1) |
| E1-4 | left out for a struct | 1 (wrong 1) |
| E1-5 | left out for a delegate | 5 (crowded 5; full record only) |
| E1-6 | left out for an interface | 1 (wrong 1) |
| E1-7 | a second parameter of one name is let through | 78 (crowded 70, variants 8; full record only); also `r1097` |
| E1-8 | a type parameter without its line | 1 (wrong 1) |

**E2** `92165fa75`

| Mutant | What it does | Seen by |
|---|---|---|
| E2-1 | a late-bound default is not marked | 19 (probes 7, shapes 3, wrong 9), 3 problems |
| E2-2 | positional-only and keyword-only swapped | 78 (probes 10, shapes 48, wrong 20), 24 problems |
| E2-3 | *args is no variadic | 158 (probes 9, shapes 121, wrong 28), 67 problems |
| E2-4 | the loader and the checker mark late-bound defaults too | 9 (probes 1, shapes 5, wrong 3) |
| E2-5 | self of a module function typed as an owner by the loader | 4 (shapes 3, wrong 1) |
| E2-6 | every parameter named self is the owner | 4 (shapes 3, wrong 1) |
| E2-7 | the modifier of a parameter dropped | 36 (probes 4, shapes 3, wrong 29) |
| E2-8 | the default value dropped | 188 (d 1, probes 22, shapes 86, wrong 79) |
| E2-9 | the escape of a parameter dropped | 30 (probes 19, shapes 6, wrong 5) |
| E2-10 | type parameter names of an imported function not collected | 20 (probes 2, shapes 12, wrong 6) |
| E2-11 | the checker marks the parameters of a nested def late-bound | 1 (probes 1) |
| E2-12 | the checker loses the type of a resolved parameter | 2 (wrong 2) |
| E2-13 | HasDefault dropped | 225 (d 1, probes 22, shapes 123, wrong 79), 94 problems |

**X2** `20b5b1e3b`

| Mutant | What it does | Seen by |
|---|---|---|
| X2-1 | no signature key | 2243 (d 2, probes 199, shapes 1008, wrong 1034), 20 problems |
| X2-2 | no must-use | 18 (shapes 11, wrong 7) |
| X2-3 | no explicit access | 17 (shapes 11, wrong 6) |
| X2-4 | no escape | 89 (probes 3, shapes 66, wrong 20), 3 problems |
| X2-5 | Void for an unresolved return type of a function | 3 (wrong 3) |
| X2-5b | Void for an unresolved return type of a method | 174 (probes 17, shapes 52, wrong 105), 4 problems |
| X2-6 | no documentation | 16 (probes 8, shapes 6, wrong 2) |
| X2-7 | no deprecation | 13 (shapes 8, wrong 5) |
| X2-8 | no end column of the name | 2243 (d 2, probes 199, shapes 1008, wrong 1034) |
| X2-9 | the loader passes no classification for a method | 112 (d 1, probes 4, shapes 88, wrong 19), 4 problems |
| X2-10 | the loader takes the access of a method from its name | 12 (shapes 10, wrong 2) |
| X2-11 | the resolver takes the access of a function from its name | 19 (probes 1, shapes 11, wrong 7) |
| X2-12 | no type parameters | 125 (probes 11, shapes 15, wrong 99), 6 problems |
| X2-13 | the loader gives a function no file | 255 (probes 10, shapes 201, wrong 44) |
| X2-14 | a method is never virtual | 72 (probes 2, shapes 49, wrong 21), 8 problems |
| X2-15 | the loader makes every function public | 19 (shapes 12, wrong 7) |
| X2-16 | Unknown for a function that writes no return type, in the loader | 7 (shapes 5, wrong 2) |
| X2-17 | no span | 2257 (d 2, probes 199, registry 14, shapes 1008, wrong 1034), 1126 problems |
| X2-18 | a method is never an override | 152 (d 1, probes 16, shapes 85, wrong 50), 2 problems |
| X2-19 | a method is never static | 104 (probes 10, shapes 51, wrong 43), 23 problems |

**X3** `f2a2c8734`

| Mutant | What it does | Seen by |
|---|---|---|
| X3-1 | Invoke named after the delegate | 122 (probes 9, shapes 59, wrong 54), 15 problems |
| X3-2 | Invoke is not abstract | 122 (probes 9, shapes 59, wrong 54) |
| X3-3 | Void for the unresolved return type | 3 (shapes 3); also `r1096` |
| X3-4 | Invoke has no file | 116 (probes 9, shapes 53, wrong 54) |
| X3-5 | the loader answers Unknown for a delegate that returns nothing | 9 (shapes 7, wrong 2) |

**X4** `349ddf89a`

| Mutant | What it does | Seen by |
|---|---|---|
| X4-1 | a field has no default | 1254 (probes 34, shapes 982, wrong 238), 5 problems |
| X4-2 | every owner is a class | 10 (shapes 6, wrong 4), 3 problems |
| X4-3 | no field is final | 18 (shapes 11, wrong 7) |
| X4-4 | no explicit access | 15 (shapes 11, wrong 4) |
| X4-5 | no field is a constant | 50 (probes 5, shapes 9, wrong 36), 4 problems |
| X4-6 | the loader gives a field no file | 931 (probes 10, shapes 871, wrong 50) |
| X4-7 | no field is static | 65 (probes 6, shapes 6, wrong 53), 8 problems |
| X4-8 | no escape | 6 (probes 4, wrong 2) |
| X4-9 | no column of the name | 1434 (d 2, probes 85, shapes 989, wrong 358) |

**D16** `aa6ec59f1`

| Mutant | What it does | Seen by |
|---|---|---|
| D16-1 | an enum member is no constant | 200 (probes 16, shapes 105, wrong 79) |
| D16-2 | an enum member is not static | 200 (probes 16, shapes 105, wrong 79) |
| D16-3 | no escape | 10 (shapes 6, wrong 4) |
| D16-4 | no span | 200 (probes 16, shapes 105, wrong 79) |
| D16-5 | no line of the name | 200 (probes 16, shapes 105, wrong 79) |
| D16-6 | no end column of the name | 200 (probes 16, shapes 105, wrong 79) |

**X6** `2eb918f30`

| Mutant | What it does | Seen by |
|---|---|---|
| X6-1 | a case has no base | 169 (probes 7, shapes 112, wrong 50), 38 problems |
| X6-2 | a case has no type parameters | 23 (probes 2, shapes 8, wrong 13) |
| X6-3 | a case has no module | 88 (shapes 83, wrong 5) |
| X6-4 | the fields of an imported case do not know the type parameters | 8 (shapes 7, wrong 1) |
| X6-5 | a case has no file | 163 (probes 7, shapes 106, wrong 50) |

**D15** `42c801c34`

| Mutant | What it does | Seen by |
|---|---|---|
| D15-1 | the loader counts a property without self as static | 6 (shapes 5, wrong 1) |
| D15-1b | the resolver reads @static alone for a property | 7 (probes 2, shapes 3, wrong 2), 7 problems |
| D15-2 | access of the setter by the rule of the getter | **hole**, closed by `r1094` |
| D15-2b | a joined setter keeps the access recorded before | 15 (probes 4, shapes 8, wrong 3) |
| D15-3 | no explicit interface | 6 (probes 2, wrong 4), 14 problems |
| D15-4 | a second getter changes the access | 1 (wrong 1) |
| D15-5 | init is not counted as a setter in a join | 3 (shapes 2, wrong 1) |
| D15-6 | abstractness of the second half | 2 (probes 1, wrong 1) |
| D15-7 | an event forgets its first half: remove | 7 (crowded 3, variants 4; full record only) |
| D15-8 | the access of remove is not taken in a join | 1 (probes 1) |
| D15-9 | the loader reads no @static on an event | 2 (shapes 2) |
| D15-10 | observers dropped | 9 (probes 3, wrong 6) |
| D15-11 | the loader takes no owner for abstract (property) | **hole**, closed by `r1095` |
| D15-12 | an event is never abstract | 8 (probes 4, wrong 4) |
| D15-13 | no escape on an event | 4 (wrong 4) |
| D15-14 | the resolver joins no second half of an event | 19 (probes 6, shapes 3, wrong 10) |
| D15-15 | the loader joins no second half of a property | 10 (shapes 7, wrong 3) |
| D15-16 | a class rule for the access of a struct property | 10 (shapes 6, wrong 4), 3 problems |
| D15-17 | a class rule for the access of a struct event | 1 (wrong 1) |

**X8** `b8d9d15a1`

| Mutant | What it does | Seen by |
|---|---|---|
| X8-1 | not marked as a module property | 46 (probes 2, shapes 13, wrong 31), 7 problems |
| X8-2 | the loader makes every module property public | 7 (shapes 5, wrong 2) |
| X8-3 | no setter | 8 (probes 1, shapes 2, wrong 5) |
| X8-4 | no default | 35 (probes 2, shapes 13, wrong 20) |
| X8-5 | no escape | **hole**, closed by `r1095` |
| X8-6 | the resolver takes the access from the name | 5 (probes 1, shapes 2, wrong 2) |
| X8-7 | the loader gives a module property no file | 17 (shapes 12, wrong 5) |
| X8-8 | no span | 46 (probes 2, shapes 13, wrong 31) |

**D12** `f36fc67e2`

| Mutant | What it does | Seen by |
|---|---|---|
| D12-1 | a union method without a body is not abstract | 1 (wrong 1) |
| D12-2 | an interface records constructors | 1 (wrong 1) |
| D12-3 | the methods of a struct extracted as those of a class | 6 (shapes 5, wrong 1) |
| D12-4 | another dunder is the constructor of a class | 107 (probes 8, shapes 87, wrong 12) |
| D12-4b | another dunder is the constructor of a struct | 6 (shapes 5, wrong 1) |
| D12-5 | a union method does not know the type parameters | **hole**, closed by `r1095` |
| D12-6 | an abstract class counts as concrete for its methods | **hole**, closed by `r1095` |
| D12-7 | self of an interface method has another name | 97 (probes 4, shapes 79, wrong 14) |

**G14** `70975a893`

| Mutant | What it does | Seen by |
|---|---|---|
| G14-1 | an equal signature is not refused | 3 (wrong 3) |
| G14-2 | the list of overloads is not registered | 81 (shapes 20, wrong 61), 14 problems |
| G14-3 | a function takes over any name | **hole**, closed by `NameResolverTests.AFunctionOverAVariable_IsRefusedAndLeavesTheVariable` |
| G14-4 | a builtin is not taken over | 3 (shapes 2, wrong 1), 2 problems |
| G14-5 | a function registered before is taken again | nothing; changes nothing |
| G14-6 | an overload registered before is taken again | 83 (shapes 22, wrong 61), 16 problems |

**H1** `1124573b9`

| Mutant | What it does | Seen by |
|---|---|---|
| H1.1 | <= for >= | 1 |
| H1.2 | a float32 above a float64 | 1 |
| H1.3 | a decimal below the integers | 1 |
| H1.4 | always the right one | 1 |
| H1.5 | a uint32 answers int32 | 2 |
| H1.a | a tie of an integer and a float answers the integer | 1 |

**B14** `83ca6fede`

| Mutant | What it does | Seen by |
|---|---|---|
| B14.1 | eligibility: int and long only | **hole**, closed by `r1115` |
| B14.2 | the ! of EnsureFolded dropped | 1 |
| B14.3 | eligibility: any number | 1 |
| B14.4 | the test of the sign swapped | 1 |
| B14.5 | an integer power answers float64 | 1 |
| B14.a | EnsureFolded: int and long only | **hole**, closed by `r1112` |
| B14.b | an exported const: int and long only | nothing; changes nothing |
| B14.c | the loader folds int and long only | nothing; changes nothing |
| B14.d | the checker folds int and long only | 1 |
| B14.e | a signed integer to a decimal not implicit | 1 |
| B14.f | an unsigned integer to a float not implicit | test: `NarrowWidthArithmeticMatrixTests.MatrixProgramBehavesAsTheRulePredicts`, 8 rows red; also `r1113` |
| B14.g | the widening of an unsigned integer lost | 2 (four whole legs) |
| B14.h | no cast from a char to an unsigned integer | **hole**, closed by `PrimitiveCatalogTests.CanExplicitlyConvert_ReturnsExpectedResult` |
| B14.i | no cast from an unsigned integer to a char | **hole**, closed by `PrimitiveCatalogTests.CanExplicitlyConvert_ReturnsExpectedResult` |
| B14.j | a uint64 exponent not asked for | 1 |
| B14.k | an unsigned type is no integer | 1 |

**F14a** `d57bf74e4`

| Mutant | What it does | Seen by |
|---|---|---|
| F14a.1 | no arm for object | 1 |
| F14a.2 | the type void not known | 3 |
| F14a.3 | a float32 answers float64 | 3 |
| F14a.a | an object that the catalog knows by another spelling answers nothing | nothing; changes nothing |

**H5** `8c3250975`

| Mutant | What it does | Seen by |
|---|---|---|
| H5.c | control: the rows without a conversion registered too | 16 |

**H2** `0cd96dfb8`

| Mutant | What it does | Seen by |
|---|---|---|
| H2.1 | no arm for an enum | 6 |
| H2.2 | MulticastDelegate counted as a delegate | 4 |
| H2.4 | an interface is a class | 5 |
| H2.5 | a struct is a class | 7 |
| H2.a | bridge, plain type: always a class | 3 |
| H2.b | bridge, definition: always a class | 4 |
| H2.c | registry, CLR fallback: always a class | 1 |
| H2.d | module registry: always a class | 5 |
| H2.e | discovery: no Invoke | **hole**, closed by `LibraryReferenceMatrixTests.ADelegateOfAReferencedLibrary_IsImportable_ColdAndWarm` |
| H2.f | bridge, definition: no Invoke | **hole**, closed by `r1117` |
| H2.g | registry, CLR fallback: no Invoke | 1 (four whole legs) |
| H2.h | module registry: no Invoke | 5 |
| H2.i | bridge, plain type: no Invoke | 9 (four whole legs) |

**H3** `b8221922c`

| Mutant | What it does | Seen by |
|---|---|---|
| H3.1 | a float64 by G9 | 8 (four whole legs) |
| H3.2 | a bool in its .NET spelling | 2 |
| H3.3 | an attribute with one argument answers null | 2 |
| H3.4 | a wrong attribute for the steer of a keyword | 1 |
| H3.a | a wrong attribute for the name of a field | 3 (four whole legs) |
| H3.b | a wrong attribute for a format spec | 1 |
| H3.c | no default value for a method of str | **hole**, closed by `BuiltinRegistryTests.AStrMethod_KeepsTheDefaultOfItsParameter` |
| H3.d | only the first attribute asked | 2 |

**H4** `9fd619f3a`

| Mutant | What it does | Seen by |
|---|---|---|
| H4.1 | no T0 for tuple | 2 |
| H4.2 | the names of the CLR | 7 |
| H4.3 | no variance | 2 |
| H4.4 | no shared parameters | 5 |
| H4.a | a builtin interface without its parameters | 1 (leg `a`) (a/generic_variance/variance_covariant_user_types_0001) |
| H4.b | every builtin is a class | 5 |
| H4.c | a builtin interface without variance | 1 (leg `a`) (a/generic_variance/variance_covariant_user_types_0001) |

**H6** `d3b8a1d9e`

| Mutant | What it does | Seen by |
|---|---|---|
| H6.1 | no parse for float | 2 |
| H6.2 | __getitem__ given to frozenset | 2 |
| H6.3 | the first name of a list written here skipped | 1 |
| H6.a | no parse for int | 2 |
| H6.b | a discovered type without its protocols | 2 |
| H6.c | the first protocol of a discovered type skipped | 2 |
| H6.d | no methods of str | 4 |

**H7** `759a21575`

| Mutant | What it does | Seen by |
|---|---|---|
| H7.2 | hidden interfaces too | 1 |
| H7.3 | generic forms filtered too | 7 |
| H7.a | bridge: every interface of reflection | 5 |
| H7.b | registry: every interface of reflection | 2 |

**H8** `fb2e4b23c`

| Mutant | What it does | Seen by |
|---|---|---|
| H8.1 | the use of a module recorded for functions only | test: `ModuleRegistryTests.GetUsedAssemblyPaths_CountsTypesAndFields` |
| H8.2 | no fields | 3 |
| H8.a | no types | 3 |
| H8.b | the use not recorded for fields only | test: `ModuleRegistryTests.GetUsedAssemblyPaths_CountsTypesAndFields` |
| H8.c | the use not recorded for types only | test: `ModuleRegistryTests.GetUsedAssemblyPaths_CountsTypesAndFields` |
| H8.d | the use not recorded for functions only | **hole**, closed by `ModuleRegistryTests.GetUsedAssemblyPaths_CountsFunctions_AndNotAnEmptyAnswer` |
| H8.e | a module that exports nothing recorded too | **hole**, closed by `ModuleRegistryTests.GetUsedAssemblyPaths_CountsFunctions_AndNotAnEmptyAnswer` |
| H8.f | a module that is not known not caught | nothing; changes nothing |

**H9** `6d5e33870`

| Mutant | What it does | Seen by |
|---|---|---|
| H9.1 | a name below system must exist too | 1 |
| H9.2 | another policy for acronyms | 5 (four whole legs) |
| H9.3 | the last segment left in lower case | 17 |
| H9.a | a name outside system is not asked | 7 |
| H9.b | a name outside system always answers | 38 |

**H10** `583b065d8`

| Mutant | What it does | Seen by |
|---|---|---|
| H10.1 | no arguments for a base | 6 |
| H10.2 | the interfaces of the base repeated | 11 |
| H10.3 | no interfaces | 12 |
| H10.4 | Unknown for a type parameter | 6 |
| H10.a | module member: not marked as a type | 1 (four whole legs) |
| H10.b | module member: the resolution not recorded | 1 (four whole legs) |
| H10.c | the sub-module without the type that was found | nothing; the route is not reached |

**H12** `407818f3e`

| Mutant | What it does | Seen by |
|---|---|---|
| H12.1 | the test of the arity inverted | test: `ProtocolMembershipTests.ATypeKnownByItsNameAlone_IsAskedInItsClosedForm` |
| H12.2 | int for object | test: `ProtocolMembershipTests.ATypeKnownByItsNameAlone_IsAskedInItsClosedForm` |
| H12.3 | the exception not caught | 1 |
| H12.4 | the look-up by name: not asked | test: `ProtocolMembershipTests.ATypeKnownByItsNameAlone_IsAskedInItsClosedForm` |
| H12.a | the definition of the symbol: not asked closed | nothing; changes nothing |

**H13** `dea16172e`

| Mutant | What it does | Seen by |
|---|---|---|
| H13.1 | the getter asked for the setter | 1 |
| H13.2 | __len__: no IReadOnlyCollection | 1 |
| H13.3 | __contains__: the type itself not asked | 1 |
| H13.4 | ImplementsGeneric asks the type itself | 1 |
| H13.a | __iter__: no IEnumerable | 2 (four whole legs) |
| H13.b | __len__: no ICollection of one type | **hole**, closed by `r1114` |
| H13.c | __len__: no ISized | 1 |
| H13.d | __len__: no plain ICollection | **hole**, closed by `r1114` |
| H13.e | __contains__: no IEnumerable of one type | test: `ProtocolMembershipTests.RegistryTable_NeverDeniesWhatTheClrShapeProves` and 2 rows of ProtocolReceiverMatrixTests |
| H13.f | __contains__: no method Contains | 1 (four whole legs) |
| H13.g | __contains__: no plain ICollection | **hole**, closed by `r1114` |
| H13.h | __getitem__: no indexer | 6 (four whole legs) |
| H13.i | __getitem__: no dictionary interface | **hole**, closed by `r1114` |
| H13.j | __setitem__: no IDictionary | **hole**, closed by `r1114` |
| H13.k | __bool__: no answer | nothing; changes nothing |
| H13.l | __reversed__: no answer | nothing; changes nothing |
| H13.m | __iter__: no Sharpy.Iterator | nothing; changes nothing |
| H13.n | __setitem__: no indexer | 5 (four whole legs) |
| H13.o | __getitem__ and __setitem__: no IList | **hole**, closed by `r1116` |

**H14** `82b0d3cd6`

| Mutant | What it does | Seen by |
|---|---|---|
| H14.2 | iter of a str: another element | 1 |
| H14.3 | enumerate without the tuple | 1 |
| H14.a | reversed: a list | 3 |
| H14.b | zip: the elements in reverse | 1 |
| H14.c | map of a function: the function for its result | 1 |
| H14.d | map of a generic function: the function for its result | nothing; changes nothing |

**H15** `52a382f27`

| Mutant | What it does | Seen by |
|---|---|---|
| H15.1 | __ne__ is arithmetic | 1 |
| H15.2 | no __matmul__ | 1 |
| H15.3 | __invert__ is a conversion | 1 |
| H15.a | __lshift__ is a comparison | 5 (four whole legs) |
| H15.b | no conversion operator answers | 1 |
| H15.c | no comparison answers | 2 |
| H15.d | no unary operator answers | 1 |

**F9** `5ecea5e8a`

| Mutant | What it does | Seen by |
|---|---|---|
| F9.1 | the guard for the top dropped | 2 (ci-75) |
| F9.3 | the error type of a Result not asked | 1 |
| F9.a | a function type not asked | **hole**, closed by `r1104` |
| F9.b | an Optional not asked | 1 (four whole legs) |

**F15** `0d9fb1339`

| Mutant | What it does | Seen by |
|---|---|---|
| F15.1 | the key is always the symbol | 1 (ci-75) |
| F15.2 | the key is the name | 2 |
| F15.3 | the first two routes swapped | 1 (ci-75) |

**F7** `ba5b6a35b`

| Mutant | What it does | Seen by |
|---|---|---|
| F7.1 | resolved arguments ignored | 1 |
| F7.2 | an argument that fails is skipped | 1 |
| F7.3 | null for a reference without arguments | 3 |
| F7.4 | walker, interface: the definition for the declarer | 1 (ci-75) |
| F7.a | walker, base: the definition for the declarer | 9 (four whole legs) |
| F7.b | reader: the definition for the declarer | 1 (ci-75) |
| F7.c | reader: no resolver passed | 1 |
| F7.d | walker, base: resolved arguments ignored | test: `EnumerateImplementedInterfacesTests.TwoLevelComposition_ForwardsThroughAGenericMiddle` |
| F7.e | reader: resolved arguments ignored | nothing; changes nothing |

**F8** `17cf03eb5`

| Mutant | What it does | Seen by |
|---|---|---|
| F8.2 | the visited key of an interface without its arguments | 1 (ci-75) |
| F8.3 | the path of the parent | 1 |
| F8.5 | FromClrDeclaration always false | test: `EnumerateImplementedInterfacesTests.FromClrDeclaration_IsTheDeclaringTypes` |
| F8.a | bases not yielded to EnumerateSupertypes | 18 (four whole legs) |
| F8.b | the arguments of a base not substituted | 7 (four whole legs) |
| F8.c | the arguments of an interface not substituted | 2 |
| F8.d | a base not walked for interfaces only | 2 (ci-75) |

**F2** `dad67d1e8`

| Mutant | What it does | Seen by |
|---|---|---|
| F2.1 | generic instance member: no suggestion | 1 |
| F2.2 | nested type: the name of the member for that of the qualifier | 1 (ci-75) |
| F2.3 | extension member: no remedy | 1 |
| F2.4 | the remedy before the suggestion | 2 |
| F2.a | nested type: no suggestion | 1 |
| F2.b | the data of the quick fix lost for a generic instance member | 1 (ci-75) |
| F2.c | extension member: the raw name of the receiver | 1 |

**D17** `fd444eb90`

| Mutant | What it does | Seen by |
|---|---|---|
| D17.1 | no full stop before the question | 10 (ci-75) |
| D17.2 | a text where there is no suggestion | 4 |
| D17.a | every caller tagged with its line | 8 |
| D17.b | every caller tagged where there is no suggestion | 4 |

**F3** `3915903d8`

| Mutant | What it does | Seen by |
|---|---|---|
| F3.1 | no fallback to the folded name | 2 (ci-75) |
| F3.2 | the fallback for Sharpy modules too | 1 |
| F3.3 | member access: the exact name only | 1 (ci-75) |
| F3.4 | generic reference: the exact name only | 1 |
| F3.5 | qualified type: the exact name only | 2 |

**F1** `a44e2ef6f`

| Mutant | What it does | Seen by |
|---|---|---|
| F1.1 | the receiver dropped in the binder | 1 |
| F1.2 | constraints not asked | 1 (ci-75) |
| F1.a | module function: the resolution of the member not recorded | 1 |
| F1.b | module function: no receiver | 1 (ci-75) |
| F1.c | instance method: no receiver | 1 |
| F1.d | bare name: the symbol recorded for a refused vector too | 1 |
| F1.e | module function: the member recorded for a refused vector too | 1 |
| F1.f | the text names the function, not the spelling | nothing; changes nothing |

**F4** `74fd07b20`

| Mutant | What it does | Seen by |
|---|---|---|
| F4.1 | goes on past a parameter without a default | 2 |
| F4.2 | complete always | 3 (ci-75) |
| F4.4 | annotation: IsGeneric not asked | 1 |
| F4.a | function reference: no defaults filled | 1 |
| F4.b | type reference: no defaults filled | 1 |
| F4.c | annotation: no defaults filled | 2 (ci-75) |
| F4.d | the count of the text is taken before the fill, function reference | **hole**, closed by `r1105` |

**F10** `77f66f021`

| Mutant | What it does | Seen by |
|---|---|---|
| F10.1 | the one symbol read as a type only | 2 (ci-75) |
| F10.2 | no function is a builtin | 1 |
| F10.3 | every function is a builtin | 1 |

**F11** `918a7929d`

| Mutant | What it does | Seen by |
|---|---|---|
| F11.1 | the written arguments for the lowered ones | 1 |
| F11.a | several candidates: the strict form | 1 (leg `a`) (a/generics/bcl_extension_permissive_1206) |
| F11.b | one candidate: the permissive form | 1 |
| F11.c | the nullability of a staged parameter lost | scan: `ClrNullabilityConsumerTotalityTests.EveryClrMappingConsumer_IsRosteredWithItsNullabilityVerdict` (ci-80) |
| F11.d | the nullability of a staged return lost | nothing; changes nothing |
| F11.e | the staged method without its CLR method | nothing; changes nothing |

**F12** `5fc66de4b`

| Mutant | What it does | Seen by |
|---|---|---|
| F12.1 | no span | 6 |
| F12.2 | a column too far | 8 (ci-75) |
| F12.3 | the two nouns swapped | 6 (ci-75) |
| F12.4 | no near miss | 4 |
| F12.a | every caller in the resolver tagged with its line | 8 (ci-75) |
| F12.b | the five callers in the generic reference resolver tagged | 1 |

**F5** `f9545df54`

| Mutant | What it does | Seen by |
|---|---|---|
| F5.1 | no push of the name use in ExpandAliasAtUse | 1 |
| F5.2 | the cache not off in the scope of type parameters | 8 |
| F5.3 | reports off where they are asked for | 1 (ci-75) |
| F5.4 | the static context not pushed for a judgement | 1 |
| F5.a | the type context not pushed for a judgement | 1 (ci-75) |
| F5.b | the set of judged aliases not pushed | the compiler overflows its stack on an alias ring, so there is no record at all (local, ci-80) |
| F5.c | no push in ResolveAliasTarget | nothing; changes nothing |
| F5.d | no push in ResolveEvaluatedType | 1 (leg `variants`); also `r1108` |
| F5.e | no push in ResolveDottedTypeName | **hole**, closed by `r1106` |
| F5.f | the cache not off in ExpandGenericTypeAlias | 2 |

**F6** `dc8ca72fd`

| Mutant | What it does | Seen by |
|---|---|---|
| F6.1 | a value slot for a return slot | 1 (ci-75) |
| F6.2 | no arm for a function type | 1 |
| F6.3 | nothing substituted in a generic alias | 2 |
| F6.4 | the use not wrapped | 2 |
| F6.a | only a plain alias wrapped | 1 (ci-75) |
| F6.b | only a generic alias wrapped | 2 |
| F6.c | an alias whose target is refused is wrapped too | 1 (leg `variants`); also `r1107` |
| F6.d | the judge does not resolve the body | 4 |

**F13a** `9f49b4731`

| Mutant | What it does | Seen by |
|---|---|---|
| F13a.1 | type: the walk starts at the module | 1 |
| F13a.a | alias: the walk starts at the module | 1 |
| F13a.b | only a name of two parts | 4 (four whole legs) |

**F13b** `566e21110`

| Mutant | What it does | Seen by |
|---|---|---|
| F13b.1 | the arities not sorted | 1 |
| F13b.2 | the wrong number asked for in the text | 1 (four whole legs) |
| F13b.3 | base list: no report | 1 |
| F13b.a | annotation without arguments: no report | 1 (four whole legs) |
| F13b.b | annotation with arguments: no report | 1 |

**F16** `b598b0b0d`

| Mutant | What it does | Seen by |
|---|---|---|
| F16.1 | a bare name that found an escaped declaration binds nothing | 2 |
| F16.2 | an escaped name keeps the registry's own | 1 |
| F16.3 | the two cases swapped | 2 (ci-75) |
| F16.4 | the escape negated | 7 |
| F16.a | base list: the escape not asked | 2 (ci-75) |
| F16.b | generic annotation: the escape not asked | 2 |
| F16.c | type operand: the escape not asked | 1 |
| F16.d | operand of isinstance: the escape not asked | 2 |
| F16.e | base list: escaped in every case | 2 (ci-75) |
| F16.f | type operand: escaped in every case | 1 |
| F16.g | operand of isinstance: escaped in every case | 2 (ci-75) |

**F18** `077484ad7`

| Mutant | What it does | Seen by |
|---|---|---|
| F18.1 | arity 1 for 0 in the group | 1 (ci-75) |
| F18.2 | no alias in CamelCase | 1 (ci-75) |
| F18.a | arity 1 for 0 in the CLR fallback | 1 |
| F18.b | a bare generic that its place completes selects by arity too | **hole**, closed by `r1103` |

**G1** `55c9e3fbc`

| Mutant | What it does | Seen by |
|---|---|---|
| G1.1 | the file not set in the walk | 5 |
| G1.2 | the file not set in the detection for classes | 1 |
| G1.3 | the scope of the module not entered | 22 |
| G1.4 | the base removed inside the loop | 1 |
| G1.5 | interfaces first | 5 |
| G1.a | the file not set in the detection for structs | **hole**, closed by `r1111` |
| G1.b | the file not set in the detection for interfaces | 1 |
| G1.c | structs before classes | 2 |
| G1.d | interfaces before structs | 5 |

**G2** `1403d5467`

| Mutant | What it does | Seen by |
|---|---|---|
| G2.1 | the two texts swapped | 2 |
| G2.2 | by identity, not by name | 1 |
| G2.3 | the walk stops after a report | 1 |
| G2.4 | structs not asked | 1 |
| G2.a | interfaces not asked | 1 |

**G5** `a6e6e482c`

| Mutant | What it does | Seen by |
|---|---|---|
| G5.1 | the prefix dropped | 1 |
| G5.2 | a failed import reported too | 1 |
| G5.3 | a wrong count of arguments added all the same | 1 |
| G5.4 | the arguments as written | 4 |
| G5.5 | the report at the annotation | 1 |
| G5.a | the prefix of a struct for an interface too | 1 |
| G5.b | the type that resolves not passed on | 1 (leg `a`) (a/nested_struct_interface_1528) |
| G5.c | the written annotation not kept | 9 |

**G6** `39c7c31b6`

| Mutant | What it does | Seen by |
|---|---|---|
| G6.2 | the parents of the scope searched too | 4 |
| G6.3 | the refusal not answered | 1 |
| G6.a | every caller tagged with its line | 1 |

**G7** `f218e768b`

| Mutant | What it does | Seen by |
|---|---|---|
| G7.1 | no span | 7 |
| G7.2 | a span for a method defined twice | 1 |
| G7.3 | column 0 | 7 |
| G7.a | every caller tagged with its line | 7 |

**G8** `21358c959`

| Mutant | What it does | Seen by |
|---|---|---|
| G8.1 | module: the walk starts at the module | 4 |
| G8.2 | no arm for a type | 6 |
| G8.3 | no arm for a module | 4 |
| G8.4 | the escape not asked before the dot | 1 |
| G8.5 | type: the walk starts at the type | 6 |

**G10** `2d1b4d121`

| Mutant | What it does | Seen by |
|---|---|---|
| G10.1 | one import a round | 3 |
| G10.2 | the word base for an interface | 6 |
| G10.3 | the answer of TryDefine not read | 3 |
| G10.a | interfaces not imported | 6 |
| G10.b | bases not imported | 6 |
| G10.c | imported though a scope holds it | 3 |
| G10.d | the global scope not walked | nothing; changes nothing |
| G10.e | the module scopes not walked | 3 |

**G11** `215b2abec`

| Mutant | What it does | Seen by |
|---|---|---|
| G11.1 | the parts in reverse | 1 |
| G11.2 | another kind for the outer block | 1 |
| G11.3 | a star not followed | 1 |
| G11.4 | prompt: a tuple not followed | test: `ReplSessionTests.PromptStore_TupleUnpacking_WritesEachModuleVariable` and two rows beside it |
| G11.5 | prompt: a star not followed | **hole**, closed by `ReplSessionTests.PromptStore_StarOverAModuleVariable_WritesIt` |

**G12** `3a0e9805c`

| Mutant | What it does | Seen by |
|---|---|---|
| G12.1 | reached through self though of the type | 4 |
| G12.2 | a constant not of the type | 4 |
| G12.3 | properties before fields | 3 |
| G12.4 | the escape of a property dropped | 2 |
| G12.5 | a nested type not of the type | 1 |
| G12.a | a static property not of the type | 2 |
| G12.b | a static event not of the type | 2 (four whole legs) |
| G12.c | a static method not of the type | 2 |
| G12.d | the escape of an event dropped | nothing; changes nothing |
| G12.e | the escape of a method dropped | **hole**, closed by `r1109` |
| G12.f | the escape of a field dropped | 1 (four whole legs) |
| G12.g | the C# name of a dunder method not asked | **hole**, closed by `r1110` |
| G12.h | a constant field not said to be one | 4 (four whole legs) |
| G12.i | the symbol of a field dropped | 1 |

**G13** `093069721`

| Mutant | What it does | Seen by |
|---|---|---|
| G13.2 | the escape of a case not read | 1 |
| G13.3 | a span given | 2 (ci-75) |
| G13.4 | a case not asked | 1 |
| G13.5 | an import not asked | 5 (ci-75) |
| G13.a | the text of a constructor not chosen for a declaration | 2 |
| G13.b | the text of a constructor not chosen for an import | 1 |
| G13.c | the constructors not reserved | 2 (ci-75) |
| G13.d | project: a star over a builtin type only is recorded | 5 (four whole legs) |
| G13.e | the set without None | nothing; changes nothing |

**G15** `c72531745`

| Mutant | What it does | Seen by |
|---|---|---|
| G15.3 | every overload taken for a duplicate | 7 |
| G15.4 | no synthesized interface | 8 |
| G15.5 | a nested alias not handed on | 3 (ci-75) |
| G15.a | no overload taken for a duplicate | 1 |
| G15.b | a nested delegate not handed on | 4 (four whole legs) |
| G15.c | the table not asked for the synthesized interface | 4 (ci-75) |

**G17** `6438d1417`

| Mutant | What it does | Seen by |
|---|---|---|
| G17.1 | no decorator for any nested type | 1 |
| G17.ClassDef | no decorator for a nested ClassDef | 1 |
| G17.DelegateDef | no decorator for a nested DelegateDef | nothing; changes nothing |
| G17.EnumDef | no decorator for a nested EnumDef | 1 |
| G17.InterfaceDef | no decorator for a nested InterfaceDef | 2 (four whole legs) |
| G17.StructDef | no decorator for a nested StructDef | 1 (ci-75) |
| G17.UnionDef | no decorator for a nested UnionDef | 2 (four whole legs) |

**C10** `5224fa535`

| Mutant | What it does | Seen by |
|---|---|---|
| C10.1 | always the recorded type | 243 |
| C10.2 | the lowering asks the variable, not its root | 3 |
| C10.3 | IsDecimalConstant reads the recorded type only | 1 |
| C10.4 | always the symbol's own type | nothing; changes nothing |
| C10.5 | the lowering reads the recorded type only | nothing; changes nothing |
| C10.6 | the fact of a const reads the recorded type only | nothing; changes nothing |
| C10.7 | the cause reads the recorded type only | nothing; changes nothing |
| C10.8 | the fold reads the recorded type only | nothing; changes nothing |
| C10.9 | DescribeConstReason reads the recorded type only | nothing; changes nothing |
| C10.10 | GetVariableTypeRaw reads the recorded type only | 243 |

## Plants

Scans and facts against a plant at the base and at the tip: trial 1, b762794e2 and a896a0650 (ci-72, 14 scan classes on each plant; controls 95 of 95 at the base, 94 of 94 at the tip). Then on the final trees, e8885c4ac and be62c5a9e: `claude/sxd-ci-108` (run 52908251058), those 44 patches, with the tip's for C9 fitted, and 20 new ones, base and tip for the ten cases of 2026-12-31. A row of that run states the colour it must give. Every one did, in all eight jobs (`bad 0`), and so did the ten losses with the tip built; controls again 95 and 94. K91's plant is in its message.

**A caller of a helper is no site of a scan.** Each row was planted twice: a new caller, and a call that is lost.

| Scan | Commit | Base | Tip | What is red at the tip when a call is lost |
|---|---|---|---|---|
| N6LookupCensus | B6 | red; red | green; green | no test; the recorder: B6.1 |
| N6LookupCensus | C2 | red; red | green; green | class, struct: `MemberEnclosingTypeCollisionMatrixTests`; interface: `ParameterDefaultConstantMatrixTests` and a fixture |
| N6LookupCensus | C7 | red; red | green; green | the fact: a fixture; the declaration, the fold, the escape: no test; the recorder: C7.10, C7.9 with `r1088`, C7.1 |
| N6LookupCensus | F13a | red; red | green; green | the type: many fixtures; the alias: one fixture |
| N6LookupCensus | G6 | red; red | green; green | each of the eight kinds: `NameResolverTests` or `TypeDefinitionOwnSymbolMatrixTests` |
| BinderSiteRoster | G10 | red; red | green; green | no test; the recorder: G10.a, G10.b |
| BinderSiteRoster | E1 | red; red | green; green | class, struct, interface, union: `TypeDefinitionOwnSymbolMatrixTests`, the cells `member-pair`; delegate: no test; the recorder: E1-5 |

A look-up or a binder in the old form is still red at the tip (planted for B6 and G10). The owner accepted these seven, and the seven of the next table, on 2026-12-30. "No test" means the Semantic tests and the fixtures that ran; the language server's tests did not finish for those seven parts. In these plants the recorder did not finish either; its verdict is that of the mutant named, from the tables above.

| Scan | Commit | Planted | Base | Tip | What closes it |
|---|---|---|---|---|---|
| DeclarationKindDispatchTotalityTests | G17 | the arm for a union lost | red | green, the fact is deleted | `NameResolverTests.TestAccessDecorator_OnANestedTypeOfEveryKind`, five kinds, each red for its own |
| DiagnosticCodeEmissionSiteTests | D2 | all three reports of a redirect lost | red | green, the code stands in the table | `ImportRedirectTests`, red for each report alone; one report of three was unseen at the base too |
| SymbolFactMirrorConformanceTests | E2 X2 X4 D15 D16 | one of 38 facts dropped by the loader | red, 38 | red, 5 | the rows below |

One helper now makes the symbol for the loader and for the declaring file, so the mirror, which compares the two, no longer sees what the helper drops. By what is red at the tip:

| Red at the tip | Facts |
|---|---|
| the mirror still | 5: parameters, return type and declaration span of a function; the type of a field and of a parameter |
| `ModuleLoaderTests.LoadModule_RecordsWhereEveryNameStands` | 9: line, column and end column of the name of a function, a field, an enum member |
| other tests that were there | 18: thirteen of a function, four of a field, the escape of a property |
| `ModuleLoaderTests.LoadModule_RecordsHowEveryNameIsWritten`, new in 5e2ebdebd | 6: the escape of a parameter and of an event, the file of a field, the span, static and constant of an enum member |

**The ten cases of 2026-12-31,** accepted by the owner with a rule for later ones (https://github.com/antonsynd/sharpy/pull/3004#issuecomment-8245226416). One lost use each; red at e8885c4ac, green at be62c5a9e. What each loses and how the figures were taken: the notes, "Scans: old place, new place".

| Scan | Commit | Red at the tip when the same code is lost (built, local) |
|---|---|---|
| N6LookupCensus | F10 | at least 7; `ParameterizedTupleConversionTests` |
| N6LookupCensus | G8 | at least 61; `InterfaceMemberNameMatrixTests`, the fixture `nested_types/nested_interface` |
| BinderSiteRoster | G14 | 4; `SemanticAnalyzerNegativeTests.AllowsShadowingBuiltinFunction` and three named in the notes. The recorder: G14-4 |
| DispatchSiteInventoryTests | G11, `AddTarget` | 1; the fixture `scoping/later_module_read_block_kinds_2425` |
| DispatchSiteInventoryTests | G11, `TargetNames` | 4; `ReplSessionTests.PromptStore_*` |
| DispatchSiteInventoryTests | C9 | 1; `MemberEnclosingTypeCollisionMatrixTests.UnionAndNestedHosts_AreSpy0525` |
| DispatchSiteInventoryTests | G17 | 5; `NameResolverTests.TestAccessDecorator_OnANestedTypeOfEveryKind` |
| DiagnosticCodeEmissionSiteTests | F12, SPY0202 | 26; `TypeResolverTests.ReportsErrorForUnknownType` |
| DiagnosticCodeEmissionSiteTests | C3, SPY0522 | 53; `ManglingCollisionGridTests` |
| DiagnosticCodeEmissionSiteTests | G5, SPY0281 | 78; the fixture `errors/invalid_inheritance` |

**No case.** C9 with one arm of the switch lost is green at the base already. C10, E6, E13 and H4: the scan has the same colour at base and tip, or sees more at the tip. F11 and D17 have a red row at the base and a green one at the tip, but the two plants of each are two different things: for F11 the raw mapping that is red at the base is red at the tip too, and for D17 the same defect does not compile there or is red as before. H2 and H8 were only read against their scans. The notes have the measurement of each.

## Stack depth (D10)

**Method.** Optimised Release, `DOTNET_TieredCompilation=0`, the SDK of `global.json`, x64. The stack of the compiling thread is painted, and the deepest changed word is read after each phase, at two numbers of nesting; the bytes per level give the depth. A row counts as deeper when it exceeds the highest value of the base by more than 1 % and 600 bytes, in one of the phases names, imports, inherit, check, emit. Frames are read from the JIT, with static constructors run and not run. The search with the CLI finds the largest nesting at which `emit diagnostics` in 2 MB neither overflows nor hangs; a program that is refused counts as answered. It stops within 0.3 %.

**Shapes.** 528 at the tip: chains of expressions and annotations, declarations that refer to one another, modules, the same block 20 to 900 deep, and mixed ones: a chain inside hundreds of `try`, `if`, `while`, `for`, `class` or `def`, alone and inside one another (`try+while+if@900:member` is a member chain in 900 blocks of three kinds). At each commit of trial 1 327 of them, with blocks of 300.

**No shape overflows earlier at the tip than at the base.**

- **Painted stack**, final chain (ci-104), two measurements of the base: no row deeper, no program with another answer. 37 of the 528 shapes are refused programs or gave no answer, the same ones on both sides. 75 shapes are more than 5 % deeper, up to +54.64 %.
- Two inferred depths are lower, and both are a leaf at one number of nesting. `decl/base-generic-growing` 9060 -> 7689: at 20 levels the tip used 7,000 bytes once in 60 local repeats and else 6,600 to 6,776, the base 6,680 to 6,856. `decl/type-infer-call` 9400 -> 8796: six repeats, and no value of the tip is above the highest of the base.
- **The tool sees a loss.** One larger frame on the base: 45 losses, down to -29.71 % (ci-104); with the CLI seven of seven shapes red, -20.94 to -28.49 % (ci-69, trial 1).

**CLI, 2 MB**, final chain (ci-106), 35 shapes, levels accepted:

| Shape | Base | Tip | |
|---|---|---|---|
| `chain/annotation-function` | 1932 | 2952 | +52.80 % |
| `decl/equality-function` | 956 | 1448 | +51.46 % |
| `chain/annotation` | 1936 | 2888 | +49.17 % |
| `decl/equality-typeparam` | 1904 | 2840 | +49.16 % |
| `decl/default-deep` | 1908 | 2840 | +48.85 % |
| `chain/annotation-box` | 1936 | 2880 | +48.76 % |
| `decl/equality-tuple` | 1908 | 2832 | +48.43 % |
| `decl/default-chain-box` | 928 | 1330 | +43.32 % |
| `class@300:annotation` | 1856 | 2624 | +41.38 % |
| `decl/alias-generic` | 1084 | 1504 | +38.75 % |
| `decl/alias-list` | 1112 | 1540 | +38.49 % |
| `decl/default-chain` | 1800 | 2460 | +36.67 % |
| `decl/alias-default` | 1074 | 1404 | +30.73 % |
| `decl/alias-generic-same` | 2500 | 3120 | +24.80 % |
| `decl/alias` | 2660 | 3280 | +23.31 % |
| `try@900:generic-method-explicit` | 662 | 800 | +20.85 % |
| `decl/const-chain-reverse` | 10720 | 12896 | +20.30 % |
| `decl/alias-function` | 2100 | 2460 | +17.14 % |
| `chain/generic-method-explicit` | 962 | 1092 | +13.51 % |
| `try@900:member` | 1584 | 1676 | +5.81 % |
| `try+while+if@900:store-chain` | 1844 | 1884 | +2.17 % |
| `try+while+if@900:plus` | 2792 | 2848 | +2.01 % |
| `try+while+if@900:member` | 1852 | 1884 | +1.73 % |
| `if@900:member` | 1976 | 1980 | +0.20 % |
| `chain/optional` | 2244 | 2248 | +0.18 % |
| `chain/member` | 2272 | 2276 | +0.18 % |
| `block/try+while+if` | 2508 | 2512 | +0.16 % |
| `chain/mixed-ops` | 1728 | 1728 | +0.00 % |
| `decl/nested-class-generic` | 3184 | 3184 | +0.00 % |
| `chain/plus` | 3448 | 3448 | +0.00 % |
| `chain/store-chain` | 2272 | 2272 | +0.00 % |
| `decl/staged` | 1090 | 1090 | +0.00 % |
| `decl/pattern-union` | 2596 | 2592 | -0.15 % |
| `decl/modules-default` | 2504 | 2500 | -0.16 % |
| `decl/nested-class` | 3192 | 3184 | -0.25 % |

Nineteen shapes gain 13 to 53 %. Three are one step of the search lower. Searched again to one level, local: `decl/nested-class` base 3173, 3173, 3178, tip 3181, 3174, 3181; `decl/modules-default` base 2495, 2491, 2492, tip 2497, 2492, 2497; `decl/pattern-union`, ten searches each, base 2579 to 2585, tip 2579 to 2586. No loss.

`decl/type-list*` has no CLI row, since the program is quadratic and ran into the time limit for base and tip; the painted stack has it. A process that overflows right at its edge sometimes does not end: locally, on trial 3, the base hung in 3 of 179 such runs, the tip in 0 of 162; on GitHub the tip hung once (K91 of trial 3, run 52809410805). Both do it. A ring of aliases kills base and tip at any size (#2769).

### Twelve recursive methods have a larger frame

Tip against base, final chain (ci-105). 34 recursive methods have a smaller frame and 13 are new; both lists were the same on trial 3.

| Method | Frame | By | Bytes per level on its shapes, base -> tip (trial 1) |
|---|---|---|---|
| `Equals`, typed and untyped, of `UserDefinedType`, `TypeParameterType`, `GenericFunctionType`, `UnionType` (eight) | 16 -> 32 | E6 | equality of tuples 1072 -> 704, of functions 2144 -> 1408 |
| `TypeResolver.ExpandAlias` | 8 -> 48 | F6 | an alias in an alias 768 -> 624 |
| `TypeResolver.ExpandAliasAtUse` | 128 -> 144 | F5 | alias of a list 1840 -> 1328, of a generic 1888 -> 1360, with a default 1904 -> 1456 |
| `TypeResolver.ResolveTypeParameterDefault` | 80 -> 96 | F5 | a chain of defaults 1136 -> 832, boxed 2208 -> 1536 |
| `ReplSession.TargetNames` | 32 -> 48 | G11 | targets at the prompt 176 -> 160 |

**Named and not repaired.** In the letter of D10 the twelve are open. No shape overflows earlier by them: slice 3 took the same measure.

- The eight `Equals` stand at the end of the recursive `Equals` of a constructed generic, a tuple or a function type. No `CanonicalKey` calls an `Equals`, so none is entered twice in a chain: at most 48 bytes more, once, at any depth (read).
- Every cycle through an alias or a default passes `ResolveTypeAnnotationCore`, whose frame is 208 bytes smaller than the base's. One level costs less in every shape above.
- `TargetNames` is larger, and a frame beside it is gone.

The 13 new ones: `AddDelegateInvoke` 48 (H2), the enumerator of `EnumerateMemberNames` 32 (C3), `ClassifyInitializer` 48 and its lambda 8 (C7), `ApplyAll` 48 and two members of the iterator `Walk`, 32 and 8 (F8), `ResolveArguments` 80 (F7), `UnifyViaClrReflection` 176 (B3), `SameCanonicalKey` 32 (E6), `ReportTypeNotFound` 48 (F12), `ResolveAliasBody` 32 (F6), `TryCompleteTypeArguments` 48 (F4). No shape of the runs costs more per level by one of them. Outside them two do: `AddDelegateInvoke` in a chain of over 1,200 distinct generic .NET delegates (#2876), and `ClassifyInitializer` in a chain of consts under the default tiered JIT, where its frame is 80 bytes and the two beside it shrink by 48 together ("Verified with the shipped JIT settings" below).

### Two commits cost a few bytes on the way

Measured at each commit of trial 1 (ci-65). Both are paid once at any depth, a frame of the leaf and not of a level, and both are gone at F4.

| Commit | More | Shapes | Until |
|---|---|---|---|
| E6 `f47290790` | 32 bytes, with F14a 64 | `decl/default-deep-call` | F4 |
| F14a `d57bf74e4` | 48 bytes | `decl/default-chain`, `-chain-box`, `-chain-reverse`, `decl/alias-default` | F4 |

48 bytes are 0.002 % of 2 MB. In the letter of D10 that is deeper for the commits between; no depth that was measured changes by it. With the CLI at E6 the only shape below the base is `default-chain`, 1804 -> 1800, one step of the search.

### Every commit

Trial 1 (ci-65): 327 shapes, 4,109 fixtures; H13, H15, F8, X8 and E5 had their earlier forms, and C7f, the 116th, is left out. `new, 48` is a method that was not there or not recursive; `[cold only]` holds only before the static constructors have run. A row that is deeper is one leaf of 680 to 1,288 bytes at one of the two numbers of nesting; it is absent at the commits between, and the base does the same against itself: noise. The largest excess in 375,840 comparisons is 1,320 bytes.

| Commit | Recursive frames larger or new, against the commit before | Rows deeper than every value of the base | Semantic bytes, against the commit before | Against the base |
|---|---|---|---|---|
| A1 | - | - | -11,360 (up 19, down 7) | -11,360 |
| A4 | - | - | +0 (up 0, down 0) | -11,360 |
| A6 | - | - | +2,832 (up 10, down 29) | -8,528 |
| A2 | - | - | +1,224 (up 0, down 0) | -7,304 |
| A3 | - | - | -1,784 (up 0, down 0) | -9,088 |
| A5 | - | - | +1,784 (up 0, down 0) | -7,304 |
| A7 | - | - | -3,328 (up 29, down 10) | -10,632 |
| C1 | - | - | +1,544 (up 10, down 29) | -9,088 |
| C2 | - | - | -1,848 (up 0, down 3) | -10,936 |
| C3 | enumerator of `EnumerateMemberNames` new, 32 | - | -2,848 (up 36, down 18) | -13,784 |
| I1 | - | - | -643,432 (up 0, down 224) | -657,216 |
| C5 | - | - | -1,360 (up 0, down 0) | -658,576 |
| Z1.3 | - | - | -176 (up 31, down 5) | -658,752 |
| C6 | - | - | -3,824 (up 7, down 28) | -662,576 |
| C7 | lambda of ClassifyInitializer new, 8; ConstEligibility:ClassifyInitializer new, 48 | - | -6,568 (up 19, down 8) | -665,656 |
| C8 | - | - | -2,032 (up 29, down 10) | -667,688 |
| C9 | - | - | -5,584 (up 0, down 0) | -673,272 |
| C11 | - | - | -317,232 (up 0, down 28) | -990,504 |
| C12 | - | - | -128 (up 0, down 0) | -990,632 |
| X12 | - | - | -39,424 (up 574, down 564) | -1,030,056 |
| I2 | - | - | -10,408 (up 11, down 14) | -1,040,464 |
| I3 | - | - | +3,192 (up 8, down 12) | -1,037,272 |
| B5 | - | - | -2,760 (up 19, down 9) | -1,040,032 |
| B6 | - | - | -3,216 (up 1, down 1) | -1,043,248 |
| B8 | - | - | +5,552 (up 11, down 17) | -1,037,696 |
| B9 | - | - | -11,664 (up 14, down 8) | -1,049,360 |
| B11 | - | - | +19,808 (up 14, down 13) | -1,029,552 |
| B12 | - | - | -488 (up 0, down 0) | -1,030,040 |
| B10 | - | - | -11,184 (up 14, down 8) | -1,041,224 |
| B2 | - | - | -2,528 (up 15, down 6) | -1,043,752 |
| B13 | - | - | +7,872 (up 0, down 0) | -1,041,488 |
| B15 | - | - | -728 (up 0, down 0) | -1,042,216 |
| B16 | - | - | -7,624 (up 0, down 3) | -1,049,840 |
| Z1.6 | - | - | +12,336 (up 8, down 14) | -1,037,504 |
| B3 | GenericTypeInferenceService:UnifyViaClrReflection new, 176+16 | - | -242,504 (up 0, down 145) | -1,280,008 |
| E3 | - | - | +432 (up 0, down 0) | -1,279,576 |
| E4 | - | - | -12,232 (up 14, down 8) | -1,291,808 |
| E5 | - | - | -617,408 (up 6, down 650) | -1,909,216 |
| E6 | SemanticType:SameCanonicalKey new, 32; 8 x Equals 16 to 32 | - | -8 (up 0, down 0) | -1,909,224 |
| E7 | - | - | -5,179,952 (up 12, down 843) | -7,089,176 |
| E9 | - | chain/compare check 6784 to 7464 | -240 (up 0, down 0) | -7,089,416 |
| E12 | - | chain/paren check 18016 to 19304 | +32,256 (up 1325, down 1336) | -7,057,160 |
| E13 | - | - | +272 (up 9, down 18) | -7,056,888 |
| B4 | - | - | -9,160 (up 22, down 9) | -7,066,048 |
| D1 | - | - | -16,432 (up 3, down 62) | -7,082,720 |
| D2 | - | - | -1,240 (up 0, down 0) | -7,083,960 |
| D4 | - | - | -2,088 (up 5, down 1) | -7,086,048 |
| D5 | - | - | +3,136 (up 35, down 4) | -7,082,912 |
| D6 | - | - | -984 (up 3, down 34) | -7,083,896 |
| D8 | - | - | -38,928 (up 0, down 42) | -7,122,824 |
| D9 | - | - | +1,536 (up 34, down 3) | -7,121,288 |
| D13 | ImportResolver:ResolveFromImport 1008+32 to 1120+32 [cold only] | decl/const-chain-class check 6368 to 7368 | +5,736 (up 7, down 34) | -7,115,552 |
| D14 | - | - | +496 (up 40, down 3) | -7,115,056 |
| Z2 | - | - | -10,448 (up 4, down 44) | -7,125,504 |
| E1 | - | chain/compare check 6784 to 7464 | +2,304 (up 1, down 5) | -7,123,200 |
| E2 | - | - | +2,472 (up 43, down 3) | -7,120,728 |
| X2 | - | - | -544 (up 0, down 0) | -7,121,272 |
| X3 | - | - | +504 (up 15, down 0) | -7,120,768 |
| X4 | - | - | -1,048 (up 0, down 15) | -7,121,816 |
| D16 | - | decl/const-chain-class check 6368 to 7368 | +6,616 (up 6, down 43) | -7,114,208 |
| X6 | - | - | -7,616 (up 0, down 0) | -7,121,824 |
| D15 | - | chain/paren check 18016 to 19304 | -320 (up 6, down 55) | -7,122,144 |
| X8 | - | - | -8,128 (up 0, down 0) | -7,130,272 |
| D12 | - | - | +8,016 (up 0, down 0) | -7,122,256 |
| G14 | - | - | -368 (up 0, down 0) | -7,122,624 |
| H1 | - | - | -5,368 (up 34, down 7) | -7,127,992 |
| B14 | - | decl/const-chain-class check 6368 to 7368 | +6,448 (up 7, down 34) | -7,121,544 |
| F14a | - | - | +1,496 (up 42, down 3) | -7,120,048 |
| H5 | - | - | -12,312 (up 3, down 46) | -7,132,360 |
| H2 | ClrTypeBridge:AddDelegateInvoke new, 48 | - | +2,680 (up 1, down 5) | -7,129,680 |
| H3 | - | - | +2,216 (up 34, down 3) | -7,127,464 |
| H4 | - | decl/type-function check 14760 to 15640 | -1,768 (up 18, down 9) | -7,129,232 |
| H6 | - | - | +27,368 (up 35, down 17) | -7,101,864 |
| H7 | - | - | +2,747,440 (up 240, down 8) | -4,354,424 |
| H8 | - | - | -544 (up 8, down 33) | -4,354,968 |
| H9 | - | - | -1,016 (up 0, down 0) | -4,352,840 |
| H10 | - | decl/const-chain-class check 6368 to 7368 | +72,352 (up 85, down 2) | -4,280,488 |
| H12 | - | chain/paren check 18016 to 18872 | -1,240 (up 16, down 7) | -4,281,728 |
| H13 | - | chain/paren check 18016 to 18952 | -6,984 (up 3, down 47) | -4,288,712 |
| H14 | - | decl/decorator-chain check 8376 to 9096 | -3,152 (up 5, down 1) | -4,291,864 |
| H15 | - | decl/const-chain-class check 6368 to 7368 | +4,352 (up 35, down 4) | -4,287,512 |
| F9 | - | - | -9,144 (up 3, down 34) | -4,296,656 |
| F15 | - | decl/const-chain-class check 6368 to 7368 | +17,296 (up 49, down 3) | -4,279,360 |
| F7 | GenericInstantiationWalker:ResolveArguments new, 80 | - | -3,776 (up 10, down 18) | -4,283,136 |
| F8 | Finally of `Walk` new, 8; enumerator of `Walk` new, 32; GenericInstantiationWalker:ApplyAll new, 48+16; GenericInstantiationWalker:Walk new, 64 | - | -971,600 (up 5, down 782) | -5,254,736 |
| F2 | - | decl/const-chain-class check 6368 to 7080 | +2,536 (up 2, down 5) | -5,252,200 |
| D17 | - | - | +12,040 (up 34, down 3) | -5,240,160 |
| F3 | - | - | -8,912 (up 3, down 34) | -5,249,072 |
| F1 | - | - | -592 (up 0, down 0) | -5,249,664 |
| F4 | TypeResolver:TryCompleteTypeArguments new, 48 | decl/const-chain-class check 6368 to 7080 | +1,992 (up 34, down 3) | -5,247,672 |
| F10 | - | decl/const-chain-class check 6368 to 7368 | +5,784 (up 5, down 1) | -5,245,792 |
| F11 | - | - | +1,632 (up 35, down 5) | -5,244,160 |
| F12 | TypeResolver:ReportTypeNotFound new, 48 | - | -952 (up 3, down 34) | -5,245,112 |
| F5 | TypeResolver:ExpandAliasAtUse 128+16 to 144+16; TypeResolver:ResolveTypeParameterDefault 80+16 to 96+16 | - | -7,184 (up 0, down 0) | -5,252,296 |
| F6 | TypeResolver:ExpandAlias 8 to 48; TypeResolver:ResolveAliasBody new, 32 | - | +0 (up 0, down 0) | -5,252,296 |
| F13a | - | - | +8,144 (up 34, down 3) | -5,244,152 |
| F13b | TypeResolver:ResolveTypeAnnotationCore 256 to 272 | - | -440 (up 3, down 34) | -5,244,592 |
| F16 | - | - | -712 (up 0, down 0) | -5,245,304 |
| F18 | - | - | +1,320 (up 40, down 3) | -5,243,984 |
| G1 | - | - | +752,824 (up 74, down 3) | -4,491,160 |
| G2 | - | - | -2,776 (up 3, down 34) | -4,493,936 |
| G5 | - | - | +1,200 (up 34, down 3) | -4,492,736 |
| G6 | - | - | -3,848 (up 4, down 35) | -4,496,584 |
| G7 | NameResolver:ResolveUnionDeclaration 208 to 224 | - | +2,024 (up 1, down 5) | -4,494,560 |
| G8 | - | - | +2,536 (up 34, down 3) | -4,492,480 |
| G10 | - | - | +73,592 (up 2, down 5) | -4,418,888 |
| G11 | ReplSession:TargetNames 32 to 48 | - | +240 (up 0, down 0) | -4,418,648 |
| G12 | - | decl/const-chain-class check 6368 to 7368; chain/paren check 18016 to 18952 | +1,248 (up 34, down 3) | -4,417,400 |
| G13 | - | - | -224 (up 0, down 0) | -4,417,624 |
| G15 | - | - | -269,376 (up 3, down 357) | -4,687,000 |
| G17 | - | - | +776 (up 34, down 3) | -4,686,224 |
| C10 | - | decl/const-chain-class check 6368 to 7368 | -1,264 (up 3, down 34) | -4,687,488 |
| R1 | - | - | -5,008 (up 34, down 7) | -4,692,496 |
| K | - | - | -2,736 (up 3, down 34) | -4,695,232 |
| K91 | - | - | +5,680 (up 5, down 1) | -4,689,552 |

### Verified with the shipped JIT settings

Added by /verify-implementation on 2026-12-31. The tables above were made with `DOTNET_TieredCompilation=0`. The released CLI is published with `-c Release` alone, so its methods run as unoptimised tier-0 code at first, where a small new helper is a frame of its own. The same 35 shapes with the CLI, Release, default settings, local, base 9f4ced597 and tip 0d4470769, levels accepted; a second pair is a repeat. 300 nested classes alone fill 512 KB, so `class@300` ran at 2 MB, and the `@900` shapes needed 2 or 8 MB:

| Shape | Stack | Base | Tip | |
|---|---|---|---|---|
| `decl/equality-typeparam` | 512 KB | 174 | 259 | +48.9 % |
| `chain/annotation-box` | 512 KB | 181 | 269 | +48.6 % |
| `chain/annotation` | 512 KB | 184 | 271 | +47.3 % |
| `class@300:annotation` | 2 MB | 666 | 980 | +47.1 % |
| `chain/annotation-function` | 512 KB | 177 | 260 | +46.9 % |
| `decl/equality-tuple` | 512 KB | 175 | 257 | +46.9 % |
| `decl/default-deep` | 512 KB | 177 | 259 | +46.3 % |
| `decl/equality-function` | 512 KB | 88 | 127 | +44.3 % |
| `decl/default-chain-box` | 512 KB | 83 | 116 | +39.8 % |
| `decl/alias-list` | 512 KB | 109 | 151 | +38.5 % |
| `decl/alias-generic` | 512 KB | 104 | 142 | +36.5 % |
| `decl/default-chain` | 512 KB | 160 | 212 | +32.5 % |
| `decl/alias-default` | 512 KB | 102 | 131 | +28.4 % |
| `decl/alias` | 512 KB | 282 | 357 | +26.6 % |
| `decl/alias-generic-same` | 512 KB | 250 | 314 | +25.6 % |
| `decl/alias-function` | 512 KB | 239 | 293 | +22.6 % |
| `try@900:generic-method-explicit` | 8 MB | 1020 | 1192 | +16.9 % |
| `try@900:member` | 8 MB | 1276 | 1409 | +10.4 % |
| `chain/generic-method-explicit` | 512 KB | 84 | 89 | +6.0 % |
| `if@900:member` | 2 MB | 38 | 40 | +5.3 % |
| `try+while+if@900:store-chain` | 2 MB | 39 | 40 | +2.6 % |
| `chain/store-chain` | 512 KB | 136 | 138 | +1.5 % |
| `decl/modules-default` | 512 KB | 186 | 188 | +1.1 % |
| `decl/nested-class-generic` | 512 KB | 293 | 296 | +1.0 % |
| `block/try+while+if` | 512 KB | 216 | 218 | +0.9 % |
| `chain/member` | 512 KB | 137 | 138 | +0.7 % |
| `decl/pattern-union` | 512 KB | 144 | 145 | +0.7 % |
| `chain/mixed-ops` | 512 KB | 144 | 144 | +0.0 % |
| `chain/optional` | 512 KB | 134 | 134 | +0.0 % |
| `decl/nested-class` | 512 KB | 296 | 296 | +0.0 % |
| `try+while+if@900:plus` | 2 MB | 40 | 40 | +0.0 % |
| `decl/staged` | 512 KB | 70 | 70 | +0.0 % |
| `chain/plus` | 512 KB | 291 | 290 | -0.3 % |
| `try+while+if@900:member` | 2 MB | 40, 39 | 39, 40 | -2.5 % |
| `decl/const-chain-reverse` | 512 KB | 582, 583 | 561, 560 | -3.6 % |

**One shape overflows earlier: a chain of consts.** C7 does it: `decl/const-chain-reverse` fits 581 and 579 levels at the commit before C7 and 561 and 556 at C7. A chain of `const S0: str = S1`, `const S1: str = S2`, ... in 1 MB fits 1,217 levels at the base and 1,178 at the tip, and 5,204 and 6,260 with tiering off. `try+while+if@900:member` has 39 or 40 levels on both sides, one step of the search. D10 states its setting, so its predicate holds; the cost is named here and on #2876.

**The painted stack of the lane (run 52921428943)** counts a loss only where a phase is over 1 % and 600 bytes deeper. By that test none of the 528 shapes loses. Three inferred depths are lower all the same: `decl/type-list-union` 4.2 %, `outside/modules-union-nested` 3.4 % and `decl/struct-fields` 1.1 %. At the larger nesting the tip uses 192, 48 and -48 bytes more there, a leaf at one number of nesting.

## Allocations (D8)

Bytes that the thread allocates in the semantic phases, after a warm-up. Final chain (ci-105), 4,110 fixtures and 127 constructs; "up" is 24 bytes or more for one occurrence.

| Tree | Semantic phases against the base | Constructs up | Down |
|---|---|---|---|
| the base again | -7,808 of 9,347,022,728 | 0 | 0 |
| H13 `dea16172e` | -4,997,192 | 3: declare a function +32, a plain class as an interface +28, an integer +24 | 40 |
| the tip | **-5,517,320** (-0.06 %) | **0** | 65 |
| control: one object per expression | +2,983,688 | 112, up to +191 | 0 |

The three at H13 are the 24 to 37 bytes by which a construct flips between two states, in the base too. On trial 3 (ci-94) they were two others, and F8 and the tip had none up.

**All phases together the tip allocates 10,004,272 bytes more (+0.02 %).** That is the parse phase, in which the registry of the builtins is loaded: about 3 KB per compilation, by H7 and H6. It is no cost per expression.

Commits that allocate more than the one before, trial 1 (ci-65; about 13 KB per pair is noise). What is allocated was read in the diff, the sizes are measured.

| Commit | Semantic phases | What and when |
|---|---|---|
| H7 | +2,747,440; parse phase +5,544 per compilation | per CLR type whose interfaces are read: a closure and its delegate, 88 bytes; the answer is kept per type |
| G1 | +752,824 | per compilation: three delegates, 192 bytes |
| G10 | +73,592 | per compilation: an iterator over the scopes, 16 to 96 bytes |
| H10 | +72,352 | per CLR type with a generic base: a type parameter goes through the bridge; at most 792 bytes for a fixture |
| E12 | +32,256; one fixture +8,208 | per name that is not found: an iterator, a selection and a list |
| H6 | +27,368; parse phase +1,536 per compilation | per discovered type: a view of the keys |
| F15 | +17,296 | per class with two interfaces: 128 bytes |
| F7 | -3,776 | per type with a synthesized generic interface: a list or a box, 64 bytes |
| D12 | +8,016, inside the noise | per imported union: a list (read; no construct holds one) |
| X12 | -39,424 | 574 fixtures up, 564 down: one static set less moves who pays first |

F8 took 48 to 112 bytes more per expression on trial 1, for a value that goes to another generic type or interface. It was repaired: on trial 3 (ci-94) F8 has no construct up against the base, and its message has the figures.

The largest savings on trial 1: E7 -5,179,952, F8 -971,600, I1 -643,432, E5 -617,408, C11 -317,232, G15 -269,376, B3 -242,504. E5 and C11 changed later, C11 in its context only.

## Compile time

Final chain (ci-107): the CPU time of the thread, 8 rounds in the order base, tip, tip, base, every sixth fixture (685), medians of three runners.

| Runner | Base again, semantic phases | Tip, semantic phases | Base again, inherit phase | Tip, inherit phase | Tip, whole |
|---|---|---|---|---|---|
| 0 | -0.16 % | +0.11 % | -0.32 % | +1.57 % | -0.15 % |
| 1 | -0.21 % | -0.13 % | +0.14 % | +1.83 % | -0.30 % |
| 2 | -0.67 % | -0.51 % | -0.70 % | +0.68 % | -0.59 % |

- **No slowdown** of the semantic phases or of the whole.
- **The inherit phase takes 0.7 to 1.8 % longer** on all three runners, 1.4 to 1.9 points above the base against itself: 2 to 3 ms over 685 fixtures. The commit was not looked for. The import phase is shorter on all three.
- The +0.02 % of memory over all phases (H7 and H6, the section before) does not show in the time of the whole.
- Trial 1 (ci-68) gave +0.33, +1.15 and -0.40 % for the semantic phases, with the base against itself at -0.08, +0.34 and +0.60 %. This measure sees no difference below about 1 %.
