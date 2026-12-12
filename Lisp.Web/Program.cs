using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Lisp;

[assembly: InternalsVisibleTo("Lisp.Tests")]

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<LispSessionStore>();
builder.Services.AddSingleton<LibraryCatalog>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapLanguageToolEndpoints();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "healthy",
    utc = DateTime.UtcNow
})).WithName("GetHealth").WithSummary("Report whether the web server is available");

app.MapPost("/api/session", (ResetRequest request, LispSessionStore store) =>
{
    var (sessionId, _) = store.GetOrCreate(request.SessionId);
    return Results.Ok(new { sessionId });
}).WithName("EnsureSession").WithSummary("Find or create an interpreter session");

app.MapPost("/api/session/status", (ResetRequest request, LispSessionStore store) =>
{
    if (!store.TryGet(request.SessionId, out var session))
        return Results.Ok(new { valid = false, state = "expired" });
    var state = session.GetDebugState();
    return Results.Ok(new { valid = true, state = state.State });
}).WithName("GetSessionStatus").WithSummary("Report whether a browser session is still active");

app.MapPost("/api/eval", async (EvalRequest request, LispSessionStore store, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Code))
        return Results.BadRequest(new { error = "code is required" });
    if (request.OperationId is not null && !Guid.TryParseExact(request.OperationId, "N", out _))
        return Results.BadRequest(new { error = "operationId must be a 32-character GUID" });

    string sessionId;
    LispSession session;
    if (request.OperationId is not null)
    {
        if (string.IsNullOrEmpty(request.SessionId) || !store.TryGet(request.SessionId, out session!))
            return Results.NotFound(new { error = "session not found" });
        sessionId = request.SessionId;
    }
    else
    {
        (sessionId, session) = store.GetOrCreate(request.SessionId);
    }
    var evalResult = await session.EvalAsync(request.Code, request.IsFile, cancellationToken, request.FileName, request.OperationId);
    return Results.Ok(new EvalResponse(sessionId, evalResult.Result, evalResult.Output, evalResult.Error, evalResult.Pause, evalResult.ErrorSource, evalResult.Metrics, evalResult.Profile));
}).WithName("Evaluate").WithSummary("Evaluate Scheme code or a REPL command");

app.MapPost("/api/stop", (StopRequest request, LispSessionStore store) =>
{
    if (string.IsNullOrWhiteSpace(request.SessionId) || !Guid.TryParseExact(request.OperationId, "N", out _))
        return Results.BadRequest(new { error = "sessionId and a valid operationId are required" });
    if (!store.TryGet(request.SessionId, out var session))
        return Results.NotFound(new { error = "session not found" });
    return Results.Ok(new { requested = session.Stop(request.OperationId) });
}).WithName("StopEvaluation").WithSummary("Request cancellation of a specific evaluation");

app.MapGet("/api/docs/{name}", async (string name, CancellationToken cancellationToken) =>
{
    string[] allowed =
    [
        "index", "getting-started", "web-ui", "language-server", "language", "standard-library",
        "repl", "examples", "reference", "interop", "embedding", "architecture",
        "api-reference", "autocomplete", "autocomplete-quick-reference"
    ];
    if (!allowed.Contains(name, StringComparer.Ordinal))
        return Results.NotFound();
    var path = Path.Combine(AppContext.BaseDirectory, "docs", name + ".md");
    if (!File.Exists(path))
        return Results.Problem("Documentation file is unavailable.", statusCode: 500);
    return Results.Text(await File.ReadAllTextAsync(path, cancellationToken), "text/plain");
}).WithName("GetDocumentation").WithSummary("Read a bundled documentation guide");

app.MapPost("/api/debug", async (DebugRequest request, LispSessionStore store, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.SessionId) || string.IsNullOrWhiteSpace(request.OperationId) || string.IsNullOrWhiteSpace(request.Action))
        return Results.BadRequest(new { error = "sessionId, operationId, and action are required" });
    if (!store.TryGet(request.SessionId, out var session))
        return Results.BadRequest(new { error = "session not found" });
    var result = await session.ResumeAsync(request.OperationId, request.Action, cancellationToken, request.Argument);
    return Results.Ok(new EvalResponse(request.SessionId, result.Result, result.Output, result.Error, result.Pause, result.ErrorSource, result.Metrics));
}).WithName("ResumeDebugger").WithSummary("Resume or stop a paused evaluation");

app.MapPost("/api/debug/state", (ResetRequest request, LispSessionStore store) =>
{
    if (!store.TryGet(request.SessionId, out var session))
        return Results.Ok(new DebugState("idle", null, null, false));
    return Results.Ok(session.GetDebugState());
}).WithName("GetDebugState").WithSummary("Inspect an existing session's evaluation state");

