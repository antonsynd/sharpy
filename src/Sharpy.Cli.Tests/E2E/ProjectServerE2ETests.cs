using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using Sharpy.Cli.Services;
using Xunit;
using static Sharpy.Cli.Tests.E2E.CompileServerE2ETests;

namespace Sharpy.Cli.Tests.E2E;

/// <summary>
/// <c>sharpyc project --server</c> (antonsynd/sharpy-unity#24): the server answers as a fresh process
/// does, whatever it compiled before, and whenever it cannot, the command compiles by itself.
/// </summary>
public sealed class ProjectServerE2ETests : IDisposable
{
    const string Project = """
        <Project>
            <PropertyGroup>
                <RootNamespace>Probe</RootNamespace>
                <OutputType>exe</OutputType>
                <EntryPoint>main.spy</EntryPoint>
            </PropertyGroup>
            <ItemGroup>
                <SourceFile Include="*.spy" />
            </ItemGroup>
        </Project>
        """;

    const string PlainMain = "from lib import value\n\ndef main():\n    print(value())\n";
    const string GreeterMain = "from Tablegreeter import Greeter\n\ndef main():\n    print(Greeter().greet())\n";
    const string Greeter = "class Greeter:\n    def greet(self) -> str:\n        return \"one\"\n";

    readonly TempWorkspace _ws = new();
    readonly string _pipe = "spy-pj-" + Guid.NewGuid().ToString("N")[..8];

    public ProjectServerE2ETests()
    {
        _ws.WriteFile("app/app.spyproj", Project);
        _ws.WriteFile("app/main.spy", PlainMain);
        _ws.WriteFile("app/lib.spy", "def value() -> int:\n    return 1\n");
    }

    public void Dispose() => _ws.Dispose();

