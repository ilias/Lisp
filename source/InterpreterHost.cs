namespace Lisp;

/// <summary>Documentation for a procedure, primitive, or macro in an interpreter environment.</summary>
public sealed record LibraryEntry(string Name, string Category, string Documentation);

/// <summary>Configuration used to create an isolated interpreter host.</summary>
public sealed class InterpreterHostOptions
{
    /// <summary>The primitive profile to enable, typically <c>core</c> or <c>full</c>.</summary>
    public string? PrimitiveProfile { get; init; }
    /// <summary>Whether runtime statistics should be collected.</summary>
    public bool StatsEnabled { get; init; }
    /// <summary>Whether runtime profiling should be collected.</summary>
    public bool ProfileEnabled { get; init; }
    /// <summary>Whether init-loading status messages should be written.</summary>
    public bool StartupMessagesEnabled { get; init; }
    /// <summary>An optional complete init file to load during construction.</summary>
    public string? InitPath { get; init; }
    /// <summary>Directories searched for libraries and relative loads.</summary>
    public IReadOnlyList<string> LibraryPaths { get; init; } = [];
    /// <summary>The source name used by evaluations without an explicit source name.</summary>
    public string DefaultSourceName { get; init; } = "<host>";
    /// <summary>The writer used for host startup output.</summary>
    public TextWriter Output { get; init; } = Console.Out;
    /// <summary>The writer used for host startup errors.</summary>
    public TextWriter Error { get; init; } = Console.Error;
    /// <summary>Optional per-host destination for interpreter diagnostics.</summary>
    public TextWriter? DiagnosticOutput { get; init; }
    /// <summary>Optional in-process handler that resumes a paused evaluation without replaying it.</summary>
    public Func<DebuggerPauseException, DebuggerResumeAction>? DebuggerPauseHandler { get; init; }
}

/// <summary>Hosts one isolated, serial-use Scheme runtime for embedding applications.</summary>
public sealed class InterpreterHost
{
    private readonly object _evaluationGate = new();

    /// <summary>Gets the underlying interpreter program.</summary>
    public Program Program { get; }
    /// <summary>Gets the runtime state associated with this host.</summary>
    public InterpreterRuntime Runtime { get; }
    /// <summary>Gets the expressions recorded during this host session.</summary>
    public IReadOnlyList<string> SessionHistory => Runtime.SessionHistory;
    /// <summary>Gets whether startup messages are enabled.</summary>
    public bool StartupMessagesEnabled { get; }
    /// <summary>Gets the default source name used by <see cref="Eval(string, string?)"/>.</summary>
    public string DefaultSourceName { get; }
    /// <summary>Returns a copy of the most recently collected function profile.</summary>
    public FunctionProfileReport GetFunctionProfileReport() => Program.Context.GetFunctionProfileReport();
    /// <summary>Gets the configured startup output writer.</summary>
    public TextWriter Output { get; }
    /// <summary>Gets the configured startup error writer.</summary>
    public TextWriter Error { get; }

    /// <summary>Creates a host using the legacy configuration arguments.</summary>
    /// <param name="primitiveProfile">The primitive profile, usually <c>core</c> or <c>full</c>.</param>
    /// <param name="statsEnabled">Enables runtime statistics.</param>
    /// <param name="profileEnabled">Enables runtime profiling.</param>
    /// <param name="startupMessagesEnabled">Writes init status messages during startup.</param>
    public InterpreterHost(string? primitiveProfile = null, bool statsEnabled = false, bool profileEnabled = false, bool startupMessagesEnabled = false)
        : this(new InterpreterHostOptions
        {
            PrimitiveProfile = primitiveProfile,
            StatsEnabled = statsEnabled,
            ProfileEnabled = profileEnabled,
            StartupMessagesEnabled = startupMessagesEnabled
        })
    {
    }

