using System.Runtime.CompilerServices;

namespace Lisp;

public sealed record DebugFrameSnapshot(string ProcedureName, string Expression, string? SourceLocation);
public sealed record FunctionProfileSnapshot(string Name, long Calls, double InclusiveMs, FunctionProfileSnapshot[] Children);
public sealed record FunctionProfileReport(FunctionProfileSnapshot[] Functions, bool Truncated);

internal sealed class FunctionProfileNode(string name, int depth)
{
    public string Name { get; } = name;
    public int Depth { get; } = depth;
    public long Calls { get; set; }
    public long ElapsedTicks { get; set; }
    public Dictionary<string, FunctionProfileNode> Children { get; } = new(StringComparer.Ordinal);
}

internal readonly record struct FunctionProfileInvocation(
    FunctionProfileNode Node,
    FunctionProfileNode Parent,
    long StartedAt);

internal readonly record struct VmInstructionProfileSnapshot(long Executions, long ElapsedTicks);

internal readonly struct VmInstructionProfileScope : IDisposable
{
    private readonly InterpreterContext? _context;
    private readonly Chunk? _chunk;
    private readonly int _instructionIndex;
    private readonly long _startedAt;

    public VmInstructionProfileScope(InterpreterContext context, Chunk chunk, int instructionIndex)
    {
        _context = context;
        _chunk = chunk;
        _instructionIndex = instructionIndex;
        _startedAt = Stopwatch.GetTimestamp();
    }

    public void Dispose()
    {
        if (_context is not null && _chunk is not null)
            _context.RecordVmInstruction(_chunk, _instructionIndex, Stopwatch.GetTimestamp() - _startedAt);
    }
}

public enum DebuggerStepMode { Into, Over, Out }

public sealed class InterpreterContext
{
    private const int MaxFunctionProfileNodes = 512;
    private const int MaxFunctionProfileDepth = 24;
    private sealed record BreakpointCondition(string Source, Func<Env, bool> Evaluate);

    private sealed class ImportTargetScope(Env? previous) : IDisposable
    {
        public void Dispose() => _importTargetEnv = previous;
    }

    private sealed class SourceNameScope(string? previous) : IDisposable
    {
        public void Dispose() => _currentSourceName = previous;
    }

    private sealed class CancellationTokenScope(CancellationToken previous, bool hadPrevious) : IDisposable
    {
        public void Dispose()
        {
            _evaluationCancellationToken = previous;
            _hasEvaluationCancellationToken = hadPrevious;
        }
    }

    internal readonly record struct StatsReportSnapshot(
        double ElapsedMs,
        long Iterations,
        long TailCalls,
        long EnvFrames,
        long PrimCalls,
        long InterpEmits,
        long InterpExecs,
        long TreeWalkCalls,
        long AllocatedBytes,
        long? HeapBytes,
        int? Gc0,
        int? Gc1,
        int? Gc2,
        Dictionary<string, long> EmitKinds,
        Dictionary<string, long> ExecKinds,
        Dictionary<string, long> ExecSites);

    [ThreadStatic] private static InterpreterContext? _current;
    [ThreadStatic] private static string? _currentSourceName;
    [ThreadStatic] private static Env? _importTargetEnv;
    [ThreadStatic] private static CancellationToken _evaluationCancellationToken;
    [ThreadStatic] private static bool _hasEvaluationCancellationToken;

    /// <summary>
    /// Set by the Ctrl+C handler (on any thread) to request cancellation of the current evaluation.
    /// Checked on every interpreter iteration and cleared before the exception is thrown.
    /// </summary>
    public static volatile bool InterruptRequested;

    public static InterpreterContext? Current
    {
        get => _current;
        set => _current = value;
    }

    public static string? CurrentSourceName => _currentSourceName;
    public static Env? ImportTargetEnv => _importTargetEnv;
    public static CancellationToken CurrentCancellationToken =>
        _hasEvaluationCancellationToken ? _evaluationCancellationToken : CancellationToken.None;

    public static IDisposable PushSourceName(string sourceName)
    {
        var previous = _currentSourceName;
        _currentSourceName = sourceName;
        return new SourceNameScope(previous);
    }