app.MapPost("/api/reset", (ResetRequest request, LispSessionStore store) =>
{
    var sessionId = store.Reset(request.SessionId);
    return Results.Ok(new { sessionId });
}).WithName("ResetSession").WithSummary("Start a fresh interpreter session");

app.MapPost("/api/symbols", (ResetRequest request, LispSessionStore store) =>
{
    if (!store.TryGet(request.SessionId, out var session))
        return Results.NotFound(new { error = "session not found" });
    var symbols = session.GetSymbols();
    return symbols is null
        ? Results.Conflict(new { error = "session is evaluating" })
        : Results.Ok(new { symbols });
}).WithName("GetSymbols").WithSummary("List bindings in an idle session");

app.MapPost("/api/complete", (CompletionRequest request, LispSessionStore store) =>
{
    if (string.IsNullOrWhiteSpace(request.Prefix))
        return Results.BadRequest(new { error = "prefix is required" });
    if (!store.TryGet(request.SessionId, out var session))
        return Results.NotFound(new { error = "session not found" });
    
    bool hasLanguageContext = request.Uri is not null || request.Text is not null
        || request.Version is not null || request.Line is not null || request.Character is not null;
    if (!hasLanguageContext)
    {
        var completions = session.GetCompletions(request.Prefix);
        return completions is null
            ? Results.Conflict(new { error = "session is evaluating" })
            : Results.Ok(new CompletionResponse(completions));
    }

    if (string.IsNullOrWhiteSpace(request.Uri) || request.Text is null || request.Version is null
        || request.Line is null || request.Character is null)
        return Results.BadRequest(new { error = "uri, text, version, line, and character are required together" });

    var languageResult = session.GetLanguageCompletions(
        request.Uri, request.Version.Value, request.Text, request.Line.Value, request.Character.Value);
    return languageResult is null
        ? Results.Conflict(new { error = "session is evaluating" })
        : Results.Ok(new CompletionResponse(languageResult.Items, languageResult.Diagnostics));
}).WithName("GetCompletions").WithSummary("Get code completion suggestions for a prefix");

app.MapPost("/api/errors/suggest", (ErrorSuggestionRequest request, LispSessionStore store) =>
{
    if (string.IsNullOrWhiteSpace(request.ErrorMessage))
        return Results.BadRequest(new { error = "errorMessage is required" });
    if (!store.TryGet(request.SessionId, out var session))
        return Results.NotFound(new { error = "session not found" });
    
    var suggestions = session.GetErrorSuggestions(request.ErrorMessage);
    return Results.Ok(new ErrorSuggestionResponse(suggestions));
}).WithName("GetErrorSuggestions").WithSummary("Get helpful suggestions for fixing an error");

app.MapGet("/api/library", (LibraryCatalog catalog, string? category = null, string? search = null) =>
{
    var entries = catalog.Entries;
    
    // Filter by category if provided
    if (!string.IsNullOrWhiteSpace(category))
        entries = entries.Where(e => e.Category.Equals(category, StringComparison.OrdinalIgnoreCase)).ToArray();
    
    // Filter by search term if provided
    if (!string.IsNullOrWhiteSpace(search))
    {
        var searchLower = search.ToLowerInvariant();
        entries = entries.Where(e =>
            e.Name.Contains(searchLower, StringComparison.OrdinalIgnoreCase) ||
            e.Documentation.Contains(searchLower, StringComparison.OrdinalIgnoreCase)
        ).ToArray();
    }
    
    return Results.Ok(new { 
        entries,
        categories = catalog.Entries.Select(e => e.Category).Distinct(StringComparer.Ordinal).Order().ToArray(),
        total = entries.Length
    });
})
.WithName("GetLibrary").WithSummary("List and filter library entries by category or search term");

app.MapGet("/api/library/categories", (LibraryCatalog catalog) =>
{
    var categories = catalog.Entries
        .GroupBy(e => e.Category)
        .OrderBy(g => g.Key)
        .Select(g => new { name = g.Key, count = g.Count() })
        .ToArray();
    return Results.Ok(new { categories });
})
.WithName("GetLibraryCategories").WithSummary("Get available library categories with counts");

app.MapPost("/api/profile/analyze", (ProfileAnalysisRequest request) =>
{
    if (request.Profile == null)
        return Results.BadRequest(new { error = "profile is required" });
    
    var analysis = AnalyzeProfile(request.Profile);
    return Results.Ok(analysis);
})
.WithName("AnalyzeProfile").WithSummary("Analyze a function profile to find hot spots and performance insights");

app.Run();