    /// <summary>
    /// One server, one change after another: a source, an option, a reference, the reference's file, the
    /// directory. After each, the server's answer (exit code, both streams, every file written) is that of
    /// a fresh process for the same command. The expected exit codes keep the comparison from being vacuous.
    /// </summary>
    [Fact]
    public void ASequenceOfChanges_AnswersAsFreshProcesses()
    {
        var library = _ws.PathFor("lib/Tablegreeter.dll");
        BuildLibrary(library, Greeter);

        void Lib(string text) => _ws.WriteFile("app/lib.spy", text);
        void Main(string text) => _ws.WriteFile("app/main.spy", text);
        const string warns = "def value() -> int:\n    unused = 3\n    return 2\n";

        var steps = new (string Name, Action Change, string Directory, string[] Args, int Exit)[]
        {
            ("first", () => { }, "app", new[] { "app.spyproj" }, 0),
            ("same again", () => { }, "app", new[] { "app.spyproj" }, 0),
            ("source changed, with a warning", () => Lib(warns), "app", new[] { "app.spyproj" }, 0),
            ("--warn-as-error", () => { }, "app", new[] { "app.spyproj", "--warn-as-error" }, 1),
            ("--nowarn", () => { }, "app", new[] { "app.spyproj", "--warn-as-error", "--nowarn", "SPY0451" }, 0),
            ("no options again", () => { }, "app", new[] { "app.spyproj" }, 0),
            ("source broken", () => Lib("def value() -> int:\n    a: int = \"x\"\n    b: int = \"y\"\n    return 2\n"), "app", new[] { "app.spyproj" }, 1),
            ("--max-errors", () => { }, "app", new[] { "app.spyproj", "--max-errors", "1" }, 1),
            ("--verbose", () => { }, "app", new[] { "app.spyproj", "--verbose" }, 1),
            ("--verbose taken away", () => { }, "app", new[] { "app.spyproj" }, 1),
            ("source mended, no deployment", () => Lib("def value() -> int:\n    return 3\n"), "app",
                new[] { "app.spyproj", "--no-deps" }, 0),
            ("Release, found in the directory", () => { }, "app", new[] { "-c", "Release" }, 0),
            ("other directory, relative paths", () => { }, ".", new[] { "app/app.spyproj", "--clean" }, 0),
            ("reference missing", () => Main(GreeterMain), "app", new[] { "app.spyproj" }, 1),
            ("reference given", () => { }, "app", new[] { "app.spyproj", "-r", library }, 0),
            ("reference found on a module path", () => { }, "app", new[] { "app.spyproj", "-r", "Tablegreeter", "-m", "../lib" }, 0),
            ("reference taken away", () => { }, "app", new[] { "app.spyproj" }, 1),
            ("reference rebuilt without the method", () => BuildLibrary(library, Greeter.Replace("greet", "hail")), "app",
                new[] { "app.spyproj", "-r", library }, 1),
            ("reference rebuilt with it", () => BuildLibrary(library, Greeter.Replace("one", "two")), "app",
                new[] { "app.spyproj", "-r", library }, 0),
            ("reference replaced, its file time kept", () =>
                {
                    var time = File.GetLastWriteTimeUtc(library);
                    BuildLibrary(library, $"{Greeter}    def hail(self) -> str:\n        return \"{new string('x', 2000)}\"\n");
                    File.SetLastWriteTimeUtc(library, time);
                    Main(GreeterMain.Replace("greet()", "hail()"));
                }, "app", new[] { "app.spyproj", "-r", library }, 0),
            ("incremental", () => Main(PlainMain), "app", new[] { "app.spyproj", "--incremental" }, 0),
            ("feature on", () => { }, "app", new[] { "app.spyproj", "--enable-feature", "defer" }, 0),
            ("no such project", () => { }, "app", new[] { "none.spyproj" }, 1),
        };

        var failures = new List<string>();
        WithServer(() =>
        {
            foreach (var (name, change, directory, args, exit) in steps)
            {
                change();
                var command = args.Prepend("project").Append("--emit-cs-to").Append("cs").ToArray();
                var served = Observe(directory, command.Append($"--server={_pipe}").ToArray());
                var fresh = Observe(directory, command);

                fresh.ExitCode.Should().Be(exit, $"[{name}] the fresh process\n{fresh.Text}");
                served.Text.Should().NotContain("compiling in-process", $"[{name}] the server must serve it");
                if (served.Text != fresh.Text)
                    failures.Add($"[{name}]\n--- server\n{served.Text}\n--- fresh\n{fresh.Text}");
            }
        });

        failures.Should().BeEmpty(string.Join("\n\n", failures));
    }

    /// <summary>Two projects compiled at the same time through one server: each gets its own answer, whoever compiles it.</summary>
    [Fact]
    public void TwoClientsAtOnce_EachGetsItsOwnAnswer()
    {
        _ws.WriteFile("other/app.spyproj", Project);
        _ws.WriteFile("other/main.spy", PlainMain);
        _ws.WriteFile("other/lib.spy", "def value() -> str:\n    return 1\n");

        WithServer(() =>
        {
            var args = new[] { "project", "app.spyproj", $"--server={_pipe}" };
            for (var round = 0; round < 3; round++)
            {
                var good = Task.Run(() => Exec(_ws.PathFor("app"), args));
                var bad = Task.Run(() => Exec(_ws.PathFor("other"), args));
                good.GetAwaiter().GetResult().ExitCode.Should().Be(0, good.Result.StdOut + good.Result.StdErr);
                good.Result.StdErr.Should().NotContain("SPY");
                bad.GetAwaiter().GetResult().ExitCode.Should().Be(1, bad.Result.StdOut + bad.Result.StdErr);
                bad.Result.StdErr.Should().Contain("SPY0260").And.Contain(Path.Combine("other", "lib.spy"));
            }
        });
    }

    [Fact]
    public void NoServer_CompilesInProcess()
    {
        var result = Exec(_ws.PathFor("app"), "project", "app.spyproj", $"--server={_pipe}");

        result.ExitCode.Should().Be(0, result.StdErr);
        result.StdErr.Should().Contain($"no compile server on pipe '{_pipe}'").And.Contain("compiling in-process");
        Assemblies().Should().NotBeEmpty();
    }

