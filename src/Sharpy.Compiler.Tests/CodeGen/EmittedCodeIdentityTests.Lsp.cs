using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Serialization;
using Sharpy.Compiler.Project;
using Sharpy.Compiler.Semantic;
using Sharpy.Compiler.Services;
using Sharpy.Compiler.Shared;
using Sharpy.TestInfrastructure.Integration;
using CompilerDiagnostic = Sharpy.Compiler.Diagnostics.CompilerDiagnostic;
using CompilerNullLogger = Sharpy.Compiler.Logging.NullLogger;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace Sharpy.Compiler.Tests.CodeGen;

/// <summary>
/// The leg <c>lsp</c>: the language server's own services over a fixture, asked every question the server answers. No
/// code is emitted; what the handlers read are the facts of the analysis, which the leg records too. The server's types
/// are internal to it, so they are found and built by reflection, and a handler for a request that
/// <see cref="Questions"/> does not map fails an always-on test.
/// </summary>
public partial class EmittedCodeIdentityTests
{
    private static readonly Assembly Lsp = typeof(Sharpy.Lsp.Program).Assembly;

    /// <summary>What the questions about one open document are made from.</summary>
    private sealed record Document(DocumentUri Uri, string Text, IReadOnlyList<Position> Positions, IReadOnlyList<Diagnostic> Diagnostics)
    {
        public TextDocumentIdentifier Id => new(Uri);

        public Range Whole => new(new Position(0, 0), new Position(Text.Count(c => c == '\n') + 1, 0));

        public Range WordAt(Position position) =>
            new(position, new Position(position.Line, position.Character + Regex.Match(Text.Split('\n')[position.Line][position.Character..], @"^\w*").Length));
    }

    private static readonly FormattingOptions Formatting = new() { TabSize = 4, InsertSpaces = true };

    private static readonly Dictionary<Type, Func<Document, IEnumerable<object>>> Questions = new()
    {
        [typeof(HoverParams)] = d => d.Positions.Select(p => new HoverParams { TextDocument = d.Id, Position = p }),
        [typeof(DefinitionParams)] = d => d.Positions.Select(p => new DefinitionParams { TextDocument = d.Id, Position = p }),
        [typeof(TypeDefinitionParams)] = d => d.Positions.Select(p => new TypeDefinitionParams { TextDocument = d.Id, Position = p }),
        [typeof(ImplementationParams)] = d => d.Positions.Select(p => new ImplementationParams { TextDocument = d.Id, Position = p }),
        [typeof(DocumentHighlightParams)] = d => d.Positions.Select(p => new DocumentHighlightParams { TextDocument = d.Id, Position = p }),
        [typeof(LinkedEditingRangeParams)] = d => d.Positions.Select(p => new LinkedEditingRangeParams { TextDocument = d.Id, Position = p }),
        [typeof(SignatureHelpParams)] = d => After(d, '(').Concat(After(d, ',')).Select(p => new SignatureHelpParams { TextDocument = d.Id, Position = p }),
        [typeof(CompletionParams)] = d => After(d, '.').Concat(d.Positions.Take(2)).Select(p => new CompletionParams { TextDocument = d.Id, Position = p }),
        [typeof(ReferenceParams)] = d => d.Positions.Select(p => new ReferenceParams { TextDocument = d.Id, Position = p, Context = new ReferenceContext { IncludeDeclaration = true } }),
        [typeof(RenameParams)] = d => d.Positions.Select(p => new RenameParams { TextDocument = d.Id, Position = p, NewName = "renamed_name" }),
        [typeof(CallHierarchyPrepareParams)] = d => d.Positions.Select(p => new CallHierarchyPrepareParams { TextDocument = d.Id, Position = p }),
        [typeof(TypeHierarchyPrepareParams)] = d => d.Positions.Select(p => new TypeHierarchyPrepareParams { TextDocument = d.Id, Position = p }),
        [typeof(CodeActionParams)] = d => d.Positions
            .Select(p => new CodeActionParams { TextDocument = d.Id, Range = d.WordAt(p), Context = new CodeActionContext { Diagnostics = new Container<Diagnostic>() } })
            .Concat(d.Diagnostics.Take(8).Select(x => new CodeActionParams { TextDocument = d.Id, Range = x.Range, Context = new CodeActionContext { Diagnostics = new Container<Diagnostic>(x) } })),
        [typeof(CodeLensParams)] = d => [new CodeLensParams { TextDocument = d.Id }],
        [typeof(DocumentLinkParams)] = d => [new DocumentLinkParams { TextDocument = d.Id }],
        [typeof(DocumentSymbolParams)] = d => [new DocumentSymbolParams { TextDocument = d.Id }],
        [typeof(FoldingRangeRequestParam)] = d => [new FoldingRangeRequestParam { TextDocument = d.Id }],
        [typeof(InlayHintParams)] = d => [new InlayHintParams { TextDocument = d.Id, Range = d.Whole }],
        [typeof(SelectionRangeParams)] = d => [new SelectionRangeParams { TextDocument = d.Id, Positions = new Container<Position>(d.Positions) }],
        [typeof(SemanticTokensParams)] = d => [new SemanticTokensParams { TextDocument = d.Id }],
        [typeof(SemanticTokensRangeParams)] = d => [new SemanticTokensRangeParams { TextDocument = d.Id, Range = d.Whole }],
        [typeof(WorkspaceSymbolParams)] = _ => [new WorkspaceSymbolParams { Query = "" }, new WorkspaceSymbolParams { Query = "a" }],
        [typeof(DocumentFormattingParams)] = d => [new DocumentFormattingParams { TextDocument = d.Id, Options = Formatting }],
        [typeof(DocumentRangeFormattingParams)] = d => [new DocumentRangeFormattingParams { TextDocument = d.Id, Range = d.Whole, Options = Formatting }],
        [typeof(DocumentOnTypeFormattingParams)] = d => After(d, ':').Select(p => new DocumentOnTypeFormattingParams { TextDocument = d.Id, Position = p, Character = "\n", Options = Formatting }),
    };

