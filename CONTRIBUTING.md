# Contributing to Sharpy

## How Contributions Work

Sharpy is run as a benevolent dictatorship (see [GOVERNANCE.md](GOVERNANCE.md)): the maintainer alone decides the direction of the language and its ecosystem. There is no defined roadmap beyond a complete, stable syntax and semantics and (mostly) bug-free compilation and runtime behavior.

- **Bug fixes are welcome.** Compiler, runtime, stdlib, tooling, docs, and test fixes don't need prior approval. For anything non-trivial, opening an issue first saves effort.
- **Direction is not up for a vote.** New syntax, new semantics, new stdlib surface, and new tooling scope are the maintainer's call. You may propose them in an issue, but a PR that changes the language's direction may be declined however well made, so please discuss before investing time.
- **Forking is fine.** If you want a different direction, you're free to fork under the [Apache-2.0 or MIT](#license) license.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (Sharpy targets `net10.0`; .NET 11 is not supported yet, see #2548)
- Python 3 (for verifying language semantics)

On Linux or macOS, `build_tools/setup_env.sh` installs all of it: the .NET 10 SDK as
`dotnet`, the .NET 11 SDK in its own directory as `dotnet11` (off PATH, for when #2548
lands; see below), the local .NET tools, CPython 3.15 plus the CI oracle version in `.python-version`
(via uv), and a `.venv` with the `build_tools` dependencies. Run
`build_tools/setup_env.sh --help` for options (`--build` builds and smoke-tests), then
`source .venv/sharpy-env.sh` in each shell.

`setup_env.sh` also installs the git hooks in `build_tools/githooks`. Without it, as on a machine
that already has .NET and Python, run `build_tools/install_githooks.sh` once per clone. `commit-msg`
refuses a subject over 72 characters or a GitHub closing keyword (`fixes #N`; write `Refs #N`);
`pre-push` checks the same over the pushed commits and runs `build_tools/check_skill_refs.py`.
CI runs every one of these again; `--no-verify` skips the hook, not CI.

`python3 build_tools/dev.py doctor` checks a setup: the .NET 10 SDK and runtime, `DOTNET_ROOT`
(an app host such as the built `sharpyc` looks there first), whether the built `sharpyc` starts,
`python3.15`, the `.venv`, the git hooks and the local .NET tools. Each problem comes with the
command that fixes it. `python3 build_tools/dev.py sync` applies the cheap fixes (the git hooks,
`dotnet tool restore`); `sync --venv` also creates or refreshes the `.venv` with the packages
`setup_env.sh` installs, without touching an SDK or a CPython. Claude Code runs `doctor --quiet` at the start of each session.

The root `global.json` pins the SDK to 10.0.x (`rollForward: latestFeature`), so a machine or
CI image that also has SDK 11 still builds with 10. The .NET 11 host honours the pin too:
inside the repo `dotnet11` fails with "A compatible .NET SDK was not found" (outside it,
`dotnet11 --version` works). Work on #2548 runs SDK 11 here by setting `sdk.version` in
`global.json` to `11.0.100` on its own branch; do not remove or loosen the pin elsewhere,
CI depends on it.

## Build and Test

```bash
git clone https://github.com/antonsynd/sharpy.git
cd sharpy
dotnet build sharpy.sln
dotnet test
```

## Run and Inspect

```bash
dotnet run --project src/Sharpy.Cli -- run file.spy           # Compile and run
dotnet run --project src/Sharpy.Cli -- emit csharp file.spy   # View generated C#
dotnet run --project src/Sharpy.Cli -- explain SPY0200        # Explain an error code
```

## Project Layout

The compiler pipeline:

```
.spy → Lexer → Parser (AST) → Semantic → ValidationPipeline → RoslynEmitter → C# → .NET IL
```

See [docs/architecture.md](docs/architecture.md) for architecture details.

> **AI contributors:** See [CLAUDE.md](CLAUDE.md) for AI-specific guidance.

## Tests

File-based integration tests live in `src/Sharpy.Compiler.Tests/Integration/TestFixtures/` and are auto-discovered:

- `.spy` + `.expected` — expected stdout (exact match)
- `.spy` + `.error` — expected error substring

```bash
dotnet test --filter "FullyQualifiedName~FileBasedIntegrationTests"  # File-based tests
dotnet test --filter "FullyQualifiedName~Lexer"                      # By component
dotnet test --filter "DisplayName~my_feature"                        # By name
```

## Before Submitting

1. `dotnet build sharpy.sln` — builds cleanly
2. `dotnet test` — all tests pass
3. Tests cover the change
4. Never modify `.expected` files to make tests pass — fix the implementation

## License

Unless you explicitly state otherwise, any contribution intentionally submitted
for inclusion in this project shall be dual licensed under [Apache-2.0](LICENSE-APACHE) or [MIT](LICENSE-MIT), without any additional terms or conditions.
