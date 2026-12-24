using Sharpy.Compiler.Text;

namespace Sharpy.Compiler.Diagnostics;

/// <summary>
/// Severity level for compiler diagnostics.
/// Named to avoid conflict with Microsoft.CodeAnalysis.DiagnosticSeverity.
/// </summary>
public enum CompilerDiagnosticSeverity
{
    Error,
    Warning,
    Info,
    Hint
}

/// <summary>
/// Phase of compilation where the diagnostic originated.
/// </summary>
public enum CompilerPhase
{
    Lexer,
    Parser,
    NameResolution,
    ImportResolution,
    TypeChecking,
    Validation,
    CodeGeneration,
    Assembly,
    Unknown
}

/// <summary>
/// A secondary source position attached to a diagnostic — the "see also" an editor renders beside
/// the primary squiggle, published as LSP <c>relatedInformation</c>.
///
/// <para>Structured rather than folded into the message text: a collision names two declarations,
/// and a consumer that can navigate to the other one should not have to parse a line number back
/// out of prose. The prose form stays in the message for renderers and <c>.error</c> sidecars,
/// which have no channel for a second position (#1388).</para>
/// </summary>
public record DiagnosticRelatedLocation(
    string Message,
    int? Line = null,
    int? Column = null,
    string? FilePath = null,
    TextSpan? Span = null
);

/// <summary>
/// A single diagnostic message with location and severity.
/// Named CompilerDiagnostic to avoid conflict with Microsoft.CodeAnalysis.Diagnostic.
/// </summary>
public record CompilerDiagnostic(
    string Message,
    CompilerDiagnosticSeverity Severity,
    int? Line = null,
    int? Column = null,
    string? FilePath = null,
    string? Code = null,
    CompilerPhase Phase = CompilerPhase.Unknown,
    TextSpan? Span = null,
    IReadOnlyDictionary<string, string>? Data = null,
    IReadOnlyList<DiagnosticRelatedLocation>? RelatedLocations = null
)
{
    public bool IsError => Severity == CompilerDiagnosticSeverity.Error;
    public bool IsWarning => Severity == CompilerDiagnosticSeverity.Warning;
    public bool IsHint => Severity == CompilerDiagnosticSeverity.Hint;

    public override string ToString()
    {
        var prefix = Severity switch
        {
            CompilerDiagnosticSeverity.Error => "error",
            CompilerDiagnosticSeverity.Warning => "warning",
            CompilerDiagnosticSeverity.Info => "info",
            CompilerDiagnosticSeverity.Hint => "hint",
            _ => "diagnostic"
        };

        var location = Line.HasValue && Column.HasValue
            ? $"({Line},{Column})"
            : Line.HasValue
                ? $"({Line})"
                : "";

        var file = !string.IsNullOrEmpty(FilePath) ? $"{FilePath}" : "";
        var code = !string.IsNullOrEmpty(Code) ? $" {Code}:" : ":";
        var span = Span.HasValue ? $" {Span.Value}" : "";

        return $"{file}{location}: {prefix}{code} {Message}{span}";
    }
}

/// <summary>
/// Thread-safe collection of diagnostics.
/// Supports future parallel compilation scenarios.
/// </summary>
public class DiagnosticBag
{
    [ThreadStatic]
    internal static string? Site;

    private readonly List<CompilerDiagnostic> _diagnostics = new();

    // Every diagnostic Add received, provenance-stamped, before suppression, promotion, the error cap
    // and dedup: what a build reported independently of its policy (#2468).
    private readonly List<CompilerDiagnostic> _reported = new();
    private readonly object _lock = new();
    private readonly HashSet<string> _suppressedWarnings;
    private readonly bool _warningsAsErrors;
    private int _errorCount;
    private int _warningCount;
    private int? _errorCap;
    private bool _errorCapNoted;
    private int _hintCount;