    /// <summary>Requests asked with an answer of another one: the answer's type, and the question made of one of its items.</summary>
    private static readonly Dictionary<Type, (Type Item, Func<object, object> Ask)> FollowUps = new()
    {
        [typeof(CallHierarchyIncomingCallsParams)] = (typeof(CallHierarchyItem), i => new CallHierarchyIncomingCallsParams { Item = (CallHierarchyItem)i }),
        [typeof(CallHierarchyOutgoingCallsParams)] = (typeof(CallHierarchyItem), i => new CallHierarchyOutgoingCallsParams { Item = (CallHierarchyItem)i }),
        [typeof(TypeHierarchySupertypesParams)] = (typeof(TypeHierarchyItem), i => new TypeHierarchySupertypesParams { Item = (TypeHierarchyItem)i }),
        [typeof(TypeHierarchySubtypesParams)] = (typeof(TypeHierarchyItem), i => new TypeHierarchySubtypesParams { Item = (TypeHierarchyItem)i }),
    };

    /// <summary>Requests the leg does not send, each with its reason.</summary>
    private static readonly Dictionary<Type, string> Unasked = new()
    {
        [typeof(CodeAction)] = "resolves an item by returning it",
        [typeof(CodeLens)] = "resolves an item by returning it",
        [typeof(CompletionItem)] = "resolves an item by returning it",
        [typeof(DocumentLink)] = "resolves an item by returning it",
        [typeof(InlayHint)] = "resolves an item by returning it",
        [typeof(SemanticTokensDeltaParams)] = "the difference to an earlier answer of SemanticTokensParams, which is asked",
        [typeof(DidOpenTextDocumentParams)] = "opens a buffer: the leg does it through the workspace, and records the publications",
        [typeof(DidChangeTextDocumentParams)] = "changes a buffer: the analysis that follows is the one asked for",
        [typeof(DidCloseTextDocumentParams)] = "closes a buffer; reads no fact",
        [typeof(DidSaveTextDocumentParams)] = "reads no fact",
        [typeof(DidChangeWatchedFilesParams)] = "starts an analysis like the one asked for",
        [typeof(DidChangeConfigurationParams)] = "changes the options of the next analysis; needs a running server",
    };

