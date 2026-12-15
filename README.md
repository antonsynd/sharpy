<p align="center">
  <img src="editors/vscode/icons/sharpy-icon.png" alt="Sharpy" width="128" />
</p>

<h1 align="center">Sharpy</h1>

<p align="center">
  <a href="https://github.com/antonsynd/sharpy/actions/workflows/dotnet10.yml"><img src="https://github.com/antonsynd/sharpy/actions/workflows/dotnet10.yml/badge.svg" alt=".NET 10 Build" /></a>
  <img src="https://img.shields.io/badge/.NET-10.0-blue" alt=".NET" />
</p>
<p align="center">
  <a href="https://www.nuget.org/packages/sharpyc"><img src="https://img.shields.io/nuget/v/sharpyc?label=sharpyc" alt="sharpyc NuGet" /></a>
  <a href="https://www.nuget.org/packages/SharpyLang.Core"><img src="https://img.shields.io/nuget/v/SharpyLang.Core?label=SharpyLang.Core" alt="SharpyLang.Core NuGet" /></a>
  <a href="https://www.nuget.org/packages/SharpyLang.Stdlib"><img src="https://img.shields.io/nuget/v/SharpyLang.Stdlib?label=SharpyLang.Stdlib" alt="SharpyLang.Stdlib NuGet" /></a>
  <a href="https://www.nuget.org/packages/SharpyLang.Compiler"><img src="https://img.shields.io/nuget/v/SharpyLang.Compiler?label=SharpyLang.Compiler" alt="SharpyLang.Compiler NuGet" /></a>
</p>

<p align="center"><strong>A statically-typed Pythonic language for .NET</strong></p>

```python
# shapes.spy
from system import Math

union Shape:
    case Circle(radius: float)
    case Rect(width: float, height: float)

def area(shape: Shape) -> float:
    match shape:
        case Circle(r):
            return Math.PI * r ** 2
        case Rect(w, h):
            return w * h

def parse(spec: str) -> Shape !str:
    match spec.split():
        case ["circle", r]:
            return Ok(Shape.Circle(float(r)))
        case ["rect", w, h]:
            return Ok(Shape.Rect(float(w), float(h)))
        case _:
            return Err(f"unknown shape: {spec}")

def describe(spec: str) -> str !str:
    shape = parse(spec)?
    return Ok(f"{spec}: {area(shape):.2f}")

def main():
    for spec in ["circle 1", "rect 2 3", "hexagon 4"]:
        match describe(spec):
            case Ok(line):
                print(line)
            case Err(reason):
                print(reason)
```

```bash
$ sharpyc run shapes.spy
circle 1: 3.14
rect 2 3: 6.00
unknown shape: hexagon 4
```

## Getting Started

Requires [.NET 10.0 SDK](https://dotnet.microsoft.com/download). .NET 11 (released 2026-11-10) is not a
target yet ([#2548](https://github.com/antonsynd/sharpy/issues/2548)): `sharpyc` and the programs it
compiles target `net10.0`, so they need the .NET 10 runtime even on a machine that has .NET 11.

```bash
dotnet tool install -g sharpyc
```

Then save this as `hello.spy` and run it:

```python
# hello.spy
def greet(name: str) -> str:
    return f"Hello, {name}!"

def main():
    print(greet("World"))
```

```bash
$ sharpyc run hello.spy
Hello, World!
```

### Release Archives

Each [GitHub release](https://github.com/antonsynd/sharpy/releases) also ships a self-contained
`sharpyc-<rid>.tar.gz` / `.zip` that starts without any .NET install. Compiling needs nothing else;
`sharpyc run` needs the [.NET 10 runtime](https://dotnet.microsoft.com/download/dotnet/10.0) to start
the program, and `--self-contained` or a `.spyproj` with `<PackageReference>` items need the .NET 10
SDK. Without them those commands stop before compiling with SPY0913, naming what to install.

### From Source

```bash
git clone https://github.com/antonsynd/sharpy.git
cd sharpy
dotnet build sharpy.sln
dotnet run --project src/Sharpy.Cli -- run hello.spy
```

## Documentation

- [Documentation Site](https://antonsynd.github.io/sharpy/) — language reference, stdlib API, tooling
- [Playground](https://antonsynd.github.io/sharpy/playground/) — try Sharpy in the browser
- [Language Specification](docs/language_specification/)
- [VS Code Extension](editors/vscode/) — syntax highlighting, LSP integration
- [Editor Integration](docs/tooling/editor-integration.md) — Neovim, Emacs, Sublime Text, Helix, Zed
- [Contributing](CONTRIBUTING.md)
- [Governance](GOVERNANCE.md) — benevolent-dictator model, no fixed roadmap

## Community

- [GitHub Issues](https://github.com/antonsynd/sharpy/issues) — bug reports, feature requests

## License

Licensed under either of [Apache License, Version 2.0](LICENSE-APACHE) or [MIT License](LICENSE-MIT) at your option.

Unless you explicitly state otherwise, any contribution intentionally submitted
for inclusion in this project shall be dual licensed as above, without any
additional terms or conditions.

Sharpy is Apache-2.0 OR MIT. Some packages also ship third-party code or data, credited with its licence text in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), and their licence expressions add those licences (SPDX ids): `SharpyLang.Core` adds `Python-2.0` (CPython ports) and `Unicode-3.0` (Unicode case-folding data); `SharpyLang.Stdlib` adds `Python-2.0` (CPython ports) and `MIT` (PyYAML's resolver patterns and scalar-style rules); `sharpyc`, which ships both libraries, adds `Python-2.0`, `Unicode-3.0` and `MIT`.