    /// <summary>
    /// Tracks diagnostics that have already been added, using (Code, Line, Column, Message?, SpanStart, SpanLength, FilePath) as the key.
    /// This prevents duplicate diagnostics from being shown to the user when multiple validators
    /// catch the same issue, while still allowing distinct diagnostics that share code+line+column
    /// but differ in TextSpan (i.e., different AST nodes on the same line). FilePath is included
    /// so identical diagnostics at the same position in different files are not collapsed (#1323).
    /// </summary>
    private readonly HashSet<(string?, int?, int?, string?, int?, int?, string?)> _seenDiagnostics = new();

    /// <summary>
    /// Tracks identifiers that are root causes of errors.
    /// When an identifier is marked as a root cause (e.g., from a failed import),
    /// subsequent errors about that identifier can be suppressed to avoid cascading noise.
    /// For example, if "from nonexistent import foo" fails, we mark "foo" as a root cause
    /// so that "undefined identifier 'foo'" errors are suppressed.
    /// </summary>
    private readonly HashSet<string> _rootCauseIdentifiers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The <see cref="CompilerDiagnostic.Data"/> key under which a diagnostic's producing
    /// component (the validator or subsystem that reported it) is recorded.
    /// </summary>
    public const string ProducerDataKey = "producer";

    /// <summary>
    /// The <see cref="CompilerDiagnostic.Data"/> key under which a warning's pre-promotion
    /// severity is recorded when <c>warningsAsErrors</c> turns it into an error. Scoped
    /// suppression (<c>@suppress</c>) reads this so a warning that was promoted to an error
    /// under <c>-Werror</c> remains suppressible — mirroring C# <c>#pragma warning disable</c>
    /// under <c>/warnaserror</c>. The value is the original severity's name (always "Warning").
    /// </summary>
    public const string OriginalSeverityDataKey = "originalSeverity";

    // Ambient provenance stamped onto every diagnostic added while a scope is active
    // (see BeginPhaseScope / BeginProducerScope). These are set and cleared on the same
    // thread that drives a compilation phase or validator, so they intentionally sit
    // outside the diagnostic lock: they describe *who is currently adding*, not stored state.
    private CompilerPhase? _activePhase;
    private string? _activeProducer;

    // Ambient file identity stamped onto every path-less diagnostic added while a file scope is
    // active (see BeginFileScope). Phase-local bags (the lexer's and parser's own bags) know
    // positions but not which file they came from; the driver that owns the compilation unit does.
    // Stamping at the merge seam is what lets a renderer resolve each diagnostic's OWN file
    // instead of guessing that the buffer it was handed is the right one (#1437).
    private string? _activeFilePath;

    // Crash-context snapshot: the most recently *entered* phase/producer scope, retained
    // across scope disposal (unlike _activePhase/_activeProducer, which are restored on
    // Dispose as the stack unwinds). A last-chance ICE handler runs *outside* the phase
    // scope that threw, so it cannot read the ambient values — it reads these instead to
    // report which phase/producer the compiler had reached when it crashed.
    private CompilerPhase? _lastEnteredPhase;
    private string? _lastEnteredProducer;

    /// <summary>
    /// The most recently entered phase scope, retained across scope disposal for crash
    /// reporting. Approximates "which phase was the compiler in?" at the moment an
    /// exception escaped a phase. Null if no phase scope has been opened.
    /// </summary>
    public CompilerPhase? LastEnteredPhase => _lastEnteredPhase;

    /// <summary>
    /// The most recently entered producer (validator) scope, retained across scope disposal
    /// for crash reporting. Cleared when a bare phase scope is entered, so it is only
    /// non-null while the compiler was inside a validator. Null if none was active.
    /// </summary>
    public string? LastEnteredProducer => _lastEnteredProducer;

    public DiagnosticBag() : this(warningsAsErrors: false, suppressedWarnings: null) { }