    /// <summary>
    /// A stopped client leaves its compile running in the server. The same command run again, through
    /// the server or not, waits, and reads the sources only then: the last compile has the newest.
    /// </summary>
    [Theory]
    [InlineData("project", true)]
    [InlineData("project", false)]
    [InlineData("compile", false)]
    public async Task ASecondCompileOfTheProject_WaitsAndReadsTheNewestSources(string name, bool server)
    {
        var project = _ws.PathFor("app/app.spyproj");
        using var process = server ? StartServer(_pipe) : null;
        try
        {
            if (process != null)
                WaitUntilListening(_pipe, process);

            ProjectLock.TryTake(project, TimeSpan.Zero, out var held).Should().BeTrue();
            var command = Task.Run(() => server
                ? Exec(_ws.Root, name, project, $"--server={_pipe}")
                : Exec(_ws.Root, name, project));
            using (held)
            {
                (await Task.WhenAny(command, Task.Delay(6000))).Should().NotBe(command, "the project is still being compiled");
                Assemblies().Should().BeEmpty();
                _ws.WriteFile("app/lib.spy", "def value() -> str:\n    return 1\n");
            }

            var result = await command;
            result.StdErr.Should().Contain("SPY0260", "the sources are those of the end of the wait")
                .And.Contain("another sharpyc is compiling app.spyproj; waiting");
            result.ExitCode.Should().Be(1);
        }
        finally
        {
            TryShutdown(_pipe);
            if (process != null)
                StopServer(process);
        }
    }

    /// <summary>One project has one lock, however its path is written; another project has another.</summary>
    [Fact]
    public void TheProjectLock_IsTheSame_ForEverySpellingOfThePath()
    {
        var project = _ws.PathFor("app/app.spyproj");
        var other = _ws.PathFor("app/other.spyproj");
        var spellings = new System.Collections.Generic.List<string>
        {
            _ws.PathFor("app/../app/app.spyproj"), _ws.PathFor("APP/App.SPYPROJ"),
        };
        if (!OperatingSystem.IsWindows()) // a link takes a privilege there
        {
            Directory.CreateSymbolicLink(_ws.PathFor("linked"), "app");
            File.CreateSymbolicLink(_ws.PathFor("linked.spyproj"), _ws.PathFor("linked/app.spyproj"));
            spellings.AddRange(new[] { _ws.PathFor("linked/app.spyproj"), _ws.PathFor("linked.spyproj") });
        }

        ProjectLock.TryTake(project, TimeSpan.Zero, out var held).Should().BeTrue();
        using (held)
        {
            foreach (var spelling in spellings)
                ProjectLock.TryTake(spelling, TimeSpan.Zero, out _).Should().BeFalse(spelling);

            ProjectLock.TryTake(other, TimeSpan.Zero, out var free).Should().BeTrue("control");
            free!.Dispose();
        }
    }

    /// <summary>Links in a circle have no end to follow; the path is then taken as it is written.</summary>
    [Fact]
    public void TheProjectLock_OfLinksInACircle_IsTaken()
    {
        if (OperatingSystem.IsWindows())
            return; // a link takes a privilege there
        File.CreateSymbolicLink(_ws.PathFor("one"), "two");
        File.CreateSymbolicLink(_ws.PathFor("two"), "one");

        ProjectLock.TryTake(_ws.PathFor("one/app.spyproj"), TimeSpan.Zero, out var held).Should().BeTrue();
        held.Should().NotBeNull();
        held!.Dispose();
    }

