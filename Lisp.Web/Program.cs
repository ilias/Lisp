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

app.MapPost("/api/session", (ResetRequest request, LispSessionStore store) =>
{
    var (sessionId, _) = store.GetOrCreate(request.SessionId);
    return Results.Ok(new { sessionId });
}).WithName("EnsureSession").WithSummary("Find or create an interpreter session");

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
    string[] allowed = ["getting-started", "language", "standard-library", "repl", "examples", "reference", "interop", "embedding", "architecture"];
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

app.MapGet("/api/library", (LibraryCatalog catalog) => Results.Ok(new { entries = catalog.Entries }))
    .WithName("GetLibrary").WithSummary("List the web profile's startup procedures, primitives, and macros");

app.Run();

/// <summary>Request payload for evaluating a Scheme expression in a browser session.</summary>
internal sealed record EvalRequest(string? SessionId, string Code, bool IsFile = false, string? FileName = null, string? OperationId = null);
/// <summary>Request payload for resetting (or creating) a browser session.</summary>
internal sealed record ResetRequest(string? SessionId);
/// <summary>Request to cancel a specific running evaluation.</summary>
internal sealed record StopRequest(string SessionId, string OperationId);
/// <summary>Request to resume or stop a paused browser evaluation.</summary>
internal sealed record DebugRequest(string SessionId, string OperationId, string Action, string? Argument = null);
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