    public static IDisposable PushImportTarget(Env env)
    {
        var previous = _importTargetEnv;
        _importTargetEnv = env;
        return new ImportTargetScope(previous);
    }

    public static IDisposable PushCancellationToken(CancellationToken cancellationToken)
    {
        var previous = _evaluationCancellationToken;
        var hadPrevious = _hasEvaluationCancellationToken;
        _evaluationCancellationToken = cancellationToken;
        _hasEvaluationCancellationToken = true;
        return new CancellationTokenScope(previous, hadPrevious);
    }

    public static InterpreterContext RequireCurrent() =>
        _current ?? throw new InvalidOperationException("No active interpreter context");

    public Program? Program { get; set; }

    public Dictionary<object, object?> Macros { get; } = [];
    public Dictionary<object, string> MacroDocComments { get; } = [];
    public Dictionary<string, Env> Modules { get; } = new(StringComparer.Ordinal);
    internal static readonly IReadOnlyDictionary<string, int> DefaultInfixOperators =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["+"] = 1, ["-"] = 1, ["*"] = 2, ["/"] = 2
        };
    internal Dictionary<string, int> InfixOperators { get; } = new(DefaultInfixOperators, StringComparer.Ordinal);
    internal int InfixOperatorRevision { get; set; }

    internal void RegisterInfixOperator(string name, int precedence)
    {
        if (!Util.IsInfixOperatorName(name))
            throw new LispException("infix operator name must be a Scheme symbol");
        if (precedence < 0 || precedence == int.MaxValue)
            throw new LispException("infix precedence must be an integer from 0 to 2147483646");
        InfixOperators[name] = precedence;
        InfixOperatorRevision++;
    }
    public Dictionary<string, Util.SourceDocument> SourceDocuments { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Symbol> Symbols { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Symbol> Gensyms { get; } = new(StringComparer.Ordinal);
    public int MacroSymbolCounter { get; set; }
    public int MacroWildcardCounter { get; set; }

    public bool LastValue { get; set; } = true;
    public bool Stats { get; set; }
    public bool Profile { get; set; }
    public bool VmInstructionProfilingEnabled { get; set; }
    private readonly FunctionProfileNode _functionProfileRoot = new("<root>", 0);
    private int _functionProfileNodes;
    private bool _functionProfileTruncated;
    private readonly ConditionalWeakTable<Chunk, Dictionary<int, VmInstructionProfileSnapshot>> _vmInstructionProfiles = new();
    public bool DebugEnabled { get; set; }
    public bool DebugSingleStep { get; set; }
    public bool DebugPaused { get; set; }
    public bool DebuggerInteractive { get; set; }
    public TextWriter? DiagnosticOutput { get; set; }
    public Func<DebuggerPauseException, DebuggerResumeAction>? DebuggerPauseHandler { get; set; }
    private bool _suppressBreakpoint;
    private DebuggerStepMode _debuggerStepMode;
    private int _debuggerStepDepth;
    private bool _debuggerCurrentIsProcedureEntry;
    private SourceSpan? _debuggerCurrentSource;
    private SourceSpan? _debuggerStepSource;
    private bool _debuggerCurrentMatchesBreakpoint;
    private bool _suppressedBreakpointUntilFrameExit;
    private int _suppressedBreakpointDepth;
    private SourceSpan? _suppressedBreakpointSource;
    private string? _suppressedBreakpointExpression;
    private string? _debuggerCurrentExpressionText;
    public bool ShowInputLines { get; set; }
    public bool TraceIndent { get; set; } = true;
    public bool TraceShowCode { get; set; }
    public bool TraceShowSource { get; set; }
    public bool TraceCompact { get; set; }
    public int TraceCompactMinRun { get; set; } = 4;
    public int TraceDepth { get; set; }
    public string? TraceCompactSymbol { get; set; }
    public int TraceCompactDepth { get; set; }
    public int TraceCompactCount { get; set; }
    public bool EndProgram { get; set; } = false;
    public HashSet<string> Breakpoints { get; } = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BreakpointCondition> _breakpointConditions = new(StringComparer.OrdinalIgnoreCase);
    public List<DebugFrameSnapshot> DebugBacktrace { get; } = [];
    public string? DebugCurrentProcedure { get; private set; }
    public string? DebugCurrentExpressionText { get; private set; }
    public string? DebugCurrentSourceLocation { get; private set; }
    public Env? DebugCurrentEnvironment { get; set; }
    private readonly List<(string Name, object? Value)> _debugLocals = [];
    public IReadOnlyList<(string Name, object? Value)> DebugLocals => _debugLocals;
    public ConsoleColor? InputLineColor { get; set; }
    public List<string> LibrarySearchPaths { get; } = [];
    public List<object> ExceptionHandlers { get; } = [];

    public long Iterations { get; set; }
    public long TailCalls { get; set; }
    public long EnvFrames { get; set; }
    public long PrimCalls { get; set; }
    public long InterpEmits { get; set; }
    public long InterpExecs { get; set; }
    public long TreeWalkCalls { get; set; }
    public long TotalExprs { get; set; }
    public long TotalIterations { get; set; }
    public long TotalTailCalls { get; set; }
    public long TotalEnvFrames { get; set; }
    public long TotalPrimCalls { get; set; }
    public long TotalInterpEmits { get; set; }
    public long TotalInterpExecs { get; set; }
    public long TotalTreeWalkCalls { get; set; }
    public long TotalAllocated { get; set; }
    public double TotalElapsedMs { get; set; }

    public long StatsAllocStart { get; set; }
    public int StatsGc0 { get; set; }
    public int StatsGc1 { get; set; }
    public int StatsGc2 { get; set; }

    public Dictionary<string, long> InterpEmitKinds { get; } = [];
    public Dictionary<string, long> InterpExecKinds { get; } = [];
    public Dictionary<string, long> InterpExecSites { get; } = [];
    public Dictionary<string, long> TotalInterpEmitKinds { get; } = [];
    public Dictionary<string, long> TotalInterpExecKinds { get; } = [];
    public Dictionary<string, long> TotalInterpExecSites { get; } = [];

    public static bool IsStatsEnabled => Current?.Stats == true;
    public static bool IsProfileEnabled => Current?.Profile == true;

    internal FunctionProfileInvocation? BeginFunctionProfile(string name, FunctionProfileNode? parent)
    {
        if (!Profile)
            return null;
        parent ??= _functionProfileRoot;
        if (parent.Depth >= MaxFunctionProfileDepth)
        {
            _functionProfileTruncated = true;
            return null;
        }
        if (!parent.Children.TryGetValue(name, out var node))
        {
            if (_functionProfileNodes >= MaxFunctionProfileNodes)
            {
                _functionProfileTruncated = true;
                return null;
            }
            node = new FunctionProfileNode(name, parent.Depth + 1);
            parent.Children.Add(name, node);
            _functionProfileNodes++;
        }
        node.Calls++;
        return new FunctionProfileInvocation(node, parent, Stopwatch.GetTimestamp());
    }

    internal void EndFunctionProfile(FunctionProfileInvocation? invocation)
    {
        if (invocation is not { } sample)
            return;
        sample.Node.ElapsedTicks += Stopwatch.GetTimestamp() - sample.StartedAt;
    }

    internal VmInstructionProfileScope StartVmInstructionProfile(Chunk chunk, int instructionIndex)
        => VmInstructionProfilingEnabled ? new(this, chunk, instructionIndex) : default;

    internal void RecordVmInstruction(Chunk chunk, int instructionIndex, long elapsedTicks)
    {
        var instructions = _vmInstructionProfiles.GetValue(chunk, static _ => []);
        instructions.TryGetValue(instructionIndex, out var current);
        instructions[instructionIndex] = new(current.Executions + 1, current.ElapsedTicks + elapsedTicks);
    }

    internal bool TryGetVmInstructionProfile(Chunk chunk, int instructionIndex, out VmInstructionProfileSnapshot profile)
    {
        if (_vmInstructionProfiles.TryGetValue(chunk, out var instructions)
            && instructions.TryGetValue(instructionIndex, out profile))
            return true;

        profile = default;
        return false;
    }

    internal void ResetVmInstructionProfile() => _vmInstructionProfiles.Clear();

    internal void ResetFunctionProfile()
    {
        _functionProfileRoot.Children.Clear();
        _functionProfileNodes = 0;
        _functionProfileTruncated = false;
    }

    internal FunctionProfileReport GetFunctionProfileReport() =>
        new(_functionProfileRoot.Children.Values
            .OrderByDescending(node => node.ElapsedTicks)
            .Select(CreateFunctionProfileSnapshot)
            .ToArray(), _functionProfileTruncated);

    private static FunctionProfileSnapshot CreateFunctionProfileSnapshot(FunctionProfileNode node) =>
        new(node.Name, node.Calls, node.ElapsedTicks * 1000.0 / Stopwatch.Frequency,
            node.Children.Values.OrderByDescending(child => child.ElapsedTicks)
                .Select(CreateFunctionProfileSnapshot).ToArray());

    public void RegisterSourceDocument(Util.SourceDocument document)
    {
        if (string.IsNullOrWhiteSpace(document.SourceName))
            return;

        SourceDocuments[document.SourceName!] = document;
    }

    public bool TryGetSourceDocument(string? sourceName, out Util.SourceDocument? document)
    {
        document = null;
        if (string.IsNullOrWhiteSpace(sourceName))
            return false;

        return SourceDocuments.TryGetValue(sourceName!, out document);
    }

    public void NotifyDebugHit(Expression expr)
    {
        if (!DebugEnabled && !DebugSingleStep && Breakpoints.Count == 0)
            return;

        string label = expr switch
        {
            Var v => v.GetName(),
            _ => expr.ToString() ?? "<unknown>",
        };

        if (expr.Source is { } span && !string.IsNullOrWhiteSpace(span.SourceName))
            ConsoleOutput.WriteTrace($"[debug] {label} @ {span.FormatLocation()}");
        else
            ConsoleOutput.WriteTrace($"[debug] {label}");
    }

    public void AddBreakpoint(string name, string? condition = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new LispException("A breakpoint name is required.");
        var compiledCondition = string.IsNullOrWhiteSpace(condition)
            ? null
            : new BreakpointCondition(condition, BreakpointConditionEvaluator.Compile(condition));
        Breakpoints.Add(name);
        if (compiledCondition == null)
            _breakpointConditions.Remove(name);
        else
            _breakpointConditions[name] = compiledCondition;
    }

    public bool RemoveBreakpoint(string name)
    {
        _breakpointConditions.Remove(name);
        return Breakpoints.Remove(name);
    }

    public void ClearBreakpoints()
    {
        Breakpoints.Clear();
        _breakpointConditions.Clear();
    }

    public string[] GetBreakpointDescriptions() =>
        Breakpoints.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(name => _breakpointConditions.TryGetValue(name, out var condition)
                ? $"{name} if {condition.Source}"
                : name)
            .ToArray();

    public void ResetDebugFrameStack()
    {
        DebugBacktrace.Clear();
        DebugCurrentEnvironment = null;
    }

    public void PushDebugFrame(string? procedureName, Expression expr, Env? env)
    {
        DebugBacktrace.Add(new DebugFrameSnapshot(
            procedureName ?? "<procedure>",
            expr.ToString() ?? "<unknown>",
            expr.Source?.FormatLocation()));
        CaptureDebugFrame(procedureName, expr, env);
    }

    public void PopDebugFrame()
    {
        if (DebugBacktrace.Count > 0)
            DebugBacktrace.RemoveAt(DebugBacktrace.Count - 1);
    }

    public void CaptureDebugFrame(string? procedureName, Expression expr, Env? env)
    {
        DebugCurrentProcedure = procedureName ?? "<procedure>";
        DebugCurrentExpressionText = expr.ToString() ?? "<unknown>";
        DebugCurrentSourceLocation = expr.Source?.FormatLocation();
        DebugCurrentEnvironment = env;
        _debugLocals.Clear();
        if (env != null)
            foreach (var binding in env.table)
                _debugLocals.Add((binding.Key.ToString() ?? "<symbol>", binding.Value));
    }

    public void ArmDebuggerStep(DebuggerStepMode mode)
    {
        _debuggerStepMode = mode;
        _debuggerStepDepth = DebugBacktrace.Count
            - (mode == DebuggerStepMode.Over && _debuggerCurrentIsProcedureEntry ? 1 : 0);
        _debuggerStepSource = _debuggerCurrentSource;
        DebugSingleStep = true;
    }

    public void ClearDebuggerStep()
    {
        DebugSingleStep = false;
        _debuggerStepMode = DebuggerStepMode.Into;
        _debuggerStepSource = null;
    }

    private bool HasMovedPastDebuggerStepSource(Expression expr) =>
        !_debuggerStepSource.HasValue || !expr.Source.HasValue || expr.Source.Value != _debuggerStepSource.Value;

    private bool ShouldReleaseBreakpointSuppression()
    {
        if (!_suppressBreakpoint)
            return false;
        if (_suppressedBreakpointUntilFrameExit)
        {
            return DebugBacktrace.Count < _suppressedBreakpointDepth
                || (_debuggerCurrentIsProcedureEntry && DebugBacktrace.Count == _suppressedBreakpointDepth
                    && (_debuggerCurrentSource != _suppressedBreakpointSource
                        || _debuggerCurrentExpressionText != _suppressedBreakpointExpression));
        }

        return DebugBacktrace.Count <= _suppressedBreakpointDepth
            && (_debuggerCurrentSource != _suppressedBreakpointSource
                || (_debuggerCurrentSource is null && _debuggerCurrentExpressionText != _suppressedBreakpointExpression));
    }

    public void TryPause(Expression expr, string? procedureName, Env? env, bool isProcedureEntry = false)
    {
        _debuggerCurrentIsProcedureEntry = isProcedureEntry;
        _debuggerCurrentSource = expr.Source;
        if (DebugPaused)
            return;

        if (!DebuggerInteractive)
            return;
        if (!DebugEnabled)
            return;

        string label = expr switch
        {
            Var v => v.GetName(),
            _ => expr.ToString() ?? "<unknown>",
        };

        string? calledProcedure = expr switch
        {
            Var variable => variable.GetName(),
            App { Rator: Var operatorVariable } => operatorVariable.GetName(),
            _ => null,
        };
        bool shouldPauseByBreakpoint = Breakpoints.Any(bp =>
        {
            bool matchesProcedure = string.Equals(procedureName, bp, StringComparison.OrdinalIgnoreCase);
            bool matchesCall = string.Equals(calledProcedure, bp, StringComparison.OrdinalIgnoreCase);
            bool hasCondition = _breakpointConditions.ContainsKey(bp);
            if (!matchesProcedure && matchesCall && hasCondition && IsVmProcedure(env, bp))
                return false;

            bool matches = matchesProcedure || matchesCall
                || string.Equals(label, bp, StringComparison.OrdinalIgnoreCase);
            return matches && (!_breakpointConditions.TryGetValue(bp, out var breakpointCondition)
                || breakpointCondition.Evaluate(env ?? throw new LispException("Breakpoint condition has no active environment.")));
        });
        _debuggerCurrentMatchesBreakpoint = shouldPauseByBreakpoint;
        _debuggerCurrentExpressionText = expr.ToString();

        if (ShouldReleaseBreakpointSuppression())
            _suppressBreakpoint = false;

        bool stepReached = _debuggerStepMode switch
        {
            DebuggerStepMode.Into => DebugBacktrace.Count != _debuggerStepDepth || HasMovedPastDebuggerStepSource(expr),
            DebuggerStepMode.Over => DebugBacktrace.Count <= _debuggerStepDepth && HasMovedPastDebuggerStepSource(expr),
            DebuggerStepMode.Out => DebugBacktrace.Count < _debuggerStepDepth && HasMovedPastDebuggerStepSource(expr),
            _ => true,
        };
        if (DebugSingleStep && DebugEnabled && stepReached)
        {
            CaptureDebugFrame(procedureName, expr, env);
            ClearDebuggerStep();
            DebugPaused = true;
            Pause(expr, procedureName);
            return;
        }

        if (!shouldPauseByBreakpoint || !DebugEnabled || _suppressBreakpoint)
            return;

        CaptureDebugFrame(procedureName, expr, env);
        DebugPaused = true;
        Pause(expr, procedureName);
    }

    private void Pause(Expression expr, string? procedureName)
    {
        var pause = new DebuggerPauseException("debugger paused", expr, procedureName, expr.Source, _debugLocals);
        if (DebuggerPauseHandler == null)
            throw pause;

        try
        {
            var action = DebuggerPauseHandler(pause);
            if (action == DebuggerResumeAction.Stop)
                throw new UserInterruptException();
            switch (action)
            {
                case DebuggerResumeAction.Step:
                    ArmDebuggerStep(DebuggerStepMode.Into);
                    break;
                case DebuggerResumeAction.StepOver:
                    ArmDebuggerStep(DebuggerStepMode.Over);
                    break;
                case DebuggerResumeAction.StepOut:
                    ArmDebuggerStep(DebuggerStepMode.Out);
                    break;
                default:
                    ClearDebuggerStep();
                    break;
            }

            if (_debuggerCurrentMatchesBreakpoint && !_suppressBreakpoint)
            {
                _suppressBreakpoint = true;
                _suppressedBreakpointDepth = DebugBacktrace.Count;
                _suppressedBreakpointUntilFrameExit = Breakpoints.Any(bp =>
                    string.Equals(DebugCurrentProcedure, bp, StringComparison.OrdinalIgnoreCase));
                _suppressedBreakpointSource = _debuggerCurrentSource;
                _suppressedBreakpointExpression = _debuggerCurrentExpressionText;
            }
            else if (!_debuggerCurrentMatchesBreakpoint)
            {
                _suppressBreakpoint = false;
            }
        }
        finally
        {
            DebugPaused = false;
        }
    }

    private static bool IsVmProcedure(Env? env, string name)
    {
        if (env == null)
            return false;
        try
        {
            return env.Apply(Symbol.Create(name)) is VmClosure;
        }
        catch (LispException)
        {
            return false;
        }
    }

    public static void ResetTotals()
    {
        var context = RequireCurrent();
        context.TotalExprs = 0;
        context.TotalIterations = 0;
        context.TotalTailCalls = 0;
        context.TotalEnvFrames = 0;
        context.TotalPrimCalls = 0;
        context.TotalInterpEmits = 0;
        context.TotalInterpExecs = 0;
        context.TotalTreeWalkCalls = 0;
        context.TotalAllocated = 0;
        context.TotalElapsedMs = 0.0;
        context.TotalInterpEmitKinds.Clear();
        context.TotalInterpExecKinds.Clear();
        context.TotalInterpExecSites.Clear();
    }

    public static void BeginStats()
    {
        var context = RequireCurrent();
        context.Iterations = 0;
        context.TailCalls = 0;
        context.EnvFrames = 0;
        context.PrimCalls = 0;
        context.InterpEmits = 0;
        context.InterpExecs = 0;
        context.TreeWalkCalls = 0;
        context.InterpEmitKinds.Clear();
        context.InterpExecKinds.Clear();
        context.InterpExecSites.Clear();
        context.StatsAllocStart = GC.GetTotalAllocatedBytes(precise: false);
        context.StatsGc0 = GC.CollectionCount(0);
        context.StatsGc1 = GC.CollectionCount(1);
        context.StatsGc2 = GC.CollectionCount(2);
    }

    internal static StatsReportSnapshot EndStats(Stopwatch stopwatch)
    {
        var context = RequireCurrent();
        stopwatch.Stop();
        long allocatedBytes = GC.GetTotalAllocatedBytes(precise: false) - context.StatsAllocStart;
        long heapBytes = GC.GetTotalMemory(false);
        int gc0 = GC.CollectionCount(0) - context.StatsGc0;
        int gc1 = GC.CollectionCount(1) - context.StatsGc1;
        int gc2 = GC.CollectionCount(2) - context.StatsGc2;

        context.TotalExprs++;
        context.TotalIterations += context.Iterations;
        context.TotalTailCalls += context.TailCalls;
        context.TotalEnvFrames += context.EnvFrames;
        context.TotalPrimCalls += context.PrimCalls;
        context.TotalInterpEmits += context.InterpEmits;
        context.TotalInterpExecs += context.InterpExecs;
        context.TotalTreeWalkCalls += context.TreeWalkCalls;
        context.TotalAllocated += allocatedBytes;
        context.TotalElapsedMs += stopwatch.Elapsed.TotalMilliseconds;
        MergeCounters(context.TotalInterpEmitKinds, context.InterpEmitKinds);
        MergeCounters(context.TotalInterpExecKinds, context.InterpExecKinds);
        MergeCounters(context.TotalInterpExecSites, context.InterpExecSites);

        return new StatsReportSnapshot(
            ElapsedMs: stopwatch.Elapsed.TotalMilliseconds,
            Iterations: context.Iterations,
            TailCalls: context.TailCalls,
            EnvFrames: context.EnvFrames,
            PrimCalls: context.PrimCalls,
            InterpEmits: context.InterpEmits,
            InterpExecs: context.InterpExecs,
            TreeWalkCalls: context.TreeWalkCalls,
            AllocatedBytes: allocatedBytes,
            HeapBytes: heapBytes,
            Gc0: gc0,
            Gc1: gc1,
            Gc2: gc2,
            EmitKinds: context.InterpEmitKinds,
            ExecKinds: context.InterpExecKinds,
            ExecSites: context.InterpExecSites);
    }

    internal static StatsReportSnapshot GetTotalsSnapshot()
    {
        var context = RequireCurrent();
        return new StatsReportSnapshot(
            ElapsedMs: context.TotalElapsedMs,
            Iterations: context.TotalIterations,
            TailCalls: context.TotalTailCalls,
            EnvFrames: context.TotalEnvFrames,
            PrimCalls: context.TotalPrimCalls,
            InterpEmits: context.TotalInterpEmits,
            InterpExecs: context.TotalInterpExecs,
            TreeWalkCalls: context.TotalTreeWalkCalls,
            AllocatedBytes: context.TotalAllocated,
            HeapBytes: null,
            Gc0: null,
            Gc1: null,
            Gc2: null,
            EmitKinds: context.TotalInterpEmitKinds,
            ExecKinds: context.TotalInterpExecKinds,
            ExecSites: context.TotalInterpExecSites);
    }

    public static void RecordIteration()
    {
        if (Current is { } context)
        {
            if (InterruptRequested || (_hasEvaluationCancellationToken && _evaluationCancellationToken.IsCancellationRequested))
            {
                InterruptRequested = false;
                throw new UserInterruptException();
            }
            context.Iterations++;
        }
    }

    public static void RecordTailCall()
    {
        if (Current is { } context)
            context.TailCalls++;
    }

    public static void RecordEnvFrame()
    {
        if (Current is { } context)
            context.EnvFrames++;
    }

    public static void RecordPrimCall()
    {
        if (Current is { } context)
            context.PrimCalls++;
    }

    public static void RecordTreeWalkCall()
    {
        if (Current is { } context)
            context.TreeWalkCalls++;
    }

    public static void RecordInterpEmit(Expression expr)
    {
        if (Current is not { } context)
            return;

        context.InterpEmits++;
        if (context.Stats || context.Profile)
            AddCounter(context.InterpEmitKinds, GetExpressionKind(expr));
    }

    public static void RecordInterpExec(Expression expr)
    {
        if (Current is not { } context)
            return;

        context.InterpExecs++;
        AddCounter(context.InterpExecSites, GetExpressionSite(expr));
        if (context.Stats || context.Profile)
            AddCounter(context.InterpExecKinds, GetExpressionKind(expr));
    }

    private static void AddCounter(Dictionary<string, long> counters, string key) =>
        counters[key] = counters.GetValueOrDefault(key) + 1;

    private static void MergeCounters(Dictionary<string, long> totals, Dictionary<string, long> counters)
    {
        foreach (var kv in counters)
            totals[kv.Key] = totals.GetValueOrDefault(kv.Key) + kv.Value;
    }

    private static string GetExpressionKind(Expression expr) => expr switch
    {
        LetSyntax letSyntax => letSyntax.IsLetrec ? "LetRecSyntax" : "LetSyntax",
        _ => expr.GetType().Name,
    };

    private static string GetExpressionSite(Expression expr)
    {
        const int maxTextLength = 96;

        string location = expr.Source?.FormatLocation() ?? "<unknown>";
        string text = expr.ToString() ?? expr.GetType().Name;
        if (text.Length > maxTextLength)
            text = text[..(maxTextLength - 3)] + "...";

        return $"{location}  {text}";
    }
}