/// <summary>Analyze a function profile to identify performance hotspots.</summary>
static ProfileAnalysis AnalyzeProfile(FunctionProfileReport profile)
{
    var hotspots = new List<ProfileHotspot>();
    var coldFunctions = new List<string>();
    var totalTime = profile.Functions.Sum(f => f.InclusiveMs);
    var functionCount = 0;
    
    // Flatten the tree to find all functions
    var allFunctions = new List<FunctionProfileSnapshot>();
    var queue = new Queue<FunctionProfileSnapshot>(profile.Functions);
    while (queue.Count > 0)
    {
        var func = queue.Dequeue();
        allFunctions.Add(func);
        functionCount++;
        foreach (var child in func.Children)
            queue.Enqueue(child);
    }
    
    // Find hotspots (functions consuming >5% of time)
    var hotspotThreshold = totalTime * 0.05;
    foreach (var func in allFunctions.OrderByDescending(f => f.InclusiveMs))
    {
        if (func.InclusiveMs >= hotspotThreshold)
        {
            var timePercentage = totalTime > 0 ? (func.InclusiveMs / totalTime) * 100 : 0;
            var avgTimeMs = func.Calls > 0 ? func.InclusiveMs / func.Calls : 0;
            hotspots.Add(new ProfileHotspot(func.Name, timePercentage, func.Calls, avgTimeMs));
        }
        else if (func.Calls > 100 && func.InclusiveMs < totalTime * 0.001)
        {
            // Cold functions: called frequently but consume little time
            coldFunctions.Add(func.Name);
        }
    }
    
    return new ProfileAnalysis(
        hotspots.OrderByDescending(h => h.TimePercentage).ToArray(),
        totalTime,
        functionCount,
        coldFunctions.Distinct().Take(10).ToArray()
    );
}

/// <summary>Request payload for evaluating a Scheme expression in a browser session.</summary>
internal sealed record EvalRequest(string? SessionId, string Code, bool IsFile = false, string? FileName = null, string? OperationId = null);
/// <summary>Request payload for resetting (or creating) a browser session.</summary>
internal sealed record ResetRequest(string? SessionId);
/// <summary>Request to cancel a specific running evaluation.</summary>
internal sealed record StopRequest(string SessionId, string OperationId);
/// <summary>Request to resume or stop a paused browser evaluation.</summary>
internal sealed record DebugRequest(string SessionId, string OperationId, string Action, string? Argument = null);
/// <summary>Request for code completion suggestions.</summary>
internal sealed record CompletionRequest(
    string? SessionId,
    string Prefix,
    string? Uri = null,
    string? Text = null,
    int? Version = null,
    int? Line = null,
    int? Character = null);
/// <summary>A single completion item with documentation and metadata.</summary>
internal sealed record CompletionItem(string Label, string Kind, string? Detail = null, string? Documentation = null, int SortIndex = 0);
/// <summary>Request for error suggestions based on an error message.</summary>
internal sealed record ErrorSuggestionRequest(string? SessionId, string ErrorMessage);
/// <summary>A single error suggestion with explanation.</summary>
internal sealed record ErrorSuggestion(string Suggestion, string Explanation, double Confidence);
/// <summary>Response payload with error suggestions.</summary>
internal sealed record ErrorSuggestionResponse(IReadOnlyList<ErrorSuggestion> Suggestions);
/// <summary>Response payload with completion suggestions.</summary>
internal sealed record CompletionResponse(CompletionItem[] Items, IReadOnlyList<LspDiagnostic>? Diagnostics = null);
/// <summary>Request to analyze a profile for hot spots and insights.</summary>
internal sealed record ProfileAnalysisRequest(FunctionProfileReport? Profile);
/// <summary>Analysis result for performance hotspots.</summary>
internal sealed record ProfileHotspot(string Name, double TimePercentage, long Calls, double AvgTimeMs);
/// <summary>Profiling analysis response.</summary>
internal sealed record ProfileAnalysis(
    ProfileHotspot[] Hotspots,
    double TotalTimeMs,
    int FunctionCount,
    string[] ColdFunctions
);
/// <summary>Response payload with the evaluation result, captured stdout, and any error.</summary>
internal sealed record EvalResponse(string SessionId, string? Result, string? Output, string? Error, DebugPause? Pause, SourceSpan? ErrorSource = null, RunMetrics? Metrics = null, FunctionProfileReport? Profile = null);
internal sealed record RunMetrics(double ElapsedMs, long ProcessAllocatedBytes);
internal sealed record DebugPause(string OperationId, string Procedure, string Expression, string? Source, string[] Locals, string[] Backtrace, long TimeoutMs);
internal sealed record SessionResult(string? Result = null, string? Output = null, string? Error = null, DebugPause? Pause = null, SourceSpan? ErrorSource = null, RunMetrics? Metrics = null, FunctionProfileReport? Profile = null);
internal sealed record DebugState(string State, DebugPause? Pause, SessionResult? Result, bool TimedOut, string? OperationId = null);