    /// <summary>
    /// Requests whose answers list the references of several symbols of one name in the order of the symbols' identity
    /// hashes, which differs from run to run. Their lists are written sorted; the order of one symbol's references is
    /// recorded in the store <c>SemanticInfo._symbolReferences</c>.
    /// </summary>
    private static readonly HashSet<Type> Unordered =
        [typeof(ReferenceParams), typeof(DocumentHighlightParams), typeof(RenameParams), typeof(CallHierarchyIncomingCallsParams)];

    private static JToken Sorted(JToken token) => token switch
    {
        JArray array => new JArray(array.Select(Sorted).OrderBy(t => t.ToString(Newtonsoft.Json.Formatting.None), StringComparer.Ordinal)),
        JObject any => new JObject(any.Properties().Select(p => new JProperty(p.Name, Sorted(p.Value)))),
        _ => token,
    };

    private static IEnumerable<(Type Handler, Type Request, MethodInfo Handle)> Handlers() =>
        from type in Lsp.GetTypes()
        where !type.IsAbstract
        from contract in type.GetInterfaces()
        where contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
        orderby type.Name, contract.GetGenericArguments()[0].Name
        select (type, contract.GetGenericArguments()[0], contract.GetMethod("Handle")!);

    /// <summary>Positions behind the first few occurrences of a character that stand in no comment line.</summary>
    private static IEnumerable<Position> After(Document document, char mark) =>
        document.Text.Split('\n').SelectMany((l, n) => l.TrimStart().StartsWith('#') ? []
            : l.Select((c, i) => (c, i)).Where(c => c.c == mark).Select(c => new Position(n, c.i + 1))).Take(4);

    /// <summary>At most a dozen names, spread evenly over the text, or all of them.</summary>
    private static List<Position> NamesIn(string text, bool all = false)
    {
        var names = text.Split('\n').SelectMany((l, n) => l.TrimStart().StartsWith('#') ? []
            : Regex.Matches(l, @"(?<![\w""'])[A-Za-z_]\w*").Select(m => new Position(n, m.Index))).ToList();
        var step = all ? 1 : Math.Max(1, (names.Count + 11) / 12);
        return names.Where((_, i) => i % step == step / 2).ToList();
    }

    /// <summary>The services of one server, one of each kind, as its container holds them.</summary>
    private sealed class LspServices(CompilerApi api)
    {
        private readonly Dictionary<Type, object> _made = new() { [typeof(CompilerApi)] = api };

        public object Get(string name) => Get(Lsp.GetTypes().Single(t => t.Name == name));