    /// <summary>Creates a host from structured embedding configuration.</summary>
    /// <param name="options">Host configuration.</param>
    public InterpreterHost(InterpreterHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Runtime = new InterpreterRuntime();
        Program = new Program(options.PrimitiveProfile);
        Program.Context.DiagnosticOutput = options.DiagnosticOutput;
        Program.Context.DebuggerPauseHandler = options.DebuggerPauseHandler;
        StartupMessagesEnabled = options.StartupMessagesEnabled;
        DefaultSourceName = string.IsNullOrWhiteSpace(options.DefaultSourceName) ? "<host>" : options.DefaultSourceName;
        Output = options.Output ?? Console.Out;
        Error = options.Error ?? Console.Error;
        if (options.StatsEnabled)
            Program.Stats = true;
        if (options.ProfileEnabled)
            Program.Profile = true;

        foreach (var path in options.LibraryPaths)
            AddLibraryPath(path);

        if (options.InitPath is not null)
            LoadInit(options.InitPath);
    }

    private T WithCurrentContext<T>(Func<T> action)
    {
        var previous = InterpreterContext.Current;
        try
        {
            InterpreterContext.Current = Program.Context;
            return action();
        }
        finally
        {
            InterpreterContext.Current = previous;
        }
    }

    private void WithCurrentContext(Action action)
    {
        var previous = InterpreterContext.Current;
        try
        {
            InterpreterContext.Current = Program.Context;
            action();
        }

        finally
        {
            InterpreterContext.Current = previous;
        }
    }

    internal (object? Form, string After) ParseForLanguageService(string text) =>
        WithCurrentContext(() =>
        {
            var form = Util.Parse(text, out var after);
            return (form, after);
        });

    /// <summary>Adds a directory used to resolve Scheme libraries and relative loads.</summary>
    public void AddLibraryPath(string path)
        => WithCurrentContext(() =>
        {
            var runtimeContext = InterpreterContext.RequireCurrent();
            try
            {
                runtimeContext.LibrarySearchPaths.Add(Path.GetFullPath(path));
            }
            catch
            {
                runtimeContext.LibrarySearchPaths.Add(path);
            }
        });

    /// <summary>Loads and evaluates an init file into this host.</summary>
    public void LoadInit(string path)
        => WithCurrentContext(() => Program.LoadInit(path));

    /// <summary>Loads <c>init.ss</c> from the application base directory when present.</summary>
    public void LoadInitFromBaseDirectory()
    {
        var initPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "init.ss");
        if (!File.Exists(initPath))
        {
            if (StartupMessagesEnabled)
                Output.WriteLine($"Warning: 'init.ss' not found at {initPath}");
            return;
        }