/// <summary>Immutable documentation from a fresh web-profile interpreter, independent of user sessions.</summary>
internal sealed class LibraryCatalog
{
    public LibraryEntry[] Entries { get; } = new LispSession().GetLibraryEntries();
}

/// <summary>One isolated Scheme runtime bound to a browser session, evaluated one request at a time.</summary>
internal sealed class LispSession
{
    private readonly InterpreterHost _host;
    private readonly LanguageService _languageService;
    private readonly object _gate = new();
    private readonly StringWriter _diagnostics = new();
    private readonly TimeSpan _pauseTimeout;
    private Execution? _execution;
    private (string Id, SessionResult Result, bool TimedOut)? _finished;

    private sealed class Execution(string? operationId)
    {
        public string Id { get; } = operationId ?? Guid.NewGuid().ToString("n");
        public Channel<SessionResult> Events { get; } = Channel.CreateUnbounded<SessionResult>();
        public BlockingCollection<DebuggerResumeAction> Actions { get; } = new(1);
        public CancellationTokenSource Cancellation { get; } = new();
        public bool Paused { get; set; }
        public bool TimedOut { get; set; }
        public DebugPause? Details { get; set; }
        public long PauseStartTimestamp { get; set; }
    }

    public DateTime LastUsedUtc { get; private set; } = DateTime.UtcNow;

    public LispSession() : this(TimeSpan.FromMinutes(5)) { }

    internal LispSession(TimeSpan pauseTimeout)
    {
        _pauseTimeout = pauseTimeout;
        _host = new InterpreterHost(new InterpreterHostOptions
        {
            // "core" excludes filesystem/process primitives; still not a hard sandbox since
            // the interpreter exposes .NET interop (call/call-static/new) at the language level.
            PrimitiveProfile = "core",
            InitPath = Path.Combine(AppContext.BaseDirectory, "init.ss"),
            LibraryPaths = [Path.Combine(AppContext.BaseDirectory, "lib")],
            DefaultSourceName = "<web>",
            DiagnosticOutput = _diagnostics,
            DebuggerPauseHandler = OnPause,
        });
        _languageService = new LanguageService(_host);
    }

    public async Task<SessionResult> EvalAsync(string code, bool isFile, CancellationToken cancellationToken, string? fileName = null, string? operationId = null)
    {
        Execution execution;
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
                return new SessionResult(Error: "An evaluation is already in progress.");
            _execution = execution = new Execution(operationId);
        }