        public object Get(Type type)
        {
            if (_made.TryGetValue(type, out var made))
                return made;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ILogger<>))
                return _made[type] = Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(type.GetGenericArguments()))!;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                var element = type.GetGenericArguments()[0];
                var all = Lsp.GetTypes().Where(t => !t.IsAbstract && element.IsAssignableFrom(t)).OrderBy(t => t.Name, StringComparer.Ordinal).Select(Get).ToArray();
                var array = Array.CreateInstance(element, all.Length);
                all.CopyTo(array, 0);
                return _made[type] = array;
            }

            var constructor = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).MaxBy(c => c.GetParameters().Length)
                ?? throw new InvalidOperationException($"no way to build a {type}");
            var service = constructor.Invoke(constructor.GetParameters().Select(p => Get(p.ParameterType)).ToArray());
            // The library reads the legend from the options it registered the handler with.
            if (service is IRegistration<SemanticTokensRegistrationOptions, SemanticTokensCapability> tokens)
                tokens.GetRegistrationOptions(new SemanticTokensCapability(), new ClientCapabilities());
            return _made[type] = service;
        }
    }

    private static object? Call(object target, string method, params object?[] arguments)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var type = target as Type ?? target.GetType();
        var found = type.GetMethods(all).Single(m => m.Name == method && m.GetParameters().Length == arguments.Length);
        return Awaited(found.Invoke(target is Type ? null : target, arguments));
    }

    private static object? Awaited(object? value)
    {
        if (value is not Task task)
            return value;
        task.GetAwaiter().GetResult();
        return task.GetType().GetProperty("Result")?.GetValue(task);
    }

    /// <summary>
    /// Programs of <c>ReportProbes/</c> that hold an answer of the server which no fixture's dozen names ask for: a cursor
    /// on the name of a declaration that nothing reads, and what is published with the report of an absent member. The
    /// server is asked at every name of them.
    /// </summary>
    private static readonly string[] AskedProbes = ["r957_declared_and_never_named", "r1034_names_after_a_member_that_is_absent"];

    private static IEnumerable<Input> LspInputs(IReadOnlyList<TestFixtureInfo> fixtures) => fixtures
        .Where(f => f.IsMultiFile || ProgramVariants.Fnv(f.TestName) % 4 == 0)
        .Concat(AskedProbes.Select(p => new TestFixtureInfo { TestName = p, SpyFilePath = Path.Combine(WrongProbeDirectory, p + ".spy") }))
        .Select(f =>
        {
            var asked = Configuration.Default with { Features = f.Features };
            return (f.IsMultiFile
                ? FixtureInput("lsp", f, asked, (_, ws) => AskAboutProject(f, ws), "lsp: directory fixtures")
                : FixtureInput("lsp", f, asked, (_, ws) => AskAboutFile(f, ws), "lsp: single-file fixtures"))
                with
            { MustEmit = false, MayFail = true };
        });

    private static Outcome AskAboutFile(TestFixtureInfo fixture, Workspace workspace)
    {
        var path = Path.Combine(workspace.Sources, "lsp", fixture.TestName, Path.GetFileName(fixture.SpyFilePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(fixture.SpyFilePath, path);
        var asked = Ask(fixture, path, null, workspace);
        return asked with { Detail = asked.Detail! with { Text = asked.Detail.Text + OtherDoors(fixture, path, workspace) } };
    }

    /// <summary>
    /// What the entry points say that no leg goes through and that emit nothing: the two shapes of
    /// <see cref="CompilerApi"/>'s analysis that the server does not use, and the REPL's front end, which classifies its
    /// input and wraps statements in a <c>main()</c> first.
    /// </summary>
    private static string OtherDoors(TestFixtureInfo fixture, string path, Workspace workspace)
    {
        var source = File.ReadAllText(path);
        var api = new CompilerApi(CompilerNullLogger.Instance, ReferencesOf(fixture));
        var features = FeatureFlags.None.Enable(fixture.Features);
        var text = new StringBuilder();
        Door("Analyze without a path", () => api.Analyze(source, new CompilerOptions { OutputType = "library", Features = features }).Diagnostics);
        Door("Analyze with a path", () => api.Analyze(source, path, new CompilerOptions { Features = features }).Diagnostics);
        Door("ReplSession", () =>
        {
            var probe = new ReplSession(CompilerNullLogger.Instance, features).ProbeFrontEndDiagnostics(source);
            text.Append("read as ").Append(probe.Classification).Append(", success ").Append(probe.Success).Append('\n');
            return probe.Diagnostics;
        });
        return text.ToString();

        void Door(string name, Func<IReadOnlyList<CompilerDiagnostic>> ask)
        {
            text.Append("== door ").Append(name).Append('\n');
            try
            {
                AppendDiagnostics(text, "kept", ask(), workspace.Normalize);
            }
            catch (Exception ex)
            {
                text.Append(workspace.Normalize($"threw {ex.GetType().FullName}: {ex.Message}")).Append('\n');
            }
        }
    }

    /// <summary>The directory with a project file, opened as the server's workspace.</summary>
    private static Outcome AskAboutProject(TestFixtureInfo fixture, Workspace workspace)
    {
        var copy = Path.Combine(workspace.Sources, "lsp", fixture.TestName);
        foreach (var file in SourceGlob.EnumerateSourceFiles(fixture.SpyFilePath, "*.spy", SearchOption.AllDirectories))
        {
            var target = Path.Combine(copy, Path.GetRelativePath(fixture.SpyFilePath, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        var entry = EntryOf(fixture);
        File.WriteAllText(Path.Combine(copy, "opened.spyproj"), $"""
            <Project>
              <PropertyGroup>
                <RootNamespace>Opened</RootNamespace>
                <OutputType>exe</OutputType>
                <EntryPoint>{entry}</EntryPoint>
                <Features>{string.Join(';', fixture.Features)}</Features>
              </PropertyGroup>
            </Project>
            """);
        return Ask(fixture, Path.Combine(copy, entry), copy, workspace);
    }

    private static Outcome Ask(TestFixtureInfo fixture, string path, string? projectRoot, Workspace workspace)
    {
        var text = File.ReadAllText(path);
        var references = ReferencesOf(fixture);
        var services = new LspServices(new CompilerApi(CompilerNullLogger.Instance, references));
        var open = services.Get("SharpyWorkspace");
        Call(open, "SetConfiguredFeatures", fixture.Features);
        var language = services.Get("LanguageService");
        if (projectRoot is not null)
            Call(language, "InitializeProjectAsync", projectRoot, CancellationToken.None);
        var uri = DocumentUri.FromFileSystemPath(path);
        Call(open, "OpenDocument", uri.ToString(), text, 1);

        var answers = new StringBuilder();
        void Write(string line) => answers.Append(Escaped(workspace.Normalize(line))).Append('\n');
        var analysis = (SemanticResult)Call(language, "GetAnalysisAsync", uri.ToString(), CancellationToken.None)!;
        var published = ((IEnumerable<PublishDiagnosticsParams>)Call(
            Lsp.GetTypes().Single(t => t.Name == "DiagnosticPublisher"), "BuildPublications", uri.ToString(), analysis, Call(language, "GetSourceText", uri.ToString()), null, null)!)
            .Select(p => p with { Diagnostics = new Container<Diagnostic>(InOneOrder(p.Diagnostics, d => d.Code?.String, d => (d.Range.Start.Line, d.Range.Start.Character))) }).ToList();
        answers.Append("== lsp publications\n");
        published.ForEach(p => Write(Json(p)));

        var twice = DeclaredTwice(analysis.SemanticInfo);
        var document = new Document(uri, text, NamesIn(text, all: AskedProbes.Contains(fixture.TestName, StringComparer.Ordinal)), published[0].Diagnostics.ToList());
        var items = new Dictionary<Type, List<object>>();
        var handlers = Handlers().ToList();
        foreach (var (handler, request, handle) in handlers.Where(h => Questions.ContainsKey(h.Request)))
            Answer(handler, request, handle, Questions[request](document));
        foreach (var (handler, request, handle) in handlers.Where(h => FollowUps.ContainsKey(h.Request)))
            Answer(handler, request, handle, items.GetValueOrDefault(FollowUps[request].Item, []).Take(6).Select(FollowUps[request].Ask).ToList());

        return new Outcome(analysis.Diagnostics.ToList(), new Dictionary<string, string>(), [], path)
        {
            Detail = Analyze(fixture, path, text, references, workspace, answers.ToString()),
        };

        void Answer(Type handler, Type request, MethodInfo handle, IEnumerable<object> questions)
        {
            answers.Append("== lsp ").Append(request.Name).Append('\n');
            foreach (var question in questions)
            {
                string answer;
                try
                {
                    var given = Awaited(handle.Invoke(services.Get(handler), [question, CancellationToken.None]));
                    if (given is System.Collections.IEnumerable many and (IEnumerable<CallHierarchyItem> or IEnumerable<TypeHierarchyItem>))
                    {
                        foreach (var item in many)
                            (items.TryGetValue(item.GetType(), out var known) ? known : items[item.GetType()] = []).Add(item);
                    }

                    answer = given is CompletionList completions ? CompletionsIn(completions) : Json(given);
                    if (question is CallHierarchyIncomingCallsParams { Item: var asked } && IsAmbiguous(asked))
                        answer = "<the callers of one of several functions of this name>";
                    else if (Unordered.Contains(request) && question.GetType().GetProperty("Position")?.GetValue(question) is Position p && twice.Contains(p.Line + 1))
                        answer = "<the references of one of several symbols declared here>";
                    else if (given is not null && Unordered.Contains(request))
                        answer = Sorted(JToken.Parse(answer)).ToString(Newtonsoft.Json.Formatting.None);
                }
                catch (Exception ex)
                {
                    var thrown = (ex as TargetInvocationException)?.InnerException ?? ex;
                    answer = $"threw {thrown.GetType().FullName}: {thrown.Message}";
                }

                Write($"{Where(question)} = {answer}");
            }
        }
    }

    /// <summary>
    /// The lines where several symbols of one name are declared at one position, such as a type alias in a struct. For a
    /// question asked there the server takes the first of them by identity hash (<c>FindSymbolByDeclaration</c>), so the
    /// references it answers with are those of another one in another run.
    /// </summary>
    private static HashSet<int> DeclaredTwice(SemanticInfo? info) => info is null ? [] :
        ((System.Collections.IDictionary)typeof(SemanticInfo).GetField("_symbolReferences", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(info)!)
            .Keys.Cast<Symbol>().Where(s => s.DeclarationLine is not null)
            .GroupBy(s => (s.Name, s.DeclarationLine, s.DeclarationColumn)).Where(g => g.Skip(1).Any()).Select(g => g.Key.DeclarationLine!.Value).ToHashSet();

    private static string Where(object question) =>
        question.GetType().GetProperty("Position")?.GetValue(question) is Position p ? $"{p.Line + 1}:{p.Character + 1}"
            : question is CodeActionParams { Range: var r } action ? $"{r} {string.Join(',', action.Context.Diagnostics.Select(d => d.Code?.String))}"
            : question is WorkspaceSymbolParams { Query: var query } ? $"'{query}'"
            : FollowUps.ContainsKey(question.GetType()) ? Json(question) : "all";

    private static string Json(object? value) => value is null ? "null" : ResultId.Replace(LspSerializer.Instance.SerializeObject(value), "");

    /// <summary>The library numbers every answer about tokens with a new GUID.</summary>
    private static readonly Regex ResultId = new("\"resultId\":\"[^\"]*\",?", RegexOptions.Compiled);

    /// <summary>
    /// Whether the item's file defines several functions of its name. The server then answers with the callers of the one
    /// whose symbol has the first identity hash (<c>FindReferencesBySymbolIdentity</c>), another in every run.
    /// </summary>
    private static bool IsAmbiguous(CallHierarchyItem item) =>
        File.Exists(item.Uri.GetFileSystemPath()) && Regex.Count(File.ReadAllText(item.Uri.GetFileSystemPath()), $@"\bdef {Regex.Escape(item.Name)}\b") > 1;

    /// <summary>A completion list repeats every builtin at every position: name and kind, and a digest of the rest.</summary>
    private static string CompletionsIn(CompletionList list) =>
        string.Join(' ', list.Select(i => $"{i.Label}:{i.Kind}#{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Json(i))))[..6]}"));

    /// <summary>The analysis the server runs, with its facts: the same project, through the same entry point.</summary>
    private static Detail Analyze(TestFixtureInfo fixture, string path, string text, string[] references, Workspace workspace, string answers)
    {
        var options = CompilerOptionsFactory.ForLibraryAnalysis();
        options.References = references;
        options.Features = FeatureFlags.None.Enable(fixture.Features);
        var config = SyntheticProject.BuildConfig(text, path, options, CompilerNullLogger.Instance, preserveTrivia: true, nullifyEntryFilePath: true);
        var log = new PipelineLogger();
        var compiler = log.Compiler = new ProjectCompiler(log, workspace.NewRegistry(references), ProjectOptionsMerge.Merge(options, incremental: false));
        var result = compiler.AnalyzeProject(config, CancellationToken.None);
        var detail = DetailOf(result.ProjectModel, null, result.Diagnostics, log, config.ProjectDirectory, workspace);
        return detail with { Text = detail.Text + answers.Replace(workspace.Normalize(config.ProjectDirectory), "<DIR>", StringComparison.Ordinal) };
    }
}