    public DiagnosticBag(bool warningsAsErrors = false, HashSet<string>? suppressedWarnings = null)
    {
        _warningsAsErrors = warningsAsErrors;
        // Defensive copy: DiagnosticBag claims thread-safety via lock(_lock),
        // so the suppressed set must not be shared with callers.
        _suppressedWarnings = suppressedWarnings != null
            ? new HashSet<string>(suppressedWarnings, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// An empty bag that applies this bag's warning policy — the same suppressed codes and the
    /// same warnings-as-errors promotion — and dedupes by the same key. Used to project a
    /// project bag onto one file (<see cref="Model.ProjectModel.DiagnosticsForFile"/>): a
    /// compilation unit's own bag is policy-less, so its copies must pass through the project's
    /// policy before they can stand beside the project bag's (#2242).
    /// </summary>
    internal DiagnosticBag CreateEmptyWithSamePolicy() => new(_warningsAsErrors, _suppressedWarnings);

    /// <summary>
    /// Opens a phase-provenance scope. Every diagnostic added while the returned scope is
    /// alive whose <see cref="CompilerDiagnostic.Phase"/> is still <see cref="CompilerPhase.Unknown"/>
    /// is back-filled with <paramref name="phase"/>. Existing explicit phases are never overwritten.
    /// Dispose the scope (via <c>using</c>) to restore the previous ambient phase.
    /// </summary>
    public IDisposable BeginPhaseScope(CompilerPhase phase)
    {
        var previous = _activePhase;
        _activePhase = phase;
        // Advance the crash-context high-water mark. Entering a new (bare) phase clears the
        // last producer, so a crash in this phase isn't misattributed to a prior validator.
        _lastEnteredPhase = phase;
        _lastEnteredProducer = null;
        return new ScopeRestorer(this, restorePhase: true, previous, restoreProducer: false, null);
    }

    /// <summary>
    /// Opens a validator-provenance scope. Every diagnostic added while the returned scope is
    /// alive is stamped with <c>Data["producer"] = <paramref name="producerName"/></c> (unless it
    /// already carries a producer) and, if its phase is still <see cref="CompilerPhase.Unknown"/>,
    /// with <see cref="CompilerPhase.Validation"/>. Neither an existing producer nor an explicit
    /// phase is overwritten. Dispose the scope to restore the previous ambient state.
    /// </summary>
    public IDisposable BeginProducerScope(string producerName)
    {
        var previousPhase = _activePhase;
        var previousProducer = _activeProducer;
        _activeProducer = producerName;
        _activePhase = CompilerPhase.Validation;
        // Advance the crash-context high-water mark to this validator/phase.
        _lastEnteredPhase = CompilerPhase.Validation;
        _lastEnteredProducer = producerName;
        return new ScopeRestorer(this, restorePhase: true, previousPhase, restoreProducer: true, previousProducer);
    }

    /// <summary>
    /// Opens a file-identity scope. Every diagnostic added while the returned scope is alive whose
    /// <see cref="CompilerDiagnostic.FilePath"/> is null or empty is back-filled with
    /// <paramref name="filePath"/>. An existing non-empty path is never overwritten — a diagnostic
    /// that already knows which file it belongs to outranks the ambient guess.
    /// </summary>
    /// <remarks>
    /// The lexer and parser build their own bags from a token stream and therefore carry positions
    /// but no file identity. The driver that owns the compilation unit knows the path, so it opens
    /// this scope around the merge. Without it a path-less diagnostic reaches the renderer, which
    /// then either prints the <c>&lt;source&gt;</c> placeholder or — worse — re-derives line/column
    /// from the span against whatever buffer it was handed, reporting a sibling file's parse error
    /// at a plausible-but-wrong location in the entry file (#1437, the empty-name sibling of #1323).
    /// </remarks>
    public IDisposable BeginFileScope(string filePath)
    {
        var previous = _activeFilePath;
        _activeFilePath = filePath;
        return new ScopeRestorer(this, restorePhase: false, null, restoreProducer: false, null,
            restoreFilePath: true, previous);
    }

    /// <summary>
    /// Applies the ambient phase/producer provenance to a diagnostic, without clobbering any
    /// value the diagnostic already carries. Called at the single Add funnel so every code path
    /// (direct Add*, AddRange, Merge) is stamped uniformly with zero per-call-site edits.
    /// </summary>
    private CompilerDiagnostic ApplyProvenanceStamp(CompilerDiagnostic diagnostic)
    {
        var phase = _activePhase;
        var producer = _activeProducer;
        var filePath = _activeFilePath;

        if (phase is CompilerPhase activePhase && diagnostic.Phase == CompilerPhase.Unknown)
        {
            diagnostic = diagnostic with { Phase = activePhase };
        }

        if (!string.IsNullOrEmpty(filePath) && string.IsNullOrEmpty(diagnostic.FilePath))
        {
            diagnostic = diagnostic with { FilePath = filePath };
        }

        if (producer != null
            && (diagnostic.Data == null || !diagnostic.Data.ContainsKey(ProducerDataKey)))
        {
            var data = diagnostic.Data == null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string>(diagnostic.Data);
            data[ProducerDataKey] = producer;
            diagnostic = diagnostic with { Data = data };
        }

        return diagnostic;
    }

    /// <summary>
    /// Records <paramref name="original"/> under <see cref="OriginalSeverityDataKey"/> on a copy
    /// of <paramref name="diagnostic"/> (copy-on-write, mirroring <see cref="ApplyProvenanceStamp"/>).
    /// Used when a warning is promoted to an error so scoped suppression can recover its origin.
    /// </summary>
    private static CompilerDiagnostic StampOriginalSeverity(
        CompilerDiagnostic diagnostic, CompilerDiagnosticSeverity original)
    {
        var data = diagnostic.Data == null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>(diagnostic.Data);
        data[OriginalSeverityDataKey] = original.ToString();
        return diagnostic with { Data = data };
    }

    private sealed class ScopeRestorer : IDisposable
    {
        private readonly DiagnosticBag _bag;
        private readonly bool _restorePhase;
        private readonly CompilerPhase? _previousPhase;
        private readonly bool _restoreProducer;
        private readonly string? _previousProducer;
        private readonly bool _restoreFilePath;
        private readonly string? _previousFilePath;
        private bool _disposed;

        public ScopeRestorer(DiagnosticBag bag, bool restorePhase, CompilerPhase? previousPhase,
            bool restoreProducer, string? previousProducer,
            bool restoreFilePath = false, string? previousFilePath = null)
        {
            _bag = bag;
            _restorePhase = restorePhase;
            _previousPhase = previousPhase;
            _restoreProducer = restoreProducer;
            _previousProducer = previousProducer;
            _restoreFilePath = restoreFilePath;
            _previousFilePath = previousFilePath;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_restorePhase)
                _bag._activePhase = _previousPhase;
            if (_restoreProducer)
                _bag._activeProducer = _previousProducer;
            if (_restoreFilePath)
                _bag._activeFilePath = _previousFilePath;
        }
    }

    /// <summary>
    /// The most errors this bag keeps — the <c>--max-errors</c> count at the one sink every phase of
    /// a compilation reaches (#2345, R-HD). Null (the default) keeps every error. Past the cap an
    /// error is dropped and one SPY0905 "further errors suppressed" note is recorded, and a phase's
    /// own SPY0905 merged in later is not repeated. A phase's own cap (the parser's, the type
    /// checker's) still stops that phase early; this one is what makes the count one across phases:
    /// name collection, import and type resolution, type checking and validation had no cap or each
    /// their own, so <c>--max-errors 1</c> reported every SPY0202/SPY0204/SPY0300/SPY0403.
    /// </summary>
    public int? ErrorCap
    {
        get
        {
            lock (_lock)
            {
                return _errorCap;
            }
        }
        set
        {
            lock (_lock)
            {
                _errorCap = value;
            }
        }
    }

    public void Add(CompilerDiagnostic diagnostic)
    {
        // Stamp phase/producer provenance from the active scope (if any) before anything else,
        // so the value ultimately stored — and used for dedup — reflects the producing context.
        diagnostic = ApplyProvenanceStamp(diagnostic);
        if (Site is { } site)
        {
            var data = diagnostic.Data == null ? new Dictionary<string, string>() : new Dictionary<string, string>(diagnostic.Data);
            data["site"] = site;
            diagnostic = diagnostic with { Data = data };
            Site = null;
        }

        lock (_lock)
        {
            _reported.Add(diagnostic);
        }

        // Apply suppression: skip warnings/hints whose code is in the suppressed set.
        // Hints share the same suppression mechanism as warnings.
        if ((diagnostic.IsWarning || diagnostic.IsHint)
            && !string.IsNullOrEmpty(diagnostic.Code)
            && _suppressedWarnings.Contains(diagnostic.Code))
            return;

        // Apply promotion: warnings become errors when WarningsAsErrors is enabled.
        // Hints are NOT promoted — they are advisory diagnostics about behavioral
        // differences from Python/C# and remain hint-severity even under -Werror.
        // The pre-promotion severity is stamped into Data so scoped @suppress can still
        // recognize (and silence) a warning that -Werror turned into an error.
        if (diagnostic.IsWarning && _warningsAsErrors)
        {
            diagnostic = StampOriginalSeverity(diagnostic, CompilerDiagnosticSeverity.Warning)
                with
            { Severity = CompilerDiagnosticSeverity.Error };
        }

        // Deduplicate by code and location.
        // For diagnostics with codes, we use (Code, Line, Column) as the key.
        // For diagnostics without codes, we include the message to distinguish them.
        var key = GetDeduplicationKey(diagnostic);

        lock (_lock)
        {
            if (_errorCap is { } cap)
            {
                if (diagnostic.Code == DiagnosticCodes.Infrastructure.TooManyErrors)
                {
                    // One note per capped bag: a phase that stopped at its own cap brings its note.
                    if (_errorCapNoted)
                        return;
                    _errorCapNoted = true;
                }
                else if (diagnostic.IsError && _errorCount >= cap)
                {
                    if (!_errorCapNoted)
                    {
                        _errorCapNoted = true;
                        var note = new CompilerDiagnostic(
                            $"Too many errors ({cap}); further errors suppressed. Use '--max-errors' to increase the limit.",
                            CompilerDiagnosticSeverity.Warning, diagnostic.Line, diagnostic.Column,
                            FilePath: diagnostic.FilePath, Code: DiagnosticCodes.Infrastructure.TooManyErrors,
                            Phase: diagnostic.Phase);
                        _seenDiagnostics.Add(GetDeduplicationKey(note));
                        _diagnostics.Add(note);
                        _warningCount++;
                    }
                    return;
                }
            }

            if (!_seenDiagnostics.Add(key))
                return; // Skip duplicate

            _diagnostics.Add(diagnostic);

            if (diagnostic.IsError)
                _errorCount++;
            else if (diagnostic.IsWarning)
                _warningCount++;
            else if (diagnostic.IsHint)
                _hintCount++;
        }
    }

    /// <summary>
    /// Gets a unique key for deduplication purposes.
    /// Diagnostics with codes are deduplicated by (Code, Line, Column, SpanStart, SpanLength).
    /// Diagnostics without codes use the message as part of the key.
    /// Including span information prevents false deduplication when two distinct AST nodes
    /// on the same line produce the same diagnostic code.
    /// </summary>
    private static (string?, int?, int?, string?, int?, int?, string?) GetDeduplicationKey(CompilerDiagnostic diagnostic)
    {
        if (string.IsNullOrEmpty(diagnostic.Code))
        {
            return (null, diagnostic.Line, diagnostic.Column, diagnostic.Message,
                diagnostic.Span?.Start, diagnostic.Span?.Length, diagnostic.FilePath);
        }
        return (diagnostic.Code, diagnostic.Line, diagnostic.Column, null,
            diagnostic.Span?.Start, diagnostic.Span?.Length, diagnostic.FilePath);
    }

    public void AddError(string message, int? line = null, int? column = null, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Error, line, column, filePath, code, phase));
    }

    /// <summary>
    /// Adds an error that also names one or more secondary positions (see
    /// <see cref="DiagnosticRelatedLocation"/>) — for example, the first of the two declarations a
    /// name collision refuses.
    /// </summary>
    /// <remarks>
    /// Deliberately not an <c>AddError</c> overload: a second positional parameter of a nullable
    /// reference type is ambiguous with the existing <c>AddError(string, TextSpan?, ...)</c> at
    /// every call site that passes its span positionally (CS0121).
    /// </remarks>
    public void AddErrorWithRelatedLocations(string message,
        IReadOnlyList<DiagnosticRelatedLocation>? relatedLocations,
        int? line = null, int? column = null, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Error, line, column, filePath, code, phase,
            RelatedLocations: relatedLocations));
    }

    public void AddError(string message, TextSpan? span, int? line = null, int? column = null,
        string? filePath = null, string? code = null, CompilerPhase phase = CompilerPhase.Unknown,
        IReadOnlyDictionary<string, string>? data = null)
    {
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Error, line, column, filePath, code, phase, span, data));
    }

    public void AddError(string message, ILocatable locatable, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Error, locatable.StartLine, locatable.StartColumn,
            Span: locatable.Span, FilePath: filePath, Code: code, Phase: phase));
    }

    public void AddWarning(string message, int? line = null, int? column = null, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        if (!string.IsNullOrEmpty(code) && _suppressedWarnings.Contains(code))
            return;
        // Emit at Warning severity; Add() centralizes the -Werror promotion and stamps the
        // original severity so scoped @suppress can still silence a promoted warning.
        var severity = CompilerDiagnosticSeverity.Warning;
        Add(new CompilerDiagnostic(message, severity, line, column, filePath, code, phase));
    }

    public void AddWarning(string message, TextSpan? span, int? line = null, int? column = null,
        string? filePath = null, string? code = null, CompilerPhase phase = CompilerPhase.Unknown,
        IReadOnlyDictionary<string, string>? data = null)
    {
        if (!string.IsNullOrEmpty(code) && _suppressedWarnings.Contains(code))
            return;
        // Emit at Warning severity; Add() centralizes the -Werror promotion and stamps the
        // original severity so scoped @suppress can still silence a promoted warning.
        var severity = CompilerDiagnosticSeverity.Warning;
        Add(new CompilerDiagnostic(message, severity, line, column, filePath, code, phase, span, data));
    }

    public void AddWarning(string message, ILocatable locatable, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        if (!string.IsNullOrEmpty(code) && _suppressedWarnings.Contains(code))
            return;
        // Emit at Warning severity; Add() centralizes the -Werror promotion and stamps the
        // original severity so scoped @suppress can still silence a promoted warning.
        var severity = CompilerDiagnosticSeverity.Warning;
        Add(new CompilerDiagnostic(message, severity, locatable.StartLine, locatable.StartColumn,
            Span: locatable.Span, FilePath: filePath, Code: code, Phase: phase));
    }

    public void AddInfo(string message, int? line = null, int? column = null, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Info, line, column, filePath, code, phase));
    }

    /// <summary>
    /// Adds a hint-severity diagnostic. Hints are advisory notes about behavioral
    /// differences from Python/C# (e.g., string indexing, struct value semantics).
    /// Hints share the same suppression mechanism as warnings (via the suppressed-warning
    /// set) but are NOT promoted to errors when WarningsAsErrors is enabled.
    /// </summary>
    public void AddHint(string message, int? line = null, int? column = null, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        if (!string.IsNullOrEmpty(code) && _suppressedWarnings.Contains(code))
            return;
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Hint, line, column, filePath, code, phase));
    }

    /// <summary>
    /// Adds a hint-severity diagnostic with an associated text span and optional data dictionary.
    /// </summary>
    public void AddHint(string message, TextSpan? span, int? line = null, int? column = null,
        string? filePath = null, string? code = null, CompilerPhase phase = CompilerPhase.Unknown,
        IReadOnlyDictionary<string, string>? data = null)
    {
        if (!string.IsNullOrEmpty(code) && _suppressedWarnings.Contains(code))
            return;
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Hint, line, column, filePath, code, phase, span, data));
    }

    /// <summary>
    /// Adds a hint-severity diagnostic anchored to an <see cref="ILocatable"/> AST node.
    /// </summary>
    public void AddHint(string message, ILocatable locatable, string? filePath = null,
        string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        if (!string.IsNullOrEmpty(code) && _suppressedWarnings.Contains(code))
            return;
        Add(new CompilerDiagnostic(message, CompilerDiagnosticSeverity.Hint, locatable.StartLine, locatable.StartColumn,
            Span: locatable.Span, FilePath: filePath, Code: code, Phase: phase));
    }

    public void AddRange(IEnumerable<CompilerDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            Add(diagnostic);
        }
    }

    /// <summary>
    /// Merge diagnostics from another bag (useful for aggregating from sub-validators).
    /// Also transfers root cause identifiers from the other bag.
    /// </summary>
    public void Merge(DiagnosticBag other)
    {
        AddRange(other.GetAll());
        // Transfer root cause identifiers
        foreach (var identifier in other.GetRootCauses())
        {
            MarkAsRootCause(identifier);
        }
    }

    /// <summary>
    /// Every diagnostic this bag was handed, in order, as reported: after the provenance stamp and
    /// before this bag's suppression, warnings-as-errors promotion, error cap and dedup. Replayed
    /// through a bag with another policy it yields what that policy makes of the same report, so the
    /// whole-build up-to-date record stores it (#2468). A merged bag is itself policy-free, and
    /// <see cref="Merge"/> goes through <see cref="Add"/>, so a project bag's list is the full report.
    /// </summary>
    internal IReadOnlyList<CompilerDiagnostic> Reported
    {
        get
        {
            lock (_lock)
            {
                return _reported.ToList();
            }
        }
    }

    public bool HasErrors
    {
        get
        {
            lock (_lock)
            {
                return _errorCount > 0;
            }
        }
    }

    public int ErrorCount
    {
        get
        {
            lock (_lock)
            {
                return _errorCount;
            }
        }
    }

    public int WarningCount
    {
        get
        {
            lock (_lock)
            {
                return _warningCount;
            }
        }
    }

    public int HintCount
    {
        get
        {
            lock (_lock)
            {
                return _hintCount;
            }
        }
    }

    public IReadOnlyList<CompilerDiagnostic> GetAll()
    {
        lock (_lock)
        {
            return _diagnostics.ToList();
        }
    }

    public IReadOnlyList<CompilerDiagnostic> GetErrors()
    {
        lock (_lock)
        {
            return _diagnostics.Where(d => d.IsError).ToList();
        }
    }

    public IReadOnlyList<CompilerDiagnostic> GetWarnings()
    {
        lock (_lock)
        {
            return _diagnostics.Where(d => d.Severity == CompilerDiagnosticSeverity.Warning).ToList();
        }
    }

    public IReadOnlyList<CompilerDiagnostic> GetHints()
    {
        lock (_lock)
        {
            return _diagnostics.Where(d => d.Severity == CompilerDiagnosticSeverity.Hint).ToList();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _diagnostics.Clear();
            _reported.Clear();
            _seenDiagnostics.Clear();
            _rootCauseIdentifiers.Clear();
            _errorCount = 0;
            _warningCount = 0;
            _hintCount = 0;
        }
    }

    /// <summary>
    /// Removes every diagnostic for which <paramref name="predicate"/> returns true, keeping the
    /// severity counts and dedup key set consistent. Returns the number removed. Used by scoped
    /// <c>@suppress</c> to drop suppressed diagnostics after all phases have reported (the bag has
    /// no other mutation-after-add path, so this is the single filtering entry point).
    /// </summary>
    public int RemoveWhere(Func<CompilerDiagnostic, bool> predicate)
    {
        lock (_lock)
        {
            var removed = 0;
            for (var i = _diagnostics.Count - 1; i >= 0; i--)
            {
                var diagnostic = _diagnostics[i];
                if (!predicate(diagnostic))
                    continue;

                _diagnostics.RemoveAt(i);
                _seenDiagnostics.Remove(GetDeduplicationKey(diagnostic));
                if (diagnostic.IsError)
                    _errorCount--;
                else if (diagnostic.IsWarning)
                    _warningCount--;
                else if (diagnostic.IsHint)
                    _hintCount--;
                removed++;
            }

            // What the source itself silences (scoped @suppress) was never reported, under any policy.
            _reported.RemoveAll(diagnostic => predicate(diagnostic));

            return removed;
        }
    }

    /// <summary>
    /// Adds an error and marks the given identifier as a root cause.
    /// Subsequent errors related to this identifier can be suppressed using <see cref="IsRootCause"/>.
    /// Use this for errors like "module not found" where downstream "undefined identifier" errors
    /// are just noise caused by the original error.
    /// </summary>
    /// <param name="identifier">The identifier that failed to resolve (e.g., module name, imported symbol name)</param>
    /// <param name="message">The error message</param>
    /// <param name="line">Line number of the error</param>
    /// <param name="column">Column number of the error</param>
    /// <param name="filePath">File path where error occurred</param>
    /// <param name="code">Diagnostic code</param>
    /// <param name="phase">Compiler phase where error occurred</param>
    public void AddRootCauseError(string identifier, string message, int? line = null, int? column = null,
        string? filePath = null, string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        lock (_lock)
        {
            _rootCauseIdentifiers.Add(identifier);
        }
        AddError(message, line, column, filePath, code, phase);
    }

    /// <summary>
    /// Adds an error with text span and marks the given identifier as a root cause.
    /// </summary>
    public void AddRootCauseError(string identifier, string message, TextSpan? span, int? line = null,
        int? column = null, string? filePath = null, string? code = null, CompilerPhase phase = CompilerPhase.Unknown)
    {
        lock (_lock)
        {
            _rootCauseIdentifiers.Add(identifier);
        }
        AddError(message, span, line, column, filePath, code, phase);
    }

    /// <summary>
    /// Checks whether the given identifier is a known root cause of errors.
    /// When true, callers may choose to suppress downstream errors about this identifier
    /// since the user has already been informed of the root cause.
    /// </summary>
    /// <param name="identifier">The identifier to check</param>
    /// <returns>True if this identifier was marked as a root cause via <see cref="AddRootCauseError"/></returns>
    public bool IsRootCause(string identifier)
    {
        lock (_lock)
        {
            return _rootCauseIdentifiers.Contains(identifier);
        }
    }

    /// <summary>
    /// Marks an identifier as a root cause without adding an error.
    /// Use this when the error has already been reported but you want to suppress cascading errors.
    /// </summary>
    /// <param name="identifier">The identifier to mark as a root cause</param>
    public void MarkAsRootCause(string identifier)
    {
        lock (_lock)
        {
            _rootCauseIdentifiers.Add(identifier);
        }
    }

    /// <summary>
    /// Marks multiple identifiers as root causes.
    /// </summary>
    /// <param name="identifiers">The identifiers to mark as root causes</param>
    public void MarkAsRootCauses(IEnumerable<string> identifiers)
    {
        lock (_lock)
        {
            foreach (var id in identifiers)
            {
                _rootCauseIdentifiers.Add(id);
            }
        }
    }

    /// <summary>
    /// Gets all root cause identifiers. Used when merging diagnostic bags.
    /// </summary>
    internal IReadOnlyCollection<string> GetRootCauses()
    {
        lock (_lock)
        {
            return _rootCauseIdentifiers.ToList();
        }
    }

}