        _ = Task.Run(() => Run(execution, code, isFile, fileName));
        return await execution.Events.Reader.ReadAsync(cancellationToken);
    }

    private void Run(Execution execution, string code, bool isFile, string? fileName)
    {
        SessionResult result;
        try
        {
            _host.Runtime.AddSessionHistory(isFile && !string.IsNullOrWhiteSpace(fileName)
                ? $":load {Path.GetFileName(fileName)}" : code.Trim());
            _diagnostics.GetStringBuilder().Clear();
            _host.EvalWithoutDebugger("(set! *OUTPUT* (open-output-string))", "<web-setup>");
            _diagnostics.GetStringBuilder().Clear();
            object? value = null;
            string? error = null;
            SourceSpan? errorSource = null;
            bool captureProfile = false;
            var allocationStart = GC.GetTotalAllocatedBytes();
            var timer = Stopwatch.StartNew();
            try
            {
                var command = code.Trim().Split([' ', '\t', '\r', '\n'], 2)[0].ToLowerInvariant();
                captureProfile = !isFile && command == ":profile" && code.Trim().Length > ":profile".Length;
                if (!isFile && command == ":load")
                    throw new InvalidOperationException("Use :load in the browser to choose a local file.");
                if (!isFile && command is (":quit" or ":exit"))
                    throw new InvalidOperationException("Use Reset session to end the web session.");
                if (!isFile && code.TrimStart().StartsWith(':'))
                    _host.ExecuteReplCommand(code, execution.Cancellation.Token);
                else
                    value = _host.Eval(code, execution.Cancellation.Token, "<web>");
            }
            catch (Exception ex)
            {
                error = execution.TimedOut ? "Debugger pause timed out after 5 minutes."
                    : execution.Cancellation.IsCancellationRequested ? "evaluation interrupted by user" : ex.Message;
                errorSource = GetErrorSource(ex);
            }
            timer.Stop();
            var metrics = new RunMetrics(timer.Elapsed.TotalMilliseconds, Math.Max(0, GC.GetTotalAllocatedBytes() - allocationStart));

            if (execution.TimedOut)
                error = "Debugger pause timed out after 5 minutes.";
            var diagnostics = _diagnostics.ToString();
            string? output;
            try
            {
                output = _host.EvalWithoutDebugger("(get-output-string *OUTPUT*)", "<web-setup>") as string;
            }
            finally
            {
                _host.EvalWithoutDebugger("(set! *OUTPUT* '())", "<web-setup>");
            }
            var combined = string.Concat(output, diagnostics);
            result = new SessionResult(value is null ? null : Util.Dump(value), string.IsNullOrEmpty(combined) ? null : combined, error,
                ErrorSource: errorSource, Metrics: metrics,
                Profile: captureProfile && error == null ? _host.GetFunctionProfileReport() : null);
        }
        catch (Exception ex)
        {
            result = new SessionResult(Error: ex.Message, ErrorSource: GetErrorSource(ex));
        }
        lock (_gate)
        {
            if (ReferenceEquals(_execution, execution))
                _execution = null;
            _finished = (execution.Id, result, execution.TimedOut);
            LastUsedUtc = DateTime.UtcNow;
        }
        execution.Events.Writer.TryWrite(result);
        execution.Events.Writer.TryComplete();
        execution.Actions.Dispose();
        execution.Cancellation.Dispose();
    }

    private static SourceSpan? GetErrorSource(Exception exception) => exception switch
    {
        LispException { SchemeSource: { } source } => source,
        RaiseException { SchemeSource: { } source } => source,
        _ => null
    };

    private DebuggerResumeAction OnPause(DebuggerPauseException pause)
    {
        Execution execution;
        lock (_gate)
        {
            execution = _execution ?? throw new InvalidOperationException("No active evaluation.");
            LastUsedUtc = DateTime.UtcNow;
        }
        var context = InterpreterContext.RequireCurrent();
        var details = new DebugPause(execution.Id, pause.ProcedureName ?? "<procedure>", pause.Expression.ToString() ?? "<expression>",
            pause.Source?.FormatLocation(), pause.Locals.Select(local => $"{local.Name} = {Util.Dump(local.Value)}").ToArray(),
            context.DebugBacktrace.Select(frame => $"{frame.ProcedureName} :: {frame.Expression} {frame.SourceLocation}").ToArray(),
            (long)_pauseTimeout.TotalMilliseconds);
        lock (_gate)
        {
            execution.PauseStartTimestamp = Stopwatch.GetTimestamp();
            execution.Details = details;
            execution.Paused = true;
            execution.Events.Writer.TryWrite(new SessionResult(Pause: details));
        }
        bool received;
        DebuggerResumeAction action;
        try
        {
            received = execution.Actions.TryTake(out action, (int)_pauseTimeout.TotalMilliseconds, execution.Cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            lock (_gate) execution.Paused = false;
            throw;
        }
        lock (_gate)
        {
            execution.Paused = false;
            if (!received) execution.TimedOut = true;
        }
        return received ? action : DebuggerResumeAction.Stop;
    }

    public async Task<SessionResult> ResumeAsync(string operationId, string action, CancellationToken cancellationToken, string? argument = null)
    {
        var normalized = action.ToLowerInvariant();
        var resume = normalized switch
        {
            "continue" => DebuggerResumeAction.Continue,
            "step" or "into" => DebuggerResumeAction.Step,
            "next" or "over" => DebuggerResumeAction.StepOver,
            "finish" or "out" => DebuggerResumeAction.StepOut,
            "stop" => DebuggerResumeAction.Stop,
            _ => (DebuggerResumeAction?)null
        };
        if (resume == null && normalized is not ("locals" or "backtrace" or "break" or "watch"))
            return new SessionResult(Error: "Unknown debugger action.");
        Execution execution;
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution is not { Paused: true } current || current.Id != operationId)
            {
                if (_finished is { } finished && finished.Id == operationId)
                    return finished.Result;
                return new SessionResult(Error: "Evaluation is not paused.");
            }
            execution = current;
            _host.Runtime.AddSessionHistory(":" + normalized + (string.IsNullOrWhiteSpace(argument) ? "" : " " + argument.Trim()));
            if (normalized == "break")
            {
                using var output = new StringWriter();
                try
                {
                    _host.ConfigureBreakpoints(argument?.Trim() ?? "", output);
                    return new SessionResult(Output: output.ToString());
                }
                catch (LispException ex)
                {
                    return new SessionResult(Error: ex.Message);
                }
            }
            if (normalized == "watch")
            {
                var names = (argument ?? "").Split([',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (names.Length == 0)
                    return new SessionResult(Error: "Enter one or more local variable names to watch.");
                if (names.Length > 32)
                    return new SessionResult(Error: "A maximum of 32 variable names can be watched at once.");
                var locals = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var local in execution.Details!.Locals)
                {
                    var separator = local.IndexOf(" = ", StringComparison.Ordinal);
                    if (separator > 0)
                        locals.TryAdd(local[..separator], local[(separator + 3)..]);
                }
                var output = names.Select(name => locals.TryGetValue(name, out var value)
                    ? $"{name} = {value}"
                    : $"{name} = <not in current frame>");
                return new SessionResult(Output: string.Join('\n', output));
            }
            if (normalized is "locals" or "backtrace")
            {
                var lines = normalized == "locals" ? execution.Details!.Locals : execution.Details!.Backtrace;
                return new SessionResult(Output: lines.Length == 0 ? "(none available)" : string.Join('\n', lines));
            }
            execution.Paused = false;
            while (execution.Events.Reader.TryRead(out _)) { }
            execution.Actions.Add(resume!.Value);
        }
        return await execution.Events.Reader.ReadAsync(cancellationToken);
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_execution is { } execution)
            {
                execution.Cancellation.Cancel();
            }
        }
    }

    public bool Stop(string operationId)
    {
        lock (_gate)
        {
            if (_execution is not { } execution || execution.Id != operationId)
                return false;
            execution.Cancellation.Cancel();
            return true;
        }
    }

    public DebugState GetDebugState()
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution is { Paused: true } paused)
                return new DebugState("paused", paused.Details! with
                {
                    TimeoutMs = Math.Max(0, (long)(_pauseTimeout - Stopwatch.GetElapsedTime(paused.PauseStartTimestamp)).TotalMilliseconds)
                }, null, false);
            return _execution is { } running
                ? new DebugState("running", null, null, false, running.Id)
                : new DebugState("idle", null, _finished?.Result, _finished?.TimedOut ?? false);
        }
    }

    public string[]? GetSymbols()
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
                return null;
            return _host.Program.InitEnv.table.Keys
                .Select(symbol => symbol.ToString()!)
                .Where(name => !string.IsNullOrEmpty(name))
                .OrderBy(name => name, StringComparer.Ordinal)
                .Take(4096)
                .ToArray();
        }
    }

    public IReadOnlyList<LspDiagnostic>? UpdateLanguageDocument(string uri, int version, string text)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
                return null;

            _languageService.Change(uri, version, text);
            return _languageService.GetDiagnostics(uri);
        }
    }

    public bool CloseLanguageDocument(string uri)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
                return false;

            _languageService.Close(uri);
            return true;
        }
    }

    public LanguageCompletionResult? GetLanguageCompletions(
        string uri, int version, string text, int line, int character)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
                return null;

            _languageService.Change(uri, version, text);
            var items = _languageService.Complete(uri, line, character)
                .Select((item, index) => new CompletionItem(
                    item.Label,
                    item.Kind switch { 3 => "Function", 14 => "Keyword", _ => "Variable" },
                    item.Detail,
                    item.Documentation,
                    index))
                .ToArray();
            return new LanguageCompletionResult(items, _languageService.GetDiagnostics(uri));
        }
    }

    public bool TryGetLanguageHover(string uri, int line, int character, out LspHover? hover)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
            {
                hover = null;
                return false;
            }

            hover = _languageService.Hover(uri, line, character);
            return true;
        }
    }

    public bool TryFindLanguageDefinition(string uri, int line, int character, out LspLocation? definition)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
            {
                definition = null;
                return false;
            }

            definition = _languageService.FindDefinition(uri, line, character);
            return true;
        }
    }

    /// <summary>Get code completion suggestions for a given prefix.</summary>
    public CompletionItem[]? GetCompletions(string prefix)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            if (_execution != null)
                return null; // Don't offer completions during evaluation
            
            var items = new List<CompletionItem>();
            var env = _host.Program.InitEnv;
            var prefixLower = prefix.ToLowerInvariant();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            
            // Walk the environment chain, collecting all matching symbols
            var visited = new HashSet<Env>(ReferenceEqualityComparer.Instance);
            while (env != null && visited.Add(env))
            {
                foreach (var (sym, value) in env.table)
                {
                    var name = sym.ToString()!;
                    if (string.IsNullOrEmpty(name))
                        continue;
                    
                    // Check if name matches prefix (case-insensitive)
                    if (!name.StartsWith(prefixLower, StringComparison.OrdinalIgnoreCase))
                        continue;
                    
                    // Skip duplicates
                    if (!seen.Add(name))
                        continue;
                    
                    var (kind, detail) = GetCompletionKind(name, value);
                    var doc = GetCompletionDocumentation(name, value);
                    items.Add(new CompletionItem(name, kind, detail, doc, seen.Count));
                }
                
                // Move to parent environment
                env = env is LocalEnvironment le 
                    ? typeof(LocalEnvironment).GetField("env", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(le) as Env
                    : null;
            }
            
            // Sort: exact matches first, then by length, then alphabetically
            var sorted = items
                .OrderByDescending(x => x.Label == prefix ? 1 : 0)  // Exact matches first
                .ThenBy(x => x.Label.Length)
                .ThenBy(x => x.Label, StringComparer.Ordinal)
                .Take(50)
                .ToArray();
            
            return sorted.Length == 0 ? null : sorted;
        }
    }

    private static (string kind, string? detail) GetCompletionKind(string name, object value)
    {
        // Check if this is a macro in the current context
        var context = InterpreterContext.Current;
        if (context?.Macros.TryGetValue(Symbol.Create(name), out _) ?? false)
            return ("Keyword", null);
        
        return value switch
        {
            VmClosure vc => ("Function", $"({name} ...)"),
            Closure c => ("Function", c.arity switch
            {
                < 0 => $"({name} . args)",
                0 => $"({name})",
                1 => $"({name} x)",
                2 => $"({name} x y)",
                3 => $"({name} x y z)",
                _ => $"({name} {string.Join(" ", Enumerable.Range(1, c.arity).Select(i => $"arg{i}"))})",
            }),
            _ => ("Variable", null)
        };
    }

    /// <summary>Get helpful suggestions for fixing an error.</summary>
    public IReadOnlyList<ErrorSuggestion> GetErrorSuggestions(string errorMessage)
    {
        lock (_gate)
        {
            LastUsedUtc = DateTime.UtcNow;
            var suggestions = new List<ErrorSuggestion>();
            
            var unbound = System.Text.RegularExpressions.Regex.Match(errorMessage, @"\bunbound variable\s+([^\s()]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (unbound.Success || errorMessage.Contains("undefined", StringComparison.OrdinalIgnoreCase))
            {
                var match = unbound.Success ? unbound : System.Text.RegularExpressions.Regex.Match(errorMessage, @"'([^'\s]+)'");
                if (match.Success)
                {
                    var undefinedName = match.Groups[1].Value;
                    var closeSuggestions = GetCloseMatches(undefinedName, 3);
                    
                    foreach (var (name, similarity) in closeSuggestions)
                    {
                        suggestions.Add(new ErrorSuggestion(
                            $"Did you mean '{name}'?",
                            $"The name '{name}' is defined in the current environment and may be what you intended.",
                            similarity
                        ));
                    }
                }
                suggestions.Add(new ErrorSuggestion(
                    "Check the name and its scope",
                    "Define the name before using it, and check its spelling and whether it is visible here.",
                    0.7
                ));
            }
            
            if (errorMessage.Contains("arity", StringComparison.OrdinalIgnoreCase)
                || (errorMessage.Contains("expected", StringComparison.OrdinalIgnoreCase)
                    && errorMessage.Contains("argument", StringComparison.OrdinalIgnoreCase)
                    && errorMessage.Contains("got", StringComparison.OrdinalIgnoreCase)))
            {
                suggestions.Add(new ErrorSuggestion(
                    "Check the number of arguments",
                    "Compare the call with the expected argument count. Use :doc followed by a procedure name for documentation.",
                    0.9
                ));
            }
            
            // Type mismatch detection
            if (errorMessage.Contains("type", StringComparison.OrdinalIgnoreCase))
            {
                suggestions.Add(new ErrorSuggestion(
                    "Verify argument types",
                    "This error often occurs when passing the wrong type of value. Check the documentation for expected types.",
                    0.8
                ));
            }
            
            // Unclosed parenthesis/bracket
            if (errorMessage.Contains("unexpected end", StringComparison.OrdinalIgnoreCase) ||
                errorMessage.Contains("eof", StringComparison.OrdinalIgnoreCase))
            {
                suggestions.Add(new ErrorSuggestion(
                    "Check for unclosed parentheses",
                    "Make sure all opening parentheses and brackets have matching closing ones.",
                    0.95
                ));
            }
            
            // Generic suggestion if no specific ones apply
            if (suggestions.Count == 0)
            {
                suggestions.Add(new ErrorSuggestion(
                    "Review the syntax",
                    "Check your code syntax and ensure all names are defined and properly spelled.",
                    0.5
                ));
            }
            
            return suggestions.OrderByDescending(s => s.Confidence).ToList();
        }
    }
    
    /// <summary>Find similar symbol names in the environment using string similarity.</summary>
    private List<(string Name, double Similarity)> GetCloseMatches(string name, int maxMatches)
    {
        var matches = new List<(string Name, double Similarity)>();
        var env = _host.Program.InitEnv;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<Env>(ReferenceEqualityComparer.Instance);
        
        while (env != null && visited.Add(env))
        {
            foreach (var (sym, _) in env.table)
            {
                var symbolName = sym.ToString();
                if (string.IsNullOrEmpty(symbolName) || !seen.Add(symbolName))
                    continue;
                
                double similarity = CalculateSimilarity(name, symbolName);
                if (similarity > 0.6)  // Only suggest if similarity is decent
                    matches.Add((symbolName, similarity));
            }
            
            env = env is LocalEnvironment le 
                ? typeof(LocalEnvironment).GetField("env", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(le) as Env
                : null;
        }
        
        return matches
            .OrderByDescending(x => x.Similarity)
            .Take(maxMatches)
            .ToList();
    }
    
    /// <summary>Calculate string similarity using Levenshtein-like approach (simple version).</summary>
    private static double CalculateSimilarity(string a, string b)
    {
        // Simple similarity: based on common prefix and edit distance
        int commonPrefix = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            if (char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i]))
                commonPrefix++;
            else
                break;
        }
        
        // If no common prefix, do a basic Levenshtein distance check
        if (commonPrefix == 0)
        {
            int distance = LevenshteinDistance(a.ToLowerInvariant(), b.ToLowerInvariant());
            int maxLength = Math.Max(a.Length, b.Length);
            return 1.0 - (double)distance / maxLength;
        }
        
        return (double)commonPrefix / Math.Max(a.Length, b.Length);
    }
    
    /// <summary>Compute Levenshtein edit distance between two strings.</summary>
    private static int LevenshteinDistance(string a, string b)
    {
        int[,] dp = new int[a.Length + 1, b.Length + 1];
        
        for (int i = 0; i <= a.Length; i++)
            dp[i, 0] = i;
        for (int j = 0; j <= b.Length; j++)
            dp[0, j] = j;
        
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                dp[i, j] = Math.Min(
                    Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1),
                    dp[i - 1, j - 1] + cost
                );
            }
        }
        
        return dp[a.Length, b.Length];
    }

    private static string? GetCompletionDocumentation(string name, object value)
    {
        // Try to get docstring from (doc name) or return type/value info
        if (value is Closure { rawBody: Pair body })
        {
            // Check if first element of body is a string (docstring)
            if (body.car is string docString && !string.IsNullOrEmpty(docString))
                return docString;
        }
        
        // For now, just provide type information
        var context = InterpreterContext.Current;
        if (context?.Macros.TryGetValue(Symbol.Create(name), out _) ?? false)
            return "Syntax macro";
        
        return value switch
        {
            VmClosure _ => "Compiled procedure",
            Closure c => $"Procedure with arity {c.arity}",
            _ => $"{value?.GetType().Name ?? "unknown"}"
        };
    }

    internal LibraryEntry[] GetLibraryEntries()
    {
        lock (_gate)
        {
        if (_execution != null)
            throw new InvalidOperationException("Cannot inspect a session during evaluation.");
        return _host.GetLibraryEntries();
        }
    }
}