    /// <summary>The wait has a limit, and a home that takes no lock keeps nobody waiting.</summary>
    [Fact]
    public void TheProjectLock_GivesUpAtItsLimit_AndIsDoneWithoutWhereItCannotBeMade()
    {
        var project = _ws.PathFor("app/app.spyproj");
        ProjectLock.TryTake(project, TimeSpan.Zero, out var held).Should().BeTrue();
        using (held)
        {
            held.Should().NotBeNull();
            ProjectLock.TryTake(project, TimeSpan.FromMilliseconds(200), out var second).Should().BeFalse();
            second.Should().BeNull();
        }

        // A home that is a file: no directory can be made in it.
        var psi = new ProcessStartInfo("dotnet") { WorkingDirectory = _ws.PathFor("app"), RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { Path.Combine(AppContext.BaseDirectory, "sharpyc.dll"), "project", "app.spyproj" })
            psi.ArgumentList.Add(argument);
        if (OperatingSystem.IsWindows())
            return; // The home does not come from the environment there.
        var home = Directory.CreateDirectory(_ws.PathFor("home/.sharpy")).Parent!.FullName;
        File.WriteAllText(Path.Combine(home, ".sharpy", "locks"), "in the way");
        psi.Environment["HOME"] = home;
        using var process = Process.Start(psi)!;
        process.WaitForExit(60_000).Should().BeTrue("it must not wait for a lock nobody has");
        process.ExitCode.Should().Be(0);
    }

