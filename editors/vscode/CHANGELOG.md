# Change Log

All notable changes to the "sharpy-lang" extension will be documented in this file.

The extension version tracks the Sharpy toolchain version (it is bumped in lockstep
with `SharpyVersion`), so several releases below contain no extension-facing change.

## [Unreleased]

## [0.27.0] - 2026-12-31

No extension-facing changes beyond a dependency bump (`vscode-languageclient` 12.0.0); version bumped with the toolchain.

Toolchain-side:
- **Breaking (scoping):** some programs that ran are now refused. `global` over the module's own function, class or struct is SPY0623. `nonlocal x` is SPY0623 where a nearer enclosing function binds `x` only below the nested def. Passing a module variable as an `out` or `ref` argument in a type body's initializer is SPY0621. A name declared `global`, or `nonlocal` (from that nested def on), is no longer narrowed by a None or `isinstance` test: copy it to a local first. Storing a plain value into such a `T?` under the test is SPY0604. Some programs that printed wrong values are refused too, such as a walrus above its own `global` declaration.
- **Breaking (`datetime`):** `fromisoformat` follows CPython 3.15.3 and raises `ValueError` for a date part with trailing characters and for day 0 at `24:00`.
- `a ?? b` on a `T?` evaluates `b` only when `a` is absent; before, `b` always ran (#3016).
- .NET interop: a generic method call with explicit type arguments takes the only overload that accepts its argument count, wherever the library declares it, and otherwise the first declared, as before (#3014); a property accessor no longer hides a method of the same spelling, such as `set_parent` on a Unity `Transform` (#2991).
- A module's private `__name` functions and properties can be used by its own classes (#2998), and a local named like an imported module is no longer taken for the module.
- Modules outside the entry file's folder are named `__Outside<n>.<path>` in .NET and by their path below the `-m` folder when an object is displayed; this also fixes a compile failure for some `-m` folders (#3000).
- `sharpyc project` takes `--server`, as `build` and `run` do, and the compile server survives a client that disconnects.
- Comparing numbers and comparable structs (also inside sorts), and struct dictionary keys under Unity's Mono, no longer box (#2999).
- NuGet dependencies: on `netstandard2.1`, Core takes `Microsoft.Bcl.AsyncInterfaces` 11.0.0 and Stdlib pins `System.Text.Json` 11.0.1 for a security advisory (GHSA-jhxf-6qff-p2jg).
- The compiler, language server, Core and Stdlib went through a simplification round that is meant to change no behaviour.

## [0.26.0] - 2026-12-04

No extension-facing changes beyond a dependency bump (`vscode-languageclient` 11.0.1); version bumped with the toolchain.

## [0.25.1] - 2026-11-19

No extension-facing changes; version bumped with the toolchain.

Toolchain-side:
- The SharpyLang.Core, SharpyLang.Stdlib and sharpyc NuGet packages name the CPython licence by its OSI-approved SPDX id, `Python-2.0`, so nuget.org accepts them. 0.25.0 reached nuget.org as SharpyLang.Compiler only; 0.25.1 publishes all four.

## [0.25.0] - 2026-11-19

No extension-facing changes beyond dependency bumps (`vscode-languageclient` 11.0.0, `esbuild` 0.28.2); version bumped with the toolchain.

Toolchain-side:
- **Breaking (stdlib/core):** `socket.error.errno` carries the platform errno as `int | None` (`None` on a timeout), and an accepted socket is blocking or takes the default timeout; aware `datetime` values compare, subtract and hash by instant, and `fromisoformat` is a strict ISO parser; codec names, error handlers and the codec error walk follow Python 3.15.
- Module and `@static` values are ready before use (N3): statics bind by MRO through one resolver, including through subclasses, generics and import aliases, and a Guarded store's slow path moves out of line.
- Membership totality: `in` is decided by the nearest `__iter__`, optional needles (`T | None in y`) are admitted, and a CLR membership needle honours call conversions (#2647).
- Enum identity: `is` on enums compares by member and never runs a user `__eq__`; `==` across enum types is `False`, and two string-backed enums compare as `StrEnum` strings.
- Exceptions: `/` and `**` by zero raise `ZeroDivisionError` (#2517), an except handler that an earlier handler covers is omitted, a `SystemExit` handler after `except Exception` is refused, and `OSError` subclasses follow the path state.
- Statements ahead of a constructor chaining call are refused under one SPY0292 rule; a chain's None-test subject reads un-narrowed (#2648).
- Operator and type-test lowerings are read from the IR.
- Builds identify up-to-date inputs by content, with a verified per-user cache for replaced reference images.

## [0.24.0] - 2026-11-09

No extension-facing changes beyond a dependency bump (`@azure/msal-node`); version bumped with the toolchain.

Toolchain-side:
- Module and import naming is one rule at every consumer: a from-import binds the defining module's own declaration (a re-export resolves to its declaration before identities compare, so a type imported both directly and through a re-exporter is one import), a module variable, const or property reached through its module is spelled by its declaration's materialized name (SCREAMING_CASE properties, renamed defs, package `__init__` forwarders included), a module property is an export like every other module-level declaration, and module-level C# name collisions are keyed by name and generic arity across the class, union and property kinds (#2422, #2423, #2426).
- Static initializers in class, struct and interface bodies are ordered: a forward read of a `@static` field, property, method or non-compile-time const sibling is refused with a message naming the position, nested receivers (`Outer.Inner.b`) resolve, and the temporary SPY0200 arm for a `@static` read from an initializer retires (#2384, #2425).
- Type-body members are emitted in source order; a lone auto `set` half emits a synthesized backing field and a set-only property, an `@abstract` lone `set` half declares no storage, an explicit interface implementation claims no bare name, and SPY0407 runs on the module host (#2382, #2390).
- Constructors: `self.<m> op= v` in `__init__` takes the augmented path, and an unannotated collection binding keeps its CLR identity, so the operators its annotated spelling accepts are no longer refused (#2439, #2449).
- Core follows Python: the exception hierarchy mirrors CPython's MRO, the `OSError` family is re-rooted on Core with `IOError` as `OSError`, `str.encode` and `bytes.decode` raise Python's Unicode errors, `round()` follows `float.__round__` and `int.__round__`, `dict` keeps insertion order across a remove and an insert, and `date`, `time`, `datetime`, `numpy` and `requests` raise Python errors instead of CLR ones (#2124, #2440, #2461, #2477).
- Performance: a warm no-change `--incremental` build is an up-to-date check (about 0.3 s on the stdlib project), the cache key covers compilation options and references, references load lazily, and element accessors inline with a fast bounds path (#2114).

## [0.23.0] - 2026-10-29

### Fixed
- Code actions keep the source's shape. Wrap in try/except, Extract method/variable, Inline variable, Remove unused import, Organize Imports and the if↔match conversions move whole regions: nested blocks, continuation lines, comments, blank lines and multi-line literals survive, and every action writes the document's own line break (#2232, #2296).
- In project mode, diagnostics are published through one route on every event (open, change, close, watched-file change, project reload). Closing a file whose unsaved buffer differed from disk republishes it from disk, and a sibling file's diagnostic no longer drops the whole publication (#2242).
- Go-to-definition and go-to-implementation resolve a module-qualified member (`lib.build`) and a name used in a generic call, a type argument or a type alias, such as a call of `Box[int]` (#2242).
- Format Document preserves blank-line placement after decorators, at body start and at the end of the file (#2239).

Toolchain-side:
- A type body gives one name one meaning at every consumer. A property's split halves (`property get a` + `property set a`) are one C# property in every host. An interface property cannot mix an abstract accessor with a bodied one (SPY0617). Two defaulted auto halves are refused (SPY0407). An explicit interface implementation (`property IShape.area`) claims no bare name, and a union case claims its name like every member (#2382, #2390).
- A bare class-body read outside a method resolves what C# resolves in that position. An initializer reads `const` and `@static` siblings declared earlier in the body, a parameter default reads a `const`, and every other read is refused with a message naming the position (#2384).
- A `.spyproj` `<Reference>` honours `<HintPath>` (#2223). A type definition, import, property or event outside a declaring position is SPY0708. A `;` between statements is SPY0150, and a nested `def` that redeclares a name is SPY0204.
- Python whitespace, `str.center` padding and integer-text parsing follow CPython (#2347, #2348, #2357).

## [0.22.1] - 2026-10-10

### Fixed
- Format Document and format on type no longer damage a document the parser cannot read. When the language server falls back to re-indenting only, it never changes which block a line belongs to and never edits inside a string or a continuation line. It leaves comment-only lines exactly as written and makes no edits below a bracket that was never closed. A Format Selection whose range ends at column 0 leaves the next line alone (#2168, #2273, #2275, #2276, #2279, #2280, #2290).
- Every formatting route counts lines the way the editor does: a lone `\r` is a line break (#2168).

Toolchain-side:
- `sharpyc run`, `build`, `compile` and `project` work on Windows again. A Debug build wrote the native Windows PDB, whose writer is not shipped, and failed with SPY0908 CS0041. It now writes a portable PDB on every platform (#2291).
- `-m` / `<ModulePath>` search paths reach import resolution.
- `x is None` is a reference null check on every type. `== None` on a .NET reference calls that type's `==` operator.
- An import that resolves to a `.spy` outside the project's sources is SPY0313, not an internal error. An async generator expression is refused with SPY0358.
- `threading.Barrier` behaves like CPython's: `wait()` returns the arrival index, and a reset, abort or timeout raises `BrokenBarrierError` in every waiter.

## [0.22.0] - 2026-10-04

### Changed
- Format Document always writes 4-space indentation. The language server ignores the editor's `tabSize` / `insertSpaces` (#2062).
- When formatting would drop a comment or an escape, fail to re-parse, or change the program, the language server now returns no edits and leaves the document unchanged, instead of silently damaging the file (SPY0912; #2062, #2077, #2157).

Toolchain-side:
- A `.spyproj` can pin its module root with `<SourceRoot>`. Absolute imports, module namespaces and the `--emit-cs-to` layout are then spelled from that directory instead of the common directory of the sources, so adding a source in a new top-level folder no longer renames every module. A missing root, or a source outside it, is refused when the project loads.
- The parser now accepts parenthesized `from m import (a, b,)`.
- `raise` is accepted as a match-expression arm.
- Integer suffixes are accepted on hex, binary and octal literals.
- `== None` / `!= None` on a non-nullable CLR reference is refused, with a steer to `is None`.
- `compile` honours, refuses or documents every option for each input kind.
- Socket timeouts govern `connect` and `accept`.
- A local named `_` compiles correctly. The bare `_` placeholder rules now read only the unescaped spelling.

## [0.21.0] - 2026-09-29

### Added
- The `let` keyword is coloured as a keyword (TextMate grammar). The language server marks `let` as a keyword token and every `let`-declared name — single, tuple element, starred, and `out let` — as a declaration token; inlay hints show the inferred type on `let x = e` (#1974, Stage 1).

Toolchain-side: `let` is a reserved keyword. `let <target>[: T] = e` introduces a fresh block-scoped binding even when the name already exists, `out let x[: T]` declares inline, and `let` at module or type-body scope is refused (SPY0340, steering to `const` / a field). Bare `x = e` and annotated `x: T = e` still declare in this stage; `auto` is deprecated in favour of `let`. The bare identifier `let` now needs backticks.

## [0.20.0] - 2026-09-16

No extension-facing changes; version bumped with the toolchain. Toolchain-side (P4b, CLR interop residue): CLR-backed type names are emitted from their reflected type and qualified `global::` on every spelling; an aliased import binds the same symbol as the un-aliased one; one type-denoting-receiver classifier types `G[int].K` and nested static chains (`Environment.SpecialFolder.Desktop`) instead of leaking; CLR member access on a Sharpy builtin receiver exposes only its Sharpy names (`xs.Count` → SPY0203 with a `len(xs)` steer); a `.NET` `IDictionary`/`IReadOnlyDictionary` materializes into `dict[K,V]` like a sequence into `list[T]`; and the four builtin tagged-union case names are reserved against every qualified spelling (SPY0608) and every user re-declaration (SPY0212).

## [0.19.0] - 2026-09-05

No extension-facing changes; version bumped with the toolchain.

## [0.18.0] - 2026-09-04

### Changed
- No extension-facing changes (a dev-dependency bump only); version bumped with the toolchain. Toolchain-side (breaking): strict Optional construction — `Some(v)`/`None()` are the only constructors, `T → T?` and bare `None → T?` are refused with SPY0604 steers; one store-conversion seam decides every store position (integer constants, `float32`/`decimal` literals and `LiteralString` convert at declarations, stores, returns, defaults, arguments, elements, lambda bodies and walrus targets alike); numeric promotion follows C# §12.4.7 with constant operands converting first, `uint64 ** uint64` keeps its width; const cycles are detected through every expression edge; SPY0524 names an emitted-tree precedence inversion before the C# compile; the `inplace_augassign` feature flag is removed.

## [0.17.0] - 2026-08-30

### Changed
- No extension-facing changes; version bumped with the toolchain. Toolchain-side: in-place augmented assignment on collections graduated (SPY0478 retired); `try`/`else` without `except` is SPY0145; `del` reports one steer per target; CLR members are typed from reflection on every receiver kind, including their declared nullability (`T?` → `T | None`); stores are checked against the declared type; class patterns on generic builtins are decided by one classifier; augmented narrowing admits in-range constants.

## [0.16.1] - 2026-08-19

### Changed
- No extension-facing changes; version bumped with the toolchain. Toolchain-side, the NuGet library packages were renamed to the `SharpyLang.*` family (`SharpyLang.Core`, `SharpyLang.Stdlib`, `SharpyLang.Compiler`) because the `Sharpy.*` NuGet namespace is owned by an unrelated package family; assembly names and the `sharpyc` tool ID are unchanged.

## [0.16.0] - 2026-08-19

### Changed
- No extension-package changes; version realigned with the toolchain (toolchain releases 0.13.0–0.15.0 shipped without an extension bump, so this entry covers the gap since 0.12.0). Toolchain-side, the bundled language server picks up the recent semantic rounds' fixes visible in-editor — notably argument-driven overload selection for ambiguous CLR static calls (#1530) and honest `UnmappedClrType` diagnostics at the CLR seam (#1534) — and the compiler itself is now installable without this repo via `dotnet tool install -g sharpyc`.

## [0.12.0] - 2026-08-07

### Changed
- Bumped two npm dependencies (dependabot). No other extension-package changes; version bumped in lockstep with the toolchain. Toolchain-side, the bundled language server gained the round-8 fixes visible in-editor: rename now works from an unreferenced declaration (#1232), the server honors the client's log level so per-stage analysis attribution is reachable (#1225), and diagnostics reflect the round's semantic changes — builtin type names are refused in type declarations (#1240, #1241) and unpinned constructor aliases draw SPY0342 with tier-3 guidance (#1248).

## [0.11.0] - 2026-08-05

### Changed
- No extension-package changes; version bumped in lockstep with the toolchain. Toolchain-side, the bundled language server gained the round-7 fixes visible in-editor: parameter-name inlay hints now appear for calls inside comprehensions and lambdas (#1223), and unreferenced function-local consts get their inferred-type inlay hint (#1222).

## [0.10.0] - 2026-07-30

### Changed
- Migrated to `vscode-languageclient` 10. The minimum supported VS Code version rises to 1.91, which the new client requires (#1178)
- `sharpy.lsp.maxNumberOfProblems` and `sharpy.inlayHints.typeAnnotations` are now honored by the language server. Both had been contributed since 0.1.0 but were read by nothing (#1165)
- The three client-side settings (`sharpy.serverPath`, `sharpy.trace.server`, `sharpy.debug.dotnetPath`) say so in their descriptions (#1165)

### Removed
- `sharpy.format.indentSize` and `sharpy.inlayHints.parameterNames`. Both were contributed in the initial release and never implemented — there is no formatting provider and no parameter-name inlay hint (#1165)

### Security
- Dependency refresh draining eight denial-of-service advisories across the build and packaging chain (brace-expansion, fast-uri, js-yaml, linkify-it). The last three required the `vscode-languageclient` major bump to reach a patched minimatch (#1177, #1178)

## [0.9.0] - 2026-07-29

### Added
- `sharpy.features` setting — the editor's counterpart of `sharpyc --enable-feature`, enabling experimental syntax for in-editor analysis. A workspace `.spyproj`'s `<Features>` is layered under it and cannot be disabled from settings (#1149)

### Fixed
- Settings now actually reach the language server. `synchronize.configurationSection: "sharpy"` was missing, so the client sent `didChangeConfiguration` with null settings and server-side settings — `sharpy.features` and `sharpy.transitionHints.enabled` — never arrived (#1149)

## [0.8.0] - 2026-07-24

No extension-facing changes; version bumped with the toolchain.

## [0.7.0] - 2026-07-22

No extension-facing changes; version bumped with the toolchain.

## [0.6.1] - 2026-06-30

No extension-facing changes; version bumped with the toolchain.

## [0.6.0] - 2026-06-29

No extension-facing changes; version bumped with the toolchain.

## [0.5.0] - 2026-06-21

### Added
- Syntax highlighting for the postfix `?` error-propagation operator (#982)

### Changed
- Dependency updates

## [0.4.2] - 2026-06-19

### Changed
- Dependency updates

## [0.4.1] - 2026-06-14

### Changed
- Dependency updates

## [0.4.0] - 2026-06-12

No extension-facing changes; version bumped with the toolchain.

## [0.3.0] - 2026-06-10

No extension-facing changes; version bumped with the toolchain.

## [0.2.0] - 2026-06-02

### Changed
- Dependency updates

## [0.1.4] - 2026-05-20

Covers everything after the initial release: 0.1.1 through 0.1.3 were toolchain-wide
version bumps published without separate extension notes.

### Added
- Debug Adapter Protocol integration for `.spy` files — launch configurations, the `Sharpy: Run File` snippet, and the `sharpy.debug.dotnetPath` setting
- Breakpoint gutter support for `.spy` files via the `breakpoints` contribution (#609)
- `sharpy.transitionHints.enabled` setting, controlling hints about Python/C# behavioral differences
- Marketplace icon and Sharpy branding
- Extension build support in `build_sharpy` (`--project vscode`)

### Changed
- Dual-licensed under Apache 2.0 and MIT (#645)
- Language server startup failures are now reported gracefully in the output channel and status bar instead of failing silently

### Security
- The manifest is hardened against workspace settings injection: the extension declares `untrustedWorkspaces.supported: false`, and `sharpy.serverPath` / `sharpy.debug.dotnetPath` are `machine`-scoped so a repository cannot point them at an attacker-supplied binary (#460)
- Executable paths are validated before being spawned; a configured `serverPath` that does not resolve to a file falls back to `sharpyc` with a warning (#461)
- Dependency updates

## [0.1.0] - 2026-03-06

### Added
- Initial release
- Syntax highlighting for `.spy` files via TextMate grammar
- Language server integration (diagnostics, hover, go-to-definition)
- Code snippets for common constructs (def, class, if, for, match, try, with, async def)
- Status bar indicator for language server state
- Commands: Restart Language Server, Show Output Channel
- Settings for server path, tracing, max problems, indent size, and inlay hints
- Language configuration: auto-closing pairs, bracket matching, comment toggling, indentation rules, on-enter rules