/// <summary>Tracks one <see cref="LispSession"/> per browser session id and evicts idle sessions.</summary>
internal sealed class LispSessionStore
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    private readonly ConcurrentDictionary<string, LispSession> _sessions = new();
    private readonly Timer _cleanupTimer;

    public LispSessionStore()
    {
        _cleanupTimer = new Timer(_ => EvictIdleSessions(), null, IdleTimeout, IdleTimeout);
    }

    public (string SessionId, LispSession Session) GetOrCreate(string? sessionId)
    {
        if (!string.IsNullOrEmpty(sessionId) && _sessions.TryGetValue(sessionId, out var existing))
            return (sessionId, existing);

        var id = Guid.NewGuid().ToString("n");
        var session = _sessions.GetOrAdd(id, _ => new LispSession());
        return (id, session);
    }

    public string Reset(string? sessionId)
    {
        if (!string.IsNullOrEmpty(sessionId) && _sessions.TryRemove(sessionId, out var session))
            session.Stop();

        var id = Guid.NewGuid().ToString("n");
        _sessions[id] = new LispSession();
        return id;
    }

    public bool TryGet(string? sessionId, out LispSession session)
        => _sessions.TryGetValue(sessionId ?? "", out session!);

    private void EvictIdleSessions()
    {
        var cutoff = DateTime.UtcNow - IdleTimeout;
        foreach (var (id, session) in _sessions)
        {
            if (session.LastUsedUtc < cutoff && _sessions.TryRemove(id, out var removed))
                removed.Stop();
        }
    }
}