    /// <summary>
    /// A connection that the system refuses, as a sandbox does (here: a socket without permissions): the
    /// command compiles by itself, and a server says that it cannot open its pipe.
    /// </summary>
    [Fact]
    public void ARefusedSocket_EndsNothingWithAStackTrace()
    {
        if (OperatingSystem.IsWindows())
            return; // No socket behind the pipe.

        var path = Path.Combine(Path.GetTempPath(), _pipe);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path));
        socket.Listen();
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
            var result = Exec(_ws.PathFor("app"), "project", "app.spyproj", $"--server={path}");
            result.ExitCode.Should().Be(0, result.StdErr);
            result.StdErr.Should().Contain("compiling in-process");

            var server = Exec(_ws.Root, "server", "--pipe", path, "--idle-timeout", "1");
            server.ExitCode.Should().Be(1, server.StdErr);
            server.StdErr.Should().Contain("cannot open pipe").And.NotContain("Unhandled exception");
        }
        finally
        {
            File.Delete(path);
        }

        foreach (var impossible in new[] { "no/such", _ws.PathFor("no/such") })
        {
            var server = Exec(_ws.Root, "server", "--pipe", impossible, "--idle-timeout", "1");
            server.ExitCode.Should().Be(1, server.StdErr);
            server.StdErr.Should().Contain("cannot open pipe").And.NotContain("Unhandled exception");
        }
    }

    /// <summary>On Unix a name with a slash that is no full path is no pipe name; it ended the command with a stack trace.</summary>
    [Fact]
    public void AnImpossiblePipeName_CompilesInProcess()
    {
        var result = Exec(_ws.PathFor("app"), "project", "app.spyproj", "--server=no/such");

        result.ExitCode.Should().Be(0, result.StdErr);
        result.StdErr.Should().Contain("compiling in-process");
    }

    /// <summary>The value of --server is optional, so it takes the project after it; the one in the directory was built instead.</summary>
    [Theory]
    [InlineData("sub/other.spyproj")]
    [InlineData("sub/other.SPYPROJ")]
    public void AProjectTakenForThePipe_IsRefused(string other)
    {
        _ws.WriteFile(Path.Combine("app", other), Project);
        var result = Exec(_ws.PathFor("app"), "project", "--server", other);

        result.ExitCode.Should().Be(1);
        result.StdErr.Should().Contain("Put the project first");
        Assemblies().Should().BeEmpty();
    }

    /// <summary>With the project named, the value of --server can only be the pipe's name.</summary>
    [Fact]
    public void APipeNamedLikeAProject_IsAPipe_WhenTheProjectIsNamed()
    {
        var result = Exec(_ws.PathFor("app"), "project", "app.spyproj", $"--server={_pipe}.spyproj");

        result.ExitCode.Should().Be(0, result.StdErr);
        result.StdErr.Should().Contain("compiling in-process", "nobody serves that pipe");
        Assemblies().Should().NotBeEmpty();
    }

    /// <summary>A server that serves somebody else is not waited for, and is not left a compile to do later.</summary>
    [Fact]
    public void ABusyServer_CompilesInProcess()
    {
        WithServer(() =>
        {
            using (var holder = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                holder.Connect(5000);
                var result = Exec(_ws.PathFor("app"), "project", "app.spyproj", $"--server={_pipe}");
                result.ExitCode.Should().Be(0, result.StdErr);
                result.StdErr.Should().Contain("compiling in-process");
                Assemblies().Should().NotBeEmpty();
            }

            Send(new CompileServerRequest { Command = CompileServerProtocol.CommandProject, Input = _ws.PathFor("app/app.spyproj") })
                .CompileOrdinal.Should().Be(1, "the server recovers, and has compiled nothing for the client that gave up");
        });
    }

    /// <summary>
    /// A server of another build does not know every field of the request and would drop it silently, so
    /// it is never sent one, on any route. An older server's answer has no build id at all.
    /// </summary>
    [Theory]
    [InlineData("project", "some-other-build")]
    [InlineData("project", null)]
    [InlineData("build", "some-other-build")]
    [InlineData("run", null)]
    public void AServerOfAnotherBuild_IsNotSentTheCompile(string command, string? buildId)
    {
        var received = FakeServer(buildId, out var result, command);

        result.ExitCode.Should().Be(0, result.StdErr);
        result.StdErr.Should().Contain("another build of sharpyc").And.Contain("compiling in-process");
        received.Should().Equal(CompileServerProtocol.CommandPing);
    }

    [Fact]
    public void AServerThatDiesDuringTheCompile_CompilesInProcess()
    {
        var received = FakeServer(CompileServerProtocol.BuildId, out var result, "project");

        received.Should().Equal(CompileServerProtocol.CommandPing, CompileServerProtocol.CommandProject);
        result.ExitCode.Should().Be(0, result.StdErr);
        result.StdErr.Should().Contain("compiling in-process");
        Assemblies().Should().NotBeEmpty();
    }

    /// <summary>Colour follows the client's console, request by request, not the console the server was started in.</summary>
    [Fact]
    public void Colour_IsTheClients()
    {
        _ws.WriteFile("app/lib.spy", "def value() -> str:\n    return 1\n");
        WithServer(() =>
        {
            foreach (var colour in new[] { true, false, true })
            {
                var response = Send(new CompileServerRequest
                {
                    Command = CompileServerProtocol.CommandProject,
                    Input = _ws.PathFor("app/app.spyproj"),
                    Color = colour,
                });
                response.Stderr.Should().Contain("SPY0260");
                response.Stderr.Contains('\x1b').Should().Be(colour);
            }
        });
    }

    /// <summary>A restore depends on the environment of the command, which the server does not have.</summary>
    [Fact]
    public void AProjectWithPackages_IsLeftToTheClient()
    {
        _ws.WriteFile("app/app.spyproj", Project.Replace("<SourceFile",
            "<PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />\n        <SourceFile"));
        WithServer(() =>
        {
            var request = new CompileServerRequest { Command = CompileServerProtocol.CommandProject, Input = _ws.PathFor("app/app.spyproj") };
            Send(request).Error.Should().Contain("PackageReference");
            _ws.WriteFile("app/app.spyproj", Project);
            Send(request).Error.Should().BeNull("control: without packages the server compiles it");
        });
    }

    /// <summary>
    /// The server compiles against the standard library beside it. The same compiler beside another one
    /// (here: beside none) answers differently, so its command must not be sent there.
    /// </summary>
    [Fact]
    public void AServerWithAnotherStandardLibrary_IsAnotherBuild()
    {
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory).Where(f => Path.GetExtension(f) is ".dll" or ".json"))
        {
            if (Path.GetFileName(file) != "Sharpy.Stdlib.dll")
                File.Copy(file, Path.Combine(Directory.CreateDirectory(_ws.PathFor("copy")).FullName, Path.GetFileName(file)));
        }

        _ws.WriteFile("app/main.spy", "import math\n\ndef main():\n    print(math.floor(2.5))\n");
        WithServer(() =>
        {
            var args = new[] { "project", "app.spyproj", $"--server={_pipe}" };
            var other = ExecDll(_ws.PathFor("copy/sharpyc.dll"), _ws.PathFor("app"), args);
            other.StdErr.Should().Contain("another build of sharpyc").And.Contain("SPY0300");
            other.ExitCode.Should().Be(1);

            var own = Exec(_ws.PathFor("app"), args);
            own.StdErr.Should().NotContain("compiling in-process", "control: the server's own installation is served");
            own.ExitCode.Should().Be(0, own.StdErr);
        });
    }

    /// <summary>The directory a server was started in may be deleted: it held the lock for ever, and every client waited.</summary>
    [Fact]
    public void AServerWhoseDirectoryIsGone_StillCompiles()
    {
        if (OperatingSystem.IsWindows())
            return; // Windows does not delete a directory in use.

        var directory = Directory.CreateDirectory(_ws.PathFor("gone")).FullName;
        WithServer(() =>
        {
            Directory.Delete(directory);
            for (var ordinal = 1; ordinal <= 2; ordinal++)
            {
                Send(new CompileServerRequest { Command = CompileServerProtocol.CommandProject, Input = _ws.PathFor("app/app.spyproj") })
                    .Should().Match<CompileServerResponse>(r => r.ExitCode == 0 && r.Error == null && r.CompileOrdinal == ordinal);
            }
        }, directory);
    }

    /// <summary>On Unix a second server took the pipe from the first, which stayed, unreachable, with its memory.</summary>
    [Fact]
    public void ASecondServerOnThePipe_IsRefused()
    {
        WithServer(() =>
        {
            var second = Exec(_ws.Root, "server", "--pipe", _pipe, "--idle-timeout", "3");
            second.ExitCode.Should().Be(1, second.StdErr);
            second.StdErr.Should().Contain($"cannot open pipe '{_pipe}'");

            var result = Exec(_ws.PathFor("app"), "project", "app.spyproj", $"--server={_pipe}");
            result.StdErr.Should().NotContain("compiling in-process", "the first server still answers");
        });
    }

    /// <summary>A client that connects and says nothing, or reads no answer, keeps nobody else out.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStuckClient_IsDropped(bool asks)
    {
        using var server = StartServer(_pipe, idleTimeout: 0);
        try
        {
            WaitUntilListening(_pipe, server);
            using var silent = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            silent.Connect(2000);
            if (asks)
            {
                // More answers than the pipe holds, and nobody reads them.
                var ping = CompileServerProtocol.Serialize(new CompileServerRequest { Command = CompileServerProtocol.CommandPing }) + "\n";
                _ = silent.WriteAsync(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(ping, 20_000)))).AsTask();
            }

            // On Windows the stuck client has the pipe's only instance, and a command does not wait the
            // 10 seconds until it is dropped: it is asked again. The client stays connected all the while.
            ProcessResult result;
            var waited = Stopwatch.StartNew();
            do
            {
                result = Exec(_ws.PathFor("app"), "build", "main.spy", $"--server={_pipe}");
                result.ExitCode.Should().Be(0, result.StdErr);
            }
            while (result.StdErr.Contains("compiling in-process", StringComparison.Ordinal) && waited.Elapsed < TimeSpan.FromSeconds(40));

            result.StdErr.Should().NotContain("compiling in-process");
        }
        finally
        {
            TryShutdown(_pipe);
            StopServer(server);
        }
    }

    /// <summary><c>--verbose</c> prints on the server route of <c>build</c> and <c>run</c> what it prints without it.</summary>
    [Theory]
    [InlineData("build")]
    [InlineData("run")]
    public void Verbose_PrintsTheLogAndTheProvenance_OnTheServerRoute(string command)
    {
        _ws.WriteFile("app/main.spy", "from nowhere import x\n\ndef main():\n    print(x)\n");
        WithServer(() =>
        {
            string Words(ProcessResult r) => Regex.Replace(r.StdOut + r.StdErr, @"^sharpyc: compiled via server.*\n|\d+(\.\d+)?ms", "", RegexOptions.Multiline);
            var fresh = Exec(_ws.PathFor("app"), command, "main.spy", "--verbose");
            var served = Exec(_ws.PathFor("app"), command, "main.spy", "--verbose", $"--server={_pipe}");

            fresh.StdOut.Should().Contain("[INFO]", "control");
            fresh.StdErr.Should().Contain("[import-resolution]", "control");
            served.StdErr.Should().Contain("compiled via server");
            Words(served).Should().Be(Words(fresh));
        });
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    void WithServer(Action body, string directory = "")
    {
        using var server = StartServer(_pipe, directory);
        try
        {
            WaitUntilListening(_pipe, server);
            body();
        }
        finally
        {
            TryShutdown(_pipe);
            StopServer(server);
        }
    }

    CompileServerResponse Send(CompileServerRequest request)
    {
        CompileServerClient.TrySend(_pipe, request, out var response, out var reason).Should().BeTrue(reason);
        return response!;
    }

    /// <summary>Answers a ping with <paramref name="buildId"/> and hangs up on anything else; returns the commands it got.</summary>
    List<string> FakeServer(string? buildId, out ProcessResult result, string command)
    {
        var received = new List<string>();
        using var pipe = new NamedPipeServerStream(_pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var serving = Task.Run(() =>
        {
            pipe.WaitForConnection();
            var reader = new StreamReader(pipe);
            var writer = new StreamWriter(pipe) { AutoFlush = true };
            while (reader.ReadLine() is { } line)
            {
                var request = CompileServerProtocol.Deserialize<CompileServerRequest>(line)!;
                received.Add(request.Command);
                if (request.Command != CompileServerProtocol.CommandPing)
                    break;
                writer.WriteLine(CompileServerProtocol.Serialize(new CompileServerResponse { BuildId = buildId }));
            }

            pipe.Disconnect();
        });

        var input = command == "project" ? "app.spyproj" : "main.spy";
        result = Exec(_ws.PathFor("app"), command, input, $"--server={_pipe}");
        serving.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue("the client must have connected");
        return received;
    }

    void BuildLibrary(string path, string source)
    {
        var file = _ws.WriteFile("libsrc/tablegreeter.spy", source);
        var built = Exec(_ws.Root, "compile", file, "-t", "library", "-o", path, "--no-deps");
        built.ExitCode.Should().Be(0, built.StdOut + built.StdErr);
    }

    string[] Assemblies() => Directory.Exists(_ws.PathFor("app/bin"))
        ? Directory.GetFiles(_ws.PathFor("app/bin"), "Probe.exe", SearchOption.AllDirectories)
        : Array.Empty<string>();

    /// <summary>
    /// Runs the command from a clean tree and describes all it did. Left out: durations, the route's own
    /// line, and the bytes of the assembly and of the incremental cache, which notes the assembly's hash:
    /// they differ between two fresh processes too (the .pdb and the generated C# do not).
    /// </summary>
    (int ExitCode, string Text) Observe(string directory, string[] args)
    {
        foreach (var output in new[] { "app/bin", "app/obj", "app/cs", "cs" })
        {
            if (Directory.Exists(_ws.PathFor(output)))
                Directory.Delete(_ws.PathFor(output), recursive: true);
        }

        var result = Exec(_ws.PathFor(directory), args);
        var text = new StringBuilder($"exit {result.ExitCode}\n[out]\n{result.StdOut}\n[err]\n");
        text.Append(Regex.Replace(result.StdErr, @"^sharpyc: compiled via server.*\n", "", RegexOptions.Multiline));
        var normal = Regex.Replace(text.ToString(), @"\d+(\.\d+)?( ?ms|%| ?[KMG]?B\b)", "#");
        var files = Directory.GetFiles(_ws.Root, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => Path.GetFileName(f) is "Probe.exe" or ".sharpy-cache"
                ? Path.GetRelativePath(_ws.Root, f)
                : $"{Path.GetRelativePath(_ws.Root, f)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))[..12]}");
        return (result.ExitCode, normal + "\n[files]\n" + string.Join("\n", files));
    }
}