        try
        {
            if (StartupMessagesEnabled)
                Output.Write("Initializing: loading 'init.ss'...");
            LoadInit(initPath);
        }
        catch (Exception e)
        {
            if (StartupMessagesEnabled)
                Output.WriteLine();
            Error.WriteLine(ExceptionDisplay.FormatForConsole("error loading 'init.ss': ", e));
        }
    }

    /// <summary>Evaluates one Scheme expression and returns its value.</summary>
    public object Eval(string expr, string? sourceName = null)
        => Eval(expr, InterpreterContext.CurrentCancellationToken, sourceName);

    /// <summary>Evaluates one Scheme expression with cancellation support.</summary>
    public object Eval(string expr, CancellationToken cancellationToken, string? sourceName = null)
        => EvalCore(expr, cancellationToken, sourceName, true);

    /// <summary>Evaluates setup code without entering the interactive debugger.</summary>
    public object EvalWithoutDebugger(string expr, string? sourceName = null)
        => EvalCore(expr, CancellationToken.None, sourceName, false);

    private object EvalCore(string expr, CancellationToken cancellationToken, string? sourceName, bool allowDebugger)
        => WithEvaluationGate(() => WithCurrentContext(() => Runtime.ExecuteWithEvaluationScope(() =>
        {
            var context = Program.Context;
            var previousInteractive = context.DebuggerInteractive;
            context.DebuggerInteractive = allowDebugger && context.DebuggerPauseHandler != null;
            try
            {
                return (object)EvalWithDebugger(expr, sourceName ?? DefaultSourceName)!;
            }
            finally
            {
                context.DebuggerInteractive = previousInteractive;
            }
        }, cancellationToken)));

    /// <summary>Loads and evaluates a Scheme file.</summary>
    public object EvalFile(string filePath)
        => EvalFile(filePath, CancellationToken.None);

    /// <summary>Loads and evaluates a Scheme file with cancellation support.</summary>
    public object EvalFile(string filePath, CancellationToken cancellationToken)
        => WithEvaluationGate(() => WithCurrentContext(() => Runtime.ExecuteWithEvaluationScope(() =>
        {
            var context = Program.Context;
            var previousInteractive = context.DebuggerInteractive;
            context.DebuggerInteractive = context.DebuggerPauseHandler != null;
            try
            {
                return (object)EvalWithDebugger(File.ReadAllText(filePath), filePath)!;
            }
            finally
            {
                context.DebuggerInteractive = previousInteractive;
            }
        }, cancellationToken)));

    private T WithEvaluationGate<T>(Func<T> action)
    {
        if (!Monitor.TryEnter(_evaluationGate))
            throw new InvalidOperationException("InterpreterHost instances cannot be evaluated concurrently; use one host per evaluation flow.");

        try
        {
            return action();
        }
        finally
        {
            Monitor.Exit(_evaluationGate);
        }
    }

    /// <summary>Inspects global callable bindings and macros without evaluating Scheme code.</summary>
    public LibraryEntry[] GetLibraryEntries()
        => WithEvaluationGate(() => WithCurrentContext(() =>
        {
            var context = Program.Context;
            var previousOutput = context.DiagnosticOutput;
            using var output = new StringWriter();
            try
            {
                context.DiagnosticOutput = output;
                var entries = new List<LibraryEntry>();
                foreach (var (symbol, value) in Program.InitEnv.table)
                {
                    if (value is not (Closure or Primitive)) continue;
                    var name = symbol.ToString()!;
                    output.GetStringBuilder().Clear();
                    Prim.Doc_Prim(new Pair(symbol));
                    entries.Add(new LibraryEntry(name, value is Closure ? "Procedures" : "Primitives", output.ToString().Trim()));
                }
                foreach (var symbol in context.Macros.Keys)
                {
                    var name = symbol.ToString()!;
                    context.MacroDocComments.TryGetValue(symbol, out var doc);
                    entries.Add(new LibraryEntry(name, "Macros",
                        string.IsNullOrWhiteSpace(doc) ? $"(macro {name})" : $"{doc.Trim()}\n(macro {name})"));
                }
                return entries.OrderBy(entry => entry.Name, StringComparer.Ordinal).ThenBy(entry => entry.Category, StringComparer.Ordinal).ToArray();
            }
            finally
            {
                context.DiagnosticOutput = previousOutput;
            }
        }));

    internal object EvalReplOne(ref string input)
    {
        string local = input;
        var result = WithCurrentContext(() => Runtime.ExecuteWithEvaluationScope(() =>
        {
            var context = Program.Context;
            var previousInteractive = context.DebuggerInteractive;
            context.DebuggerInteractive = true;
            try
            {
                try
                {
                    return Program.EvalOne(local, out local, "<repl>");
                }
                catch (DebuggerPauseException pause)
                {
                    return HandleDebuggerPause(pause) ? Program.EvalOne(local, out local, "<repl>") : null!;
                }
            }
            finally
            {
                context.DebuggerInteractive = previousInteractive;
            }
        }));
        input = local;
        return result;
    }

    public void PrintReplCommandHelp()
    {
        ConsoleOutput.Writer.WriteLine("REPL commands:");
        ConsoleOutput.Writer.WriteLine("  :help                 Show REPL command help");
        ConsoleOutput.Writer.WriteLine("  :env [pattern]        Show bindings and infix operators (optional wildcard filter)");
        ConsoleOutput.Writer.WriteLine("  :doc NAME             Show docs for a symbol");
        ConsoleOutput.Writer.WriteLine("  :infix NAME PRECEDENCE Register an infix operator");
        ConsoleOutput.Writer.WriteLine("  :expand EXPR          Show macro-expanded form without evaluating it");
        ConsoleOutput.Writer.WriteLine("  :load FILE            Load and evaluate a Scheme source file");
        ConsoleOutput.Writer.WriteLine("  :time EXPR            Evaluate expression and print elapsed time");
        ConsoleOutput.Writer.WriteLine("  :bench [N]            Run the built-in benchmark N times (default 3)");
        ConsoleOutput.Writer.WriteLine("  :stats                Show accumulated runtime stats totals");
        ConsoleOutput.Writer.WriteLine("  :profile [EXPR]       Show accumulated profile totals or profile a supplied expression");
        ConsoleOutput.Writer.WriteLine("  :disasm NAME [MODE]   Disassemble a procedure binding (mode: auto|full|compact)");
        ConsoleOutput.Writer.WriteLine("  :break [NAME]         Add a breakpoint, list breakpoints, or clear them with :break clear");
        ConsoleOutput.Writer.WriteLine("  :continue             Resume after a debugger pause");
        ConsoleOutput.Writer.WriteLine("  :step                 Step into the next evaluated expression");
        ConsoleOutput.Writer.WriteLine("  :next                 Step over the current expression");
        ConsoleOutput.Writer.WriteLine("  :finish               Step out of the current procedure");
        ConsoleOutput.Writer.WriteLine("  :backtrace            Show the current debugger backtrace");
        ConsoleOutput.Writer.WriteLine("  :locals               Show the current frame locals");
        ConsoleOutput.Writer.WriteLine("  :history [N]          Show recent REPL submissions (default 20)");
        ConsoleOutput.Writer.WriteLine("  :history /pattern/   Show matching history entries");
        ConsoleOutput.Writer.WriteLine("  :quit / :exit         Exit the REPL");
        ConsoleOutput.Writer.WriteLine("Tab completes; Tab twice opens choices. F1 shows docs; Ctrl+R searches history.");
        ConsoleOutput.Writer.WriteLine("Ctrl+Z/Y undo/redo; F2 starts or finishes manual paste mode.");
        ConsoleOutput.Writer.WriteLine("Ctrl+C while evaluating interrupts; Ctrl+C at prompt exits.");
    }

    private static string EscapeSchemeString(string text)
        => text.Replace("\\", "\\\\", StringComparison.Ordinal)
               .Replace("\"", "\\\"", StringComparison.Ordinal);

    internal bool TryHandleReplCommand(string input)
        => WithCurrentContext(() => HandleReplCommand(input));

    /// <summary>Executes a colon-prefixed REPL command in this host.</summary>
    public bool ExecuteReplCommand(string input, CancellationToken cancellationToken = default)
        => WithCurrentContext(() => Runtime.ExecuteWithEvaluationScope(() => HandleReplCommand(input), cancellationToken));

    private bool HandleReplCommand(string input)
    {
        var trimmed = input.Trim();
        if (!trimmed.StartsWith(':'))
            return false;

        var body = trimmed[1..].Trim();
        if (body.Length == 0)
        {
            PrintReplCommandHelp();
            return true;
        }

        var splitAt = body.IndexOfAny([' ', '\t']);
        var command = (splitAt >= 0 ? body[..splitAt] : body).ToLowerInvariant();
        var arg = splitAt >= 0 ? body[(splitAt + 1)..].Trim() : string.Empty;

        switch (command)
        {
            case "help":
                PrintReplCommandHelp();
                return true;

            case "quit":
            case "exit":
                Runtime.EndProgram = true;
                return true;

            case "env":
                if (Program.Context.DiagnosticOutput == null)
                    PrintResult(arg.Length == 0 ? Eval("(env)", "<repl-command>") : Eval($"(env \"{EscapeSchemeString(arg)}\")", "<repl-command>"));
                else
                    PrintResult(Prim.Env_Prim(arg.Length == 0 ? null : new Pair(arg)));
                return true;

            case "infix":
            {
                var parts = arg.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2 || !int.TryParse(parts[1], out int precedence) ||
                    precedence < 0 || precedence == int.MaxValue)
                {
                    ConsoleOutput.Writer.WriteLine("usage: :infix NAME PRECEDENCE (precedence must be an integer from 0 to 2147483646)");
                    return true;
                }

                try
                {
                    Program.Context.RegisterInfixOperator(parts[0], precedence);
                }
                catch (LispException exception)
                {
                    ConsoleOutput.Writer.WriteLine($"error: invalid infix operator name: {exception.Message}");
                    return true;
                }

                ConsoleOutput.Writer.WriteLine($"infix operator {parts[0]} registered with precedence {precedence}");
                return true;
            }

            case "doc":
                if (arg.Length == 0)
                {
                    ConsoleOutput.Writer.WriteLine("usage: :doc NAME");
                    return true;
                }
                if (Program.Context.DiagnosticOutput == null)
                    PrintResult(Eval($"(doc '{arg})", "<repl-command>"));
                else
                    PrintResult(Prim.Doc_Prim(new Pair(Symbol.Create(arg))));
                return true;

            case "expand":
                if (arg.Length == 0)
                {
                    ConsoleOutput.Writer.WriteLine("usage: :expand EXPR");
                    return true;
                }
                try
                {
                    var expanded = WithCurrentContext(() => Program.Expand(arg, "<repl-command>"));
                    if (expanded == null)
                    {
                        ConsoleOutput.Writer.WriteLine("(no expression)");
                        return true;
                    }

                    ConsoleOutput.WriteResult(expanded);
                    ConsoleOutput.Writer.WriteLine();
                }
                catch (Exception e)
                {
                    ConsoleOutput.Writer.WriteLine(ExceptionDisplay.FormatForConsole("error: ", e));
                }
                return true;

            case "disasm":
                if (arg.Length == 0)
                {
                    ConsoleOutput.Writer.WriteLine("usage: :disasm NAME [auto|full|compact]");
                    return true;
                }
                {
                    var parts = arg.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                    string targetExpr = arg;
                    string? mode = null;

                    if (parts.Length > 1)
                    {
                        string trailing = parts[^1].ToLowerInvariant();
                        if (trailing is "auto" or "full" or "compact")
                        {
                            int modeStart = arg.LastIndexOf(parts[^1], StringComparison.Ordinal);
                            if (modeStart <= 0)
                            {
                                ConsoleOutput.Writer.WriteLine("usage: :disasm NAME [auto|full|compact]");
                                return true;
                            }

                            targetExpr = arg[..modeStart].TrimEnd();
                            if (targetExpr.Length == 0)
                            {
                                ConsoleOutput.Writer.WriteLine("usage: :disasm NAME [auto|full|compact]");
                                return true;
                            }

                            mode = trailing;
                        }
                    }

                    if (Program.Context.DiagnosticOutput == null)
                        PrintResult(Eval($"(disasm {targetExpr}{(mode == null ? "" : $" '{mode}")})", "<repl-command>"));
                    else
                    {
                        var target = Eval(targetExpr, "<repl-command>");
                        PrintResult(Prim.Disasm_Prim(new Pair(target, mode == null ? null : new Pair(Symbol.Create(mode)))));
                    }
                }
                return true;

            case "load":
                if (arg.Length == 0)
                {
                    ConsoleOutput.Writer.WriteLine("usage: :load FILE");
                    return true;
                }
                try
                {
                    var path = Path.GetFullPath(arg);
                    if (!File.Exists(path))
                    {
                        ConsoleOutput.Writer.WriteLine($"error: file not found: {arg}");
                        return true;
                    }
                    EvalFile(path);
                    ConsoleOutput.Writer.WriteLine($"Loaded '{path}'.");
                }
                catch (Exception e)
                {
                    ConsoleOutput.Writer.WriteLine(ExceptionDisplay.FormatForConsole("error: ", e));
                }
                return true;

            case "time":
                if (arg.Length == 0)
                {
                    ConsoleOutput.Writer.WriteLine("usage: :time EXPR");
                    return true;
                }
                try
                {
                    var sw = Stopwatch.StartNew();
                    PrintResult(Eval(arg, "<repl-command>"));
                    sw.Stop();
                    ConsoleOutput.Writer.WriteLine($"; elapsed {sw.Elapsed.TotalMilliseconds:F3} ms");
                }
                catch (Exception e)
                {
                    ConsoleOutput.Writer.WriteLine(ExceptionDisplay.FormatForConsole("error: ", e));
                }
                return true;

            case "bench":
                {
                    int iterations = 3;
                    if (arg.Length != 0)
                    {
                        if (!int.TryParse(arg, out iterations) || iterations < 1)
                        {
                            ConsoleOutput.Writer.WriteLine("usage: :bench [N]");
                            return true;
                        }
                    }

                    RunBenchmark(iterations);
                    return true;
                }

            case "stats":
                Program.PrintTotals();
                return true;

            case "profile":
                if (arg.Length == 0)
                {
                    Program.PrintProfileTotals();
                    return true;
                }
                try
                {
                    Program.ResetProfile();
                    Program.Profile = true;
                    var result = Eval(arg, "<repl-command>");
                    Program.Profile = false;
                    ConsoleOutput.Writer.WriteLine($"; profile: {arg}");
                    PrintResult(result);
                    Program.PrintProfileTotals();
                }
                catch (Exception e)
                {
                    Program.Profile = false;
                    ConsoleOutput.Writer.WriteLine(ExceptionDisplay.FormatForConsole("error: ", e));
                }
                return true;

            case "break":
                ConfigureBreakpoints(arg, ConsoleOutput.Writer);
                return true;

            case "continue":
                Program.Context.DebugPaused = false;
                Program.Context.ClearDebuggerStep();
                ConsoleOutput.Writer.WriteLine("resuming");
                return true;

            case "step":
                Program.Context.ArmDebuggerStep(DebuggerStepMode.Into);
                Program.Context.DebugPaused = false;
                ConsoleOutput.Writer.WriteLine("single-step enabled");
                return true;

            case "next":
                Program.Context.ArmDebuggerStep(DebuggerStepMode.Over);
                Program.Context.DebugPaused = false;
                ConsoleOutput.Writer.WriteLine("step-over enabled");
                return true;

            case "finish":
            case "out":
                Program.Context.ArmDebuggerStep(DebuggerStepMode.Out);
                Program.Context.DebugPaused = false;
                ConsoleOutput.Writer.WriteLine("step-out enabled");
                return true;

            case "backtrace":
                if (Program.Context.DebugBacktrace.Count == 0)
                    ConsoleOutput.Writer.WriteLine("(no active backtrace)");
                else
                    for (int i = 0; i < Program.Context.DebugBacktrace.Count; i++)
                    {
                        var frame = Program.Context.DebugBacktrace[i];
                        ConsoleOutput.Writer.WriteLine($"{i + 1,2}: {frame.ProcedureName} :: {frame.Expression}");
                        if (!string.IsNullOrWhiteSpace(frame.SourceLocation))
                            ConsoleOutput.Writer.WriteLine($"      at {frame.SourceLocation}");
                    }
                return true;

            case "locals":
                if (Program.Context.DebugLocals.Count == 0)
                    ConsoleOutput.Writer.WriteLine("(no locals available)");
                else
                    foreach (var local in Program.Context.DebugLocals)
                        ConsoleOutput.Writer.WriteLine($"  {local.Name} = {Util.Dump(local.Value)}");
                return true;

            case "history":
                {
                    const int defaultCount = 20;
                    if (arg.Length == 0)
                    {
                        var count = defaultCount;
                        if (count < 1) count = 1;
                        var take = Math.Min(count, Runtime.SessionHistory.Count);
                        if (take == 0)
                        {
                            ConsoleOutput.Writer.WriteLine("(no history for this session)");
                            return true;
                        }

                        int start = Runtime.SessionHistory.Count - take;
                        for (int i = start; i < Runtime.SessionHistory.Count; i++)
                            ConsoleOutput.Writer.WriteLine($"{i + 1,4}: {Runtime.SessionHistory[i]}");
                        return true;
                    }

                    if (int.TryParse(arg, out var parsedCount))
                    {
                        var count = Math.Max(1, parsedCount);
                        var take = Math.Min(count, Runtime.SessionHistory.Count);
                        if (take == 0)
                        {
                            ConsoleOutput.Writer.WriteLine("(no history for this session)");
                            return true;
                        }

                        int start = Runtime.SessionHistory.Count - take;
                        for (int i = start; i < Runtime.SessionHistory.Count; i++)
                            ConsoleOutput.Writer.WriteLine($"{i + 1,4}: {Runtime.SessionHistory[i]}");
                        return true;
                    }

                    var pattern = arg.Trim();
                    if (pattern.Length == 0)
                    {
                        ConsoleOutput.Writer.WriteLine("usage: :history [N] | :history /pattern/");
                        return true;
                    }

                    if (pattern.Length >= 2 && pattern.StartsWith('/') && pattern.EndsWith('/'))
                        pattern = pattern[1..^1];
                    var regex = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                    bool found = false;
                    for (int i = 0; i < Runtime.SessionHistory.Count; i++)
                    {
                        var entry = Runtime.SessionHistory[i];
                        if (regex.IsMatch(entry))
                        {
                            ConsoleOutput.Writer.WriteLine($"{i + 1,4}: {entry}");
                            found = true;
                        }
                    }

                    if (!found)
                        ConsoleOutput.Writer.WriteLine("(no matching history entries)");
                    return true;
                }

            default:
                ConsoleOutput.Writer.WriteLine($"unknown REPL command ':{command}'. Try :help");
                return true;
        }
    }

    private object? EvalWithDebugger(string expr, string sourceName)
    {
        while (true)
        {
            try
            {
                return Program.Eval(expr, sourceName);
            }

            catch (DebuggerPauseException pause)
            {
                if (!HandleDebuggerPause(pause))
                    return null;
            }
        }
    }

    /// <summary>Lists, adds, or clears breakpoints for this host.</summary>
    public void ConfigureBreakpoints(string argument, TextWriter output)
    {
        if (argument.Length == 0)
        {
            if (Program.Context.Breakpoints.Count == 0)
                output.WriteLine("(no breakpoints)");
            else
                foreach (var breakpoint in Program.Context.GetBreakpointDescriptions())
                    output.WriteLine($"  {breakpoint}");
        }
        else if (argument.Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            Program.Context.ClearBreakpoints();
            output.WriteLine("breakpoints cleared");
        }
        else if (argument.Length > 0 && argument[0] == '-')
        {
            var name = argument[1..].Trim();
            output.WriteLine(Program.Context.RemoveBreakpoint(name)
                ? $"breakpoint removed: {name}"
                : $"breakpoint not found: {name}");
        }
        else
        {
            var separator = argument.IndexOfAny([' ', '\t', '\r', '\n']);
            var name = separator < 0 ? argument : argument[..separator];
            var condition = separator < 0 ? null : argument[(separator + 1)..].Trim();
            if (condition?.StartsWith("if ", StringComparison.OrdinalIgnoreCase) == true)
                condition = condition[3..].Trim();
            Program.Context.AddBreakpoint(name, condition);
            output.WriteLine($"breakpoint added: {name}{(condition is null ? "" : $" if {condition}")}");
        }
    }

    private bool HandleDebuggerPause(DebuggerPauseException pause)
    {
        var context = Program.Context;
        ConsoleOutput.Writer.WriteLine("[debug] paused");
        ConsoleOutput.Writer.WriteLine($"  procedure: {pause.ProcedureName ?? "<procedure>"}");
        ConsoleOutput.Writer.WriteLine($"  source: {pause.Source?.FormatLocation() ?? "<unknown>"}");
        ConsoleOutput.Writer.WriteLine($"  expr: {pause.Expression}");
        if (pause.Locals.Count > 0)
        {
            ConsoleOutput.Writer.WriteLine("  locals:");
            foreach (var local in pause.Locals)
                ConsoleOutput.Writer.WriteLine($"    {local.Name} = {Util.Dump(local.Value)}");
        }

        while (true)
        {
            string? line = Console.IsInputRedirected
                ? null
                : ReadLine.Read("debug> ", "");
            if (line == null)
            {
                context.DebugPaused = false;
                context.ClearDebuggerStep();
                return false;
            }

            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                context.DebugPaused = false;
                context.ClearDebuggerStep();
                return true;
            }

            if (trimmed.StartsWith(':'))
            {
                var command = trimmed.Split([' ', '\t'], 2)[0].ToLowerInvariant();
                switch (command)
                {
                    case ":continue":
                        context.ClearDebuggerStep();
                        context.DebugPaused = false;
                        return true;
                    case ":step":
                        context.ArmDebuggerStep(DebuggerStepMode.Into);
                        context.DebugPaused = false;
                        return true;
                    case ":next":
                        context.ArmDebuggerStep(DebuggerStepMode.Over);
                        context.DebugPaused = false;
                        return true;
                    case ":finish":
                    case ":out":
                        context.ArmDebuggerStep(DebuggerStepMode.Out);
                        context.DebugPaused = false;
                        return true;
                    case ":stop":
                    case ":quit":
                    case ":exit":
                        context.ClearDebuggerStep();
                        context.DebugPaused = false;
                        return false;
                }
                if (TryHandleReplCommand(trimmed))
                    continue;
            }

            switch (trimmed.ToLowerInvariant())
            {
                case "continue":
                case "c":
                    context.DebugPaused = false;
                    context.ClearDebuggerStep();
                    return true;
                case "step":
                case "s":
                    context.ArmDebuggerStep(DebuggerStepMode.Into);
                    context.DebugPaused = false;
                    return true;
                case "next":
                    context.ArmDebuggerStep(DebuggerStepMode.Over);
                    context.DebugPaused = false;
                    return true;
                case "finish":
                case "out":
                    context.ArmDebuggerStep(DebuggerStepMode.Out);
                    context.DebugPaused = false;
                    return true;
                case "backtrace":
                case "bt":
                    if (context.DebugBacktrace.Count == 0)
                        ConsoleOutput.Writer.WriteLine("(no active backtrace)");
                    else
                        for (int i = 0; i < context.DebugBacktrace.Count; i++)
                        {
                            var frame = context.DebugBacktrace[i];
                            ConsoleOutput.Writer.WriteLine($"{i + 1,2}: {frame.ProcedureName} :: {frame.Expression}");
                            if (!string.IsNullOrWhiteSpace(frame.SourceLocation))
                                ConsoleOutput.Writer.WriteLine($"      at {frame.SourceLocation}");
                        }
                    break;
                case "locals":
                case "l":
                    if (context.DebugLocals.Count == 0)
                        ConsoleOutput.Writer.WriteLine("(no locals available)");
                    else
                        foreach (var local in context.DebugLocals)
                            ConsoleOutput.Writer.WriteLine($"  {local.Name} = {Util.Dump(local.Value)}");
                    break;
                case "quit":
                case "q":
                    context.DebugPaused = false;
                    context.ClearDebuggerStep();
                    return false;
                default:
                    ConsoleOutput.Writer.WriteLine("unknown debugger command. Try: continue, step, next, finish, backtrace, locals, or :help");
                    break;
            }
        }
    }

    private static void PrintResult(object? result)
    {
        if (result == null)
            return;
        ConsoleOutput.WriteResult(result);
        ConsoleOutput.Writer.WriteLine();
    }

    private void RunBenchmark(int iterations)
    {
        var cases = new[]
        {
            (Name: "arithmetic", Expression: "(let loop ((i 0) (acc 0)) (if (= i 20000) acc (loop (+ i 1) (+ acc i))))"),
            (Name: "list-build", Expression: "(let loop ((i 0) (xs '())) (if (= i 4000) xs (loop (+ i 1) (cons i xs))))"),
            (Name: "string-join", Expression: "(let loop ((i 0) (acc \"\")) (if (= i 2000) acc (loop (+ i 1) (string-append acc \"x\"))))"),
        };

        ConsoleOutput.Writer.WriteLine($"Benchmark ({iterations} iterations each):");
        foreach (var benchmarkCase in cases)
        {
            var stopwatch = Stopwatch.StartNew();
            for (int i = 0; i < iterations; i++)
            {
                var result = Eval(benchmarkCase.Expression, "<benchmark>");
                _ = result;
            }
            stopwatch.Stop();
            double avgMs = stopwatch.Elapsed.TotalMilliseconds / iterations;
            ConsoleOutput.Writer.WriteLine($"  {benchmarkCase.Name,-12} {stopwatch.Elapsed.TotalMilliseconds:F3} ms total / {avgMs:F3} ms avg");
        }
    }
}
