using Lisp;
using Xunit;

namespace Lisp.Tests;

public sealed class InterpreterTests
{
    private static InterpreterHost CreateHost()
    {
        var host = new InterpreterHost(primitiveProfile: "full");
        host.LoadInitFromBaseDirectory();
        return host;
    }

    [Fact]
    public void ReplCommandsUseIsolatedHostDiagnosticsWithCoreProfile()
    {
        using var output = new StringWriter();
        using var otherOutput = new StringWriter();
        var host = new InterpreterHost(new InterpreterHostOptions { PrimitiveProfile = "core", DiagnosticOutput = output });
        var other = new InterpreterHost(new InterpreterHostOptions { PrimitiveProfile = "core", DiagnosticOutput = otherOutput });
        host.LoadInitFromBaseDirectory();
        other.LoadInitFromBaseDirectory();
        host.Eval("(define (web-only x) (+ x 1))");

        Assert.True(host.ExecuteReplCommand(":doc web-only"));
        Assert.True(host.ExecuteReplCommand(":env web-only"));
        Assert.Contains("(web-only x)", output.ToString());
        Assert.Contains("(define (web-only x)", output.ToString());
        Assert.DoesNotContain("web-only", otherOutput.ToString());
        Assert.True(other.ExecuteReplCommand(":doc web-only"));
        Assert.Contains("not defined", otherOutput.ToString());
    }

    [Fact]
    public void EmbeddedDebuggerContinuesWithoutReplayingSideEffects()
    {
        using var output = new StringWriter();
        var pauses = 0;
        var host = new InterpreterHost(new InterpreterHostOptions
        {
            DiagnosticOutput = output,
            DebuggerPauseHandler = _ => { pauses++; return DebuggerResumeAction.Continue; }
        });
        host.LoadInitFromBaseDirectory();
        host.Eval("(define count 0) (define (target) count)");
        host.ExecuteReplCommand(":break target");
        host.Eval("(debug #t)");

        var result = host.Eval("(begin (set! count (+ count 1)) (target))");

        Assert.Equal(1, result);
        Assert.Equal(1, host.Eval("count"));
        Assert.True(pauses > 0);
    }

    [Fact]
    public async Task WebSessionStepsAndContinuesWithoutReplayingSideEffects()
    {
        var session = new LispSession();
        async Task<SessionResult> Run(string expression) => await session.EvalAsync(expression, false, CancellationToken.None);
        Assert.Null((await Run("(define count 0) (define (target) count)")).Error);
        Assert.Null((await Run(":break target")).Error);
        Assert.Null((await Run("(debug #t)")).Error);

        var result = await Run("(begin (set! count (+ count 1)) (target))");
        Assert.NotNull(result.Pause);
        Assert.Equal(300_000, result.Pause.TimeoutMs);
        var breakpointResult = await session.ResumeAsync(result.Pause.OperationId, "break", CancellationToken.None, "clear");
        Assert.Contains("breakpoints cleared", breakpointResult.Output);
        result = await session.ResumeAsync(result.Pause.OperationId, "step", CancellationToken.None);
        Assert.NotNull(result.Pause);
        for (var i = 0; result.Pause != null && i < 10; i++)
            result = await session.ResumeAsync(result.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Null(result.Pause);
        Assert.Null(result.Error);
        Assert.Equal("1", result.Result);
        Assert.Equal("1", (await Run("count")).Result);
    }

    [Fact]
    public void WebLanguageToolsShareDiagnosticsHoverCompletionsAndOpenBufferDefinitions()
    {
        var session = new LispSession();
        const string definitionUri = "lisp-web://buffer/one/primary";
        const string usageUri = "lisp-web://buffer/two/primary";

        Assert.Empty(session.UpdateLanguageDocument(definitionUri, 1, "(define (square n) (* n n))")!);
        Assert.Empty(session.UpdateLanguageDocument(usageUri, 1, "(square 4)")!);
        Assert.True(session.TryFindLanguageDefinition(usageUri, 0, 3, out var definition));
        Assert.Equal(definitionUri, definition!.Uri);
        Assert.True(session.TryGetLanguageHover(usageUri, 0, 3, out var hover));
        Assert.Contains("(define (square n))", hover!.Contents.Value);

        var completions = session.GetLanguageCompletions(usageUri, 2, "(squ)", 0, 4);
        Assert.Contains(completions!.Items, item => item.Label == "square");

        var diagnostics = session.UpdateLanguageDocument(usageUri, 3, "(+ 1 2))");
        Assert.Contains(diagnostics!, diagnostic => diagnostic.Message.Contains("Unmatched closing delimiter", StringComparison.Ordinal));

        Assert.True(session.CloseLanguageDocument(definitionUri));
        Assert.True(session.TryFindLanguageDefinition(usageUri, 0, 3, out var closedDefinition));
        Assert.Null(closedDefinition);
    }

    [Fact]
    public async Task WebDebuggerStepOverSkipsCalledProcedureBody()
    {
        var session = new LispSession();
        async Task<SessionResult> Run(string expression) => await session.EvalAsync(expression, false, CancellationToken.None);
        Assert.Null((await Run("(define (step-helper) (+ 1 2)) (define (step-target) (begin (step-helper) 44))")).Error);
        Assert.Null((await Run(":break step-target")).Error);
        Assert.Null((await Run("(debug #t)")).Error);

        var result = await Run("(begin (step-target) 99)");
        Assert.NotNull(result.Pause);
        result = await session.ResumeAsync(result.Pause.OperationId, "next", CancellationToken.None);

        Assert.NotNull(result.Pause);
        Assert.Contains("99", result.Pause.Expression);
        Assert.Null(result.Error);
        result = await session.ResumeAsync(result.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Null(result.Error);
        Assert.Null(result.Pause);
        Assert.Equal("99", result.Result);
    }

    [Fact]
    public async Task WebDebuggerStepOutResumesAtCaller()
    {
        var session = new LispSession();
        async Task<SessionResult> Run(string expression) => await session.EvalAsync(expression, false, CancellationToken.None);
        Assert.Null((await Run("(define (step-helper) (+ 1 2)) (define (step-target) (begin (step-helper) 44))")).Error);
        Assert.Null((await Run(":break step-helper")).Error);
        Assert.Null((await Run("(debug #t)")).Error);

        var result = await Run("(begin (step-target) 99)");
        Assert.NotNull(result.Pause);
        result = await session.ResumeAsync(result.Pause.OperationId, "step", CancellationToken.None);
        Assert.NotNull(result.Pause);
        result = await session.ResumeAsync(result.Pause.OperationId, "finish", CancellationToken.None);

        Assert.NotNull(result.Pause);
        Assert.Contains("44", result.Pause.Expression);
        Assert.Null(result.Error);
        result = await session.ResumeAsync(result.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Null(result.Error);
        Assert.Null(result.Pause);
        Assert.Equal("99", result.Result);
    }

    [Fact]
    public async Task WebDebuggerConditionalBreakpointOnlyPausesWhenConditionMatches()
    {
        var session = new LispSession();
        async Task<SessionResult> Run(string expression) => await session.EvalAsync(expression, false, CancellationToken.None);
        Assert.Null((await Run("(define conditional-count 0) (define (conditional-target x) (begin (set! conditional-count (+ conditional-count 1)) x))")).Error);
        Assert.Null((await Run(":break conditional-target (> x 10)")).Error);
        Assert.Contains("if (> x 10)", (await Run(":break")).Output);
        Assert.Null((await Run("(debug #t)")).Error);

        var result = await Run("(conditional-target 5)");
        Assert.Null(result.Error);
        Assert.Null(result.Pause);
        Assert.Equal("5", result.Result);
        Assert.Equal("1", (await Run("conditional-count")).Result);

        result = await Run("(conditional-target 12)");
        Assert.NotNull(result.Pause);
        Assert.Contains("x = 12", string.Join('\n', result.Pause.Locals));
        result = await session.ResumeAsync(result.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Null(result.Error);
        Assert.Equal("12", result.Result);
        Assert.Equal("2", (await Run("conditional-count")).Result);
    }

    [Fact]
    public async Task WebDebuggerWatchesOnlyCapturedLocalsWithoutEvaluatingExpressions()
    {
        var session = new LispSession();
        async Task<SessionResult> Run(string expression) => await session.EvalAsync(expression, false, CancellationToken.None);
        Assert.Null((await Run("(define watch-side-effect 0) (define (watch-target x) x)")).Error);
        Assert.Null((await Run(":break watch-target (> x 0)")).Error);
        Assert.Null((await Run("(debug #t)")).Error);

        var result = await Run("(watch-target 7)");
        Assert.NotNull(result.Pause);
        var watches = await session.ResumeAsync(result.Pause.OperationId, "watch", CancellationToken.None, "x missing (set! watch-side-effect 1)");
        Assert.Contains("x = 7", watches.Output);
        Assert.Contains("missing = <not in current frame>", watches.Output);
        result = await session.ResumeAsync(result.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Null(result.Error);
        Assert.Equal("0", (await Run("watch-side-effect")).Result);
    }

    [Fact]
    public async Task WebDebuggerRejectsSideEffectingBreakpointConditions()
    {
        var session = new LispSession();
        var result = await session.EvalAsync(":break target (set! value 1)", false, CancellationToken.None);

        Assert.Contains("Unsupported breakpoint condition", result.Error);
    }

    [Fact]
    public async Task WebSessionRejectsServerFilePathsAndCanLoadFileContent()
    {
        var session = new LispSession();
        var rejected = await session.EvalAsync(":load secret.ss", false, CancellationToken.None);
        Assert.Contains("choose a local file", rejected.Error);
        var loaded = await session.EvalAsync("(define loaded-value 42)", true, CancellationToken.None, "example.ss");
        Assert.Null(loaded.Error);
        Assert.Equal("42", (await session.EvalAsync("loaded-value", false, CancellationToken.None)).Result);
        var history = await session.EvalAsync(":history /example/", false, CancellationToken.None);
        Assert.Contains(":load example.ss", history.Output);
    }

    [Fact]
    public async Task WebSessionReportsMetricsAndCurrentSymbols()
    {
        var session = new LispSession();
        var result = await session.EvalAsync("(define unique-web-symbol 42)", false, CancellationToken.None);
        Assert.Null(result.Error);
        Assert.NotNull(result.Metrics);
        Assert.True(result.Metrics.ElapsedMs >= 0);
        Assert.True(result.Metrics.ProcessAllocatedBytes >= 0);
        Assert.Contains("unique-web-symbol", session.GetSymbols()!);
        var failed = await session.EvalAsync("missing-unique-web-symbol", false, CancellationToken.None);
        Assert.NotNull(failed.Error);
        Assert.NotNull(failed.Metrics);
    }

    [Fact]
    public async Task WebErrorSuggestionsRecognizeRealUnboundNamesAndArgumentErrors()
    {
        var session = new LispSession();
        await session.EvalAsync("(define unique-web-value 42)", false, CancellationToken.None);
        var unbound = await session.EvalAsync("unique-web-vlue", false, CancellationToken.None);
        Assert.NotNull(unbound.Error);
        var suggestions = session.GetErrorSuggestions(unbound.Error);
        Assert.Contains(suggestions, item => item.Suggestion.Contains("unique-web-value"));
        Assert.Contains(suggestions, item => item.Suggestion.Contains("scope"));

        var arity = await session.EvalAsync("(quote a b)", false, CancellationToken.None);
        Assert.NotNull(arity.Error);
        Assert.Contains(session.GetErrorSuggestions(arity.Error), item => item.Suggestion.Contains("number of arguments")
            && item.Explanation.Contains(":doc"));
    }

    [Fact]
    public async Task WebProfileReturnsNestedFunctionTimingsForVisualization()
    {
        var session = new LispSession();
        async Task<SessionResult> Run(string expression) => await session.EvalAsync(expression, false, CancellationToken.None);
        Assert.Null((await Run("(define (profile-leaf n) (+ n 1)) (define (profile-parent n) (+ (profile-leaf n) 2))")).Error);

        var result = await Run(":profile (profile-parent 5)");

        Assert.Null(result.Error);
        Assert.Contains("profile totals", result.Output);
        Assert.NotNull(result.Profile);
        var topLevel = Assert.Single(result.Profile.Functions);
        Assert.Equal("<top-level>", topLevel.Name);
        var parent = Assert.Single(topLevel.Children, node => node.Name == "profile-parent");
        var leaf = Assert.Single(parent.Children);
        Assert.Equal("profile-leaf", leaf.Name);
        Assert.Equal(1, parent.Calls);
        Assert.Equal(1, leaf.Calls);
        Assert.True(parent.InclusiveMs >= leaf.InclusiveMs);
    }

    [Fact]
    public async Task WebLibraryCatalogDescribesStartupBindingsWithoutChangingSession()
    {
        var session = new LispSession();
        var entries = session.GetLibraryEntries();

        Assert.Contains(entries, entry => entry.Name == "string-append" && entry.Category == "Procedures"
            && entry.Documentation.Contains("string-append") && entry.Documentation.Contains("Example:"));
        Assert.Contains(entries, entry => entry.Name == "define" && entry.Category == "Macros"
            && entry.Documentation.Contains("define"));
        Assert.Contains(entries, entry => entry.Name == "number?" && entry.Category == "Primitives"
            && entry.Documentation.Contains("(number? x)"));
        Assert.All(entries.Where(entry => entry.Category is "Procedures" or "Macros"),
            entry => Assert.Contains(";;", entry.Documentation));
        Assert.All(entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Documentation), entry.Name));
        Assert.Contains(entries, entry => entry.Name == "exact" && entry.Documentation.Contains("inexact->exact"));
        Assert.Contains(entries, entry => entry.Name == "inexact" && entry.Documentation.Contains("exact->inexact"));
        Assert.Contains(entries, entry => entry.Name == "unify" && entry.Documentation.Contains("unify two term trees"));
        Assert.DoesNotContain(entries, entry => entry.Name == "http-get");
        Assert.Null((await session.EvalAsync("(define (user-only x) x)", false, CancellationToken.None)).Error);
        Assert.DoesNotContain(entries, entry => entry.Name == "user-only");
        var history = await session.EvalAsync(":history", false, CancellationToken.None);
        Assert.DoesNotContain(":doc", history.Output);
    }

    [Fact]
    public async Task UnificationDocumentationDoesNotChangeItsResults()
    {
        var session = new LispSession();
        foreach (var expression in new[]
        {
            "(equal? (unify 'x 'y) 'y)",
            "(equal? (unify '(f x (h)) '(f (h) y)) '(f (h) (h)))",
            "(equal? (unify '(f x) '(g x)) \"clash\")",
            "(equal? (unify '(f (g x) y) '(f y x)) \"cycle\")"
        })
        {
            var result = await session.EvalAsync(expression, false, CancellationToken.None);
            Assert.Null(result.Error);
            Assert.Equal("#t", result.Result);
        }
        var doc = await session.EvalAsync(":doc exact", false, CancellationToken.None);
        Assert.Contains("inexact->exact", doc.Output);
    }

    [Fact]
    public void FullProfileLibraryExposesStartupDocumentation()
    {
        var entries = CreateHost().GetLibraryEntries();
        Assert.All(entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Documentation), entry.Name));
        Assert.All(entries.Where(entry => entry.Category is "Procedures" or "Macros"),
            entry => Assert.Contains(";;", entry.Documentation));
    }

    [Fact]
    public async Task StoppingAWebSessionCancelsAnActiveEvaluation()
    {
        var session = new LispSession();
        var evaluation = session.EvalAsync("(let loop ((n 0)) (loop n))", false, CancellationToken.None);
        Assert.Null(session.GetSymbols());
        await Task.Delay(100);
        session.Stop();

        var result = await evaluation.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task WebSessionStopTargetsOnlyTheSpecifiedEvaluation()
    {
        var session = new LispSession();
        var operationId = Guid.NewGuid().ToString("n");
        var evaluation = session.EvalAsync("(let loop ((n 0)) (loop n))", false, CancellationToken.None, operationId: operationId);

        Assert.Equal(operationId, session.GetDebugState().OperationId);
        Assert.False(session.Stop(Guid.NewGuid().ToString("n")));
        Assert.False(evaluation.IsCompleted);
        Assert.True(session.Stop(operationId));
        var result = await evaluation.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("evaluation interrupted by user", result.Error);
        Assert.Null(session.GetDebugState().OperationId);
        Assert.False(session.Stop(operationId));
        Assert.Equal("7", (await session.EvalAsync("7", false, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task WebSessionsKeepCommandOutputAndHistorySeparate()
    {
        var first = new LispSession();
        var second = new LispSession();
        await first.EvalAsync("(define (first-only x) x)", false, CancellationToken.None);
        await second.EvalAsync("(define (second-only x) x)", false, CancellationToken.None);

        var results = await Task.WhenAll(
            first.EvalAsync(":doc first-only", false, CancellationToken.None),
            second.EvalAsync(":doc second-only", false, CancellationToken.None));

        Assert.Contains("first-only", results[0].Output);
        Assert.DoesNotContain("second-only", results[0].Output);
        Assert.Contains("second-only", results[1].Output);
        Assert.DoesNotContain("first-only", results[1].Output);
        var history = await first.EvalAsync(":history /first-only/", false, CancellationToken.None);
        Assert.Contains(":doc first-only", history.Output);
        Assert.DoesNotContain("second-only", history.Output);
        var disassembly = await first.EvalAsync(":disasm first-only compact", false, CancellationToken.None);
        Assert.Null(disassembly.Error);
        Assert.Contains("closure", disassembly.Output);
        var profile = await first.EvalAsync(":profile (+ 1 2)", false, CancellationToken.None);
        Assert.Null(profile.Error);
        Assert.Contains("profile totals", profile.Output);
    }

    [Fact]
    public async Task WebSessionCanRecoverAndResumeAfterRequestCancellation()
    {
        var session = new LispSession();
        await session.EvalAsync("(define (recover-target) 42)", false, CancellationToken.None);
        await session.EvalAsync(":break recover-target", false, CancellationToken.None);
        await session.EvalAsync("(debug #t)", false, CancellationToken.None);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => session.EvalAsync("(recover-target)", false, cancelled.Token));

        DebugState state;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        do
        {
            state = session.GetDebugState();
            if (state.Pause != null) break;
            await Task.Delay(10);
        } while (DateTime.UtcNow < deadline);
        Assert.NotNull(state.Pause);
        var result = await session.ResumeAsync(state.Pause.OperationId, "continue", CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        for (var i = 0; result.Pause != null && i < 10; i++)
            result = await session.ResumeAsync(result.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Null(result.Error);
        Assert.Null(result.Pause);
        Assert.Equal("42", result.Result);
    }

    [Fact]
    public async Task WebDebuggerTimeoutCancelsThePauseAndReleasesTheSession()
    {
        var session = new LispSession(TimeSpan.FromMilliseconds(100));
        await session.EvalAsync("(define (timeout-target) 42)", false, CancellationToken.None);
        await session.EvalAsync(":break timeout-target", false, CancellationToken.None);
        await session.EvalAsync("(debug #t)", false, CancellationToken.None);
        var paused = await session.EvalAsync("(timeout-target)", false, CancellationToken.None);
        Assert.NotNull(paused.Pause);

        var deadline = DateTime.UtcNow.AddSeconds(10);
        DebugState state;
        do
        {
            await Task.Delay(20);
            state = session.GetDebugState();
        } while (state.State != "idle" && DateTime.UtcNow < deadline);
        Assert.True(state.TimedOut);
        Assert.Contains("timed out", state.Result!.Error);
        var completion = await session.ResumeAsync(paused.Pause.OperationId, "continue", CancellationToken.None);
        Assert.Contains("timed out", completion.Error);
        Assert.Equal("7", (await session.EvalAsync("7", false, CancellationToken.None)).Result);
    }

    [Fact]
    public void EvaluatesArithmeticAndTailRecursiveLoop()
    {
        var host = CreateHost();

        var result = host.Eval("(let loop ((i 0) (acc 0)) (if (= i 10000) acc (loop (+ i 1) (+ acc i))))");

        Assert.Equal(49_995_000, result);
    }

    [Theory]
    [InlineData("(if #f 1 2)", "2")]
    [InlineData("(let ((x 2)) ((lambda (y) (+ x y)) 3))", "5")]
    [InlineData("(let loop ((n 10000)) (if (= n 0) n (loop (- n 1))))", "0")]
    [InlineData("(define-syntax compat-list (syntax-rules () ((_ x ...) (list x ...)))) (compat-list 1 2 3)", "(1 2 3)")]
    [InlineData("(+ 2147483647 1)", "2147483648")]
    [InlineData("(/ 1 3)", "1/3")]
    [InlineData("(cons 1 2)", "(1 . 2)")]
    [InlineData("(vector-ref (vector 1 2) 1)", "2")]
    [InlineData("(string-append \"a\" \"b\")", "\"ab\"")]
    [InlineData("(call/cc (lambda (k) (+ 1 (k 42))))", "42")]
    [InlineData("(guard (e (else 'caught)) (raise 'problem))", "caught")]
    [InlineData("(with-exception-handler (lambda (e) 99) (lambda () (+ 1 (raise-continuable 'x))))", "100")]
    [InlineData("(define ht (make-hash-table)) (hash-table-set! ht 'x 42) (hash-table-ref ht 'x)", "42")]
    [InlineData("(define-library (compat sample) (export value) (begin (define value 42))) (import '(only (compat sample) value)) value", "42")]
    public void CompatibilityExamplesMatchDocumentedResults(string expression, string expected)
    {
        Assert.Equal(expected, Util.Dump(CreateHost().Eval(expression)));
    }

    [Theory]
    [InlineData("{ 1 + 2 * 3 }", 7)]
    [InlineData("{1 + (2 * 3)}", 7)]
    [InlineData("{(1 + 2) * 3}", 9)]
    [InlineData("{20 - 8 - 3}", 9)]
    [InlineData("{24 / 3 / 2}", 4)]
    [InlineData("(+ 1 {2 * 3})", 7)]
    [InlineData("{1 + {2 * 3}}", 7)]
    [InlineData("{-2 * (abs -3) + (+ 1 2)}", -3)]
    [InlineData("{((lambda (n) (* n n)) 3) + 1}", 10)]
    [InlineData("{1 + ; comment\n 2}", 3)]
    public void EvaluatesInfixExpressions(string expression, int expected)
    {
        Assert.Equal(expected, CreateHost().Eval(expression));
    }

    [Fact]
    public void InfixExpressionsPreserveSchemeOperandsAndEvaluationOrder()
    {
        var host = CreateHost();
        host.Eval("(define x-y 5) (define count 0) (define (next) (set! count (+ count 1)) count)");

        Assert.Equal("11/2", Util.Dump(host.Eval("{x-y + 1/2}")));
        Assert.Equal(12, host.Eval("{(begin (next)) * 10 + (begin (next))}"));
        Assert.Equal(2, host.Eval("count"));
        Assert.Equal("(+ 1 (* 2 3))", Util.Dump(host.Eval("'{1 + 2 * 3}")));
    }

    [Fact]
    public void ReplInfixRegistersNamedOperatorsWithPrecedencePerHost()
    {
        using var output = new StringWriter();
        var host = new InterpreterHost(new InterpreterHostOptions { DiagnosticOutput = output });
        host.LoadInitFromBaseDirectory();
        var other = CreateHost();
        host.Eval("(define (join a b) (+ (* a 10) b))");

        Assert.True(host.ExecuteReplCommand(":infix join 3"));
        Assert.True(host.ExecuteReplCommand(":infix ** 3"));
        Assert.Equal(47, host.Eval("{1 + 2 join 3 * 2}"));
        Assert.Equal(123, host.Eval("{1 join 2 join 3}"));
        Assert.Equal(46, host.Eval("{(2 join 3) * 2}"));
        Assert.Equal(12, host.Eval("{(join 1 2)}"));
        Assert.Equal(7, host.Eval("(let ((join +)) {3 join 4})"));
        Assert.Equal(243d, Convert.ToDouble(host.Eval("{3 ** 5}")));
        Assert.Equal("(** 3 5)", Util.Dump(host.Eval("'{3 ** 5}")));
        Assert.Throws<LispException>(() => other.Eval("{3 join 5}"));
        Assert.True(host.ExecuteReplCommand(":infix later 3"));
        Assert.Throws<LispException>(() => host.Eval("{1 later 2}"));
        host.Eval("(define (later a b) (- a b))");
        Assert.Equal(-1, host.Eval("{1 later 2}"));
        Assert.Throws<LispException>(() => host.Eval("{1 later}"));

        Assert.True(host.ExecuteReplCommand(":infix join 1"));
        Assert.Equal(15, host.Eval("{1 join 2 + 3}"));
        Assert.True(host.ExecuteReplCommand(":infix + 3"));
        Assert.Equal(9, host.Eval("{1 + 2 * 3}"));
        Assert.Equal(7, other.Eval("{1 + 2 * 3}"));
    }

    [Fact]
    public void ReplInfixRejectsInvalidArgumentsWithoutRegisteringOperators()
    {
        using var output = new StringWriter();
        var host = new InterpreterHost(new InterpreterHostOptions { DiagnosticOutput = output });
        host.LoadInitFromBaseDirectory();

        foreach (var command in new[] { ":infix", ":infix join -1", ":infix join 2147483647",
                     ":infix join invalid", ":infix 123 3", ":infix #b 3", ":infix join 3 extra" })
            Assert.True(host.ExecuteReplCommand(command));

        Assert.Contains("usage: :infix", output.ToString());
        Assert.Contains("operator name must be a Scheme symbol", output.ToString());
        Assert.Throws<LispException>(() => host.Eval("{1 join 2}"));
    }

    [Fact]
    public void NumericLibraryRegistersInfixOperatorsAndEnvShowsPrecedence()
    {
        using var output = new StringWriter();
        var host = new InterpreterHost(new InterpreterHostOptions { DiagnosticOutput = output });
        host.LoadInitFromBaseDirectory();
        var second = CreateHost();

        foreach (var current in new[] { host, second })
        {
            Assert.Equal(243d, Convert.ToDouble(current.Eval("{3 ** 5}")));
            Assert.Equal(8d, Convert.ToDouble(current.Eval("{2 ^ 3}")));
            Assert.Equal(true, current.Eval("{1 + 2 < 2 * 2}"));
            Assert.Equal(true, current.Eval("{3 <= 3}"));
            Assert.Equal(true, current.Eval("{3 = 3}"));
            Assert.Equal(true, current.Eval("{3 <> 4}"));
            Assert.Equal(true, current.Eval("{4 >= 4}"));
            Assert.Equal(true, current.Eval("{4 > 3}"));
        }

        host.ExecuteReplCommand(":infix custom 0");
        host.ExecuteReplCommand(":env");
        Assert.Contains("[infix]     +  precedence 1", output.ToString());
        Assert.Contains("[infix]     **  precedence 3", output.ToString());
        Assert.Contains("[infix]     <  precedence 0", output.ToString());
        Assert.Contains("[infix]     custom  precedence 0", output.ToString());

        output.GetStringBuilder().Clear();
        host.ExecuteReplCommand(":env **");
        Assert.Contains("[infix]     **  precedence 3", output.ToString());
        Assert.DoesNotContain("[infix]     custom", output.ToString());

        output.GetStringBuilder().Clear();
        host.ExecuteReplCommand(":env cus*");
        Assert.Contains("[infix]     custom  precedence 0", output.ToString());
        Assert.DoesNotContain("[infix]     **", output.ToString());
    }

    [Fact]
    public void SchemeInfixRegistrationValidatesArgumentsAndAppliesBeforeNextForm()
    {
        var host = CreateHost();
        Assert.Equal(3, host.Eval("(define (combine a b) (+ a b)) (infix! 'combine 0) {1 combine 2}"));
        Assert.Throws<LispException>(() => host.Eval("(infix! 'combine -1)"));
        Assert.Throws<LispException>(() => host.Eval("(infix! 'combine 2147483647)"));
        Assert.Throws<LispException>(() => host.Eval("(infix! \"combine\" 2)"));
        Assert.Throws<LispException>(() => host.Eval("(infix! 'combine 2 3)"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{1 +}")]
    [InlineData("{1 + 2")]
    [InlineData("{1 + (2 * 3}")]
    [InlineData("{1 + 2 3}")]
    [InlineData("{1+2}")]
    [InlineData("{1 +2}")]
    [InlineData("{1+ 2}")]
    [InlineData("}")]
    public void RejectsMalformedInfixExpressions(string expression)
    {
        Assert.Throws<LispException>(() => Util.Parse(expression, out _));
    }

    [Fact]
    public void ParsesDigitSeparatorsInNumericLiterals()
    {
        var host = CreateHost();

        Assert.Equal(1000, host.Eval("1_000"));
        Assert.Equal(-1000, host.Eval("-1_000"));
        Assert.Equal(8, host.Eval("#b1_000"));
        Assert.Equal(512, host.Eval("#o1_000"));
        Assert.Equal(4096, host.Eval("#x1_000"));
        Assert.Equal(1000.5, host.Eval("1_000.5_0"));
        Assert.Equal(10_000_000_000_000d, host.Eval("1_000e1_0"));
        Assert.Equal("1/2", Util.Dump(host.Eval("1_000/2_000")));
        Assert.Equal("1000.+2000.i", Util.Dump(host.Eval("1_000+2_000i")));
    }

    [Theory]
    [InlineData("(string->number \"10\" 1)")]
    [InlineData("(string->number \"10\" 37)")]
    [InlineData("(string->number \"10\" 2.0)")]
    public void ReturnsFalseForInvalidStringToNumberRadix(string expression)
    {
        var host = CreateHost();

        Assert.False((bool)host.Eval(expression));
    }

    [Fact]
    public void SupportsRadixBounds()
    {
        var host = CreateHost();

        Assert.Equal(2, host.Eval("(string->number \"10\" 2)"));
        Assert.Equal(35, host.Eval("(string->number \"z\" 36)"));
        Assert.Equal("z", host.Eval("(number->string 35 36)"));
    }

    [Theory]
    [InlineData("(number->string 10 1)")]
    [InlineData("(number->string 10 37)")]
    [InlineData("(number->string 10 2.0)")]
    public void RejectsInvalidNumberToStringRadix(string expression)
    {
        var host = CreateHost();

        Assert.Throws<RaiseException>(() => host.Eval(expression));
    }

    [Fact]
    public void PreservesNumericTypesAcrossReaderPrinterRoundTrips()
    {
        var host = CreateHost();
        (string Expression, bool Exact)[] cases =
        [
            ("0", true),
            ("-2147483648", true),
            ("2147483648", true),
            ("-9223372036854775809", true),
            ("1/3", true),
            ("0.1", false),
            ("3+4i", false),
            ("-2.5i", false),
            ("+inf.0", false),
            ("-inf.0", false),
            ("+nan.0", false)
        ];

        foreach (var (expression, exact) in cases)
        {
            var printed = Util.Dump(host.Eval(expression));
            var reparsed = host.Eval(printed);

            Assert.Equal(printed, Util.Dump(reparsed));
            Assert.Equal(exact, host.Eval($"(exact? {printed})"));
        }
    }

    [Fact]
    public void PreservesExactRationalIdentitiesAcrossSmallIntegerRange()
    {
        var host = CreateHost();

        for (int numerator = -8; numerator <= 8; numerator++)
        {
            for (int denominator = 1; denominator <= 8; denominator++)
            {
                var expression =
                    $"(let ((x (/ {numerator} {denominator}))) " +
                    $"(and (exact? x) (= (+ x (- x)) 0) (= (* x {denominator}) {numerator})))";

                Assert.True((bool)host.Eval(expression), expression);
            }
        }
    }

    [Fact]
    public void ExposesCommonMathematicalConstants()
    {
        var host = CreateHost();

        Assert.Equal(host.Eval("PI"), host.Eval("pi"));
        Assert.Equal(host.Eval("E"), host.Eval("e"));
        Assert.Equal(host.Eval("PHI"), host.Eval("phi"));
        Assert.Equal(Math.Tau, host.Eval("TAU"));
        Assert.Equal(Math.Tau, host.Eval("tau"));
        Assert.Equal(Math.Sqrt(2), host.Eval("SQRT2"));
        Assert.Equal(Math.Sqrt(2), host.Eval("sqrt2"));
        Assert.Equal(Math.Sqrt(3), host.Eval("SQRT3"));
        Assert.Equal(Math.Sqrt(3), host.Eval("sqrt3"));
        Assert.Equal(Math.Log(2), host.Eval("LN2"));
        Assert.Equal(Math.Log(2), host.Eval("ln2"));
        Assert.Equal(Math.Log(10), host.Eval("LN10"));
        Assert.Equal(Math.Log(10), host.Eval("ln10"));
    }

    [Fact]
    public void CanOmitQuotesAroundStringsWhenDumping()
    {
        var value = new Pair("hello", new Pair("world"));

        Assert.Equal("(\"hello\" \"world\")", Util.Dump(value));
        Assert.Equal("(hello world)", Util.Dump(value, quoteStrings: false));
        Assert.Equal("(hello world)", Util.PrettyPrint(value, quoteStrings: false));
    }

    [Fact]
    public void EscapesStringsSoDumpedValuesCanBeReadBack()
    {
        var host = CreateHost();
        const string value = "a\n\"b\"\\c\0\a\b\r\t\u007f";
        var printed = Util.Dump((object)value);

        Assert.Equal("\"a\\n\\\"b\\\"\\\\c\\0\\a\\b\\r\\t\\x7f;\"", printed);
        Assert.Equal(value, host.Eval(printed));
    }

    [Fact]
    public void CanToggleStringQuotesFromScheme()
    {
        var host = CreateHost();
        bool original = ConsoleOutput.QuoteStrings;

        try
        {
            host.Eval("(print-string-quotes #f)");
            Assert.False(ConsoleOutput.QuoteStrings);

            host.Eval("(print-string-quotes #t)");
            Assert.True(ConsoleOutput.QuoteStrings);
        }
        finally
        {
            ConsoleOutput.QuoteStrings = original;
        }
    }

    [Fact]
    public void DisassemblyReportsNetStackEffects()
    {
        var host = CreateHost();
        host.Eval("(define (disasm-stack-effects f x) (define y 1) (set! y (+ y 1)) (+ (f x) y))");
        host.Eval("(define (disasm-tail-effects f x) (f x))");
        host.Eval("(define (disasm-prim-list-effects xs) (+ ,@xs))");
        host.Eval("(define (disasm-call-list-effects f xs) (+ 1 (f ,@xs)))");
        host.Eval("(define (disasm-tail-list-effects f xs) (f ,@xs))");
        var originalOut = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);
            host.Eval("(disasm disasm-stack-effects 'full)");
            host.Eval("(disasm disasm-tail-effects 'full)");
            host.Eval("(disasm disasm-prim-list-effects 'full)");
            host.Eval("(disasm disasm-call-list-effects 'full)");
            host.Eval("(disasm disasm-tail-list-effects 'full)");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        var instructions = output.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length >= 3 && int.TryParse(fields[0], out _))
            .ToArray();

        Assert.Equal("0", instructions.Single(fields => fields[1] == "define-var")[2]);
        Assert.Equal("0", instructions.Single(fields => fields[1] == "store-var")[2]);
        Assert.Contains(instructions, fields => fields[1] == "prim" && fields[2] == "-1");
        Assert.Contains(instructions, fields => fields[1] == "call" && fields[2] == "-1");
        Assert.Contains(instructions, fields => fields[1] == "tail-call" && fields[2] == "-1");
        Assert.Contains(instructions, fields => fields[1] == "prim-list" && fields[2] == "0");
        Assert.Contains(instructions, fields => fields[1] == "call-list" && fields[2] == "-1");
        Assert.Contains(instructions, fields => fields[1] == "tail-call-list" && fields[2] == "-1");
    }

    [Fact]
    public void DisassemblyShowsShortDescriptionsForPrimitiveBindingsAndInstructions()
    {
        var host = CreateHost();
        host.Eval("(define (disasm-described-add x y) (+ x y))");
        host.Eval("(define (disasm-described-tail f x) (f x))");
        var originalOut = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);
            host.Eval("(disasm +)");
            host.Eval("(disasm disasm-described-add 'full)");
            host.Eval("(disasm disasm-described-tail 'full)");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(lines, line => line.Contains("built-in primitive: +", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Sum of all arguments", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("prim=+/2", StringComparison.Ordinal)
            && line.Contains("Sum of all arguments", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("tail-call", StringComparison.Ordinal)
            && line.Contains("reuses frame", StringComparison.Ordinal));
    }

    [Fact]
    public void DisassemblyExplainsControlFlowAndCallStackBehavior()
    {
        var host = CreateHost();
        host.Eval("(define (disasm-control-flow x) (if x 1 2))");
        host.Eval("(define (disasm-call-detail f x) (+ (f x) 1))");
        var originalOut = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);
            host.Eval("(disasm disasm-control-flow 'full)");
            host.Eval("(disasm disasm-call-detail 'full)");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(lines, line => line.Contains("B0000:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("false->B", StringComparison.Ordinal)
            && line.Contains("fallthrough->B", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("target=exit", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("call", StringComparison.Ordinal)
            && line.Contains("Consume callee + 1 arg; push result.", StringComparison.Ordinal));
    }

    [Fact]
    public void DisassemblyInstructionProfilingIsOptInAndResettable()
    {
        var host = CreateHost();
        host.Eval("(define (disasm-profile-target n) (+ n 1))");
        var originalOut = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);
            host.Eval("(disasm disasm-profile-target 'full)");
            Assert.DoesNotContain("profile: exec=", output.ToString());

            host.Eval("(disasm-profile #t)");
            host.Eval("(disasm-profile-target 10)");
            host.Eval("(disasm-profile #f)");
            host.Eval("(disasm disasm-profile-target 'full)");
            Assert.Contains(output.ToString().Split(Environment.NewLine),
                line => line.Contains("prim=+/2", StringComparison.Ordinal)
                    && line.Contains("profile: exec=1", StringComparison.Ordinal)
                    && line.Contains("total=", StringComparison.Ordinal));

            host.Eval("(disasm-profile 'reset)");
            output.GetStringBuilder().Clear();
            host.Eval("(disasm disasm-profile-target 'full)");
            Assert.DoesNotContain("profile: exec=", output.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void DisassemblyShowsOperandStackDepthAtEachInstruction()
    {
        var host = CreateHost();
        host.Eval("(define (disasm-depth f x) (+ (f x) 1))");
        host.Eval("(define (disasm-depth-branch x) (if x 1 2))");
        var originalOut = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);
            host.Eval("(disasm disasm-depth 'full)");
            host.Eval("(disasm disasm-depth-branch 'full)");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        var instructions = output.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length >= 4 && int.TryParse(fields[0], out _))
            .ToArray();

        Assert.Equal(["0", "1", "2", "1", "2", "1"], instructions.Take(6).Select(fields => fields[3]));
        Assert.Equal(["0", "1", "0", "1", "--", "0", "1"], instructions.Skip(6).Select(fields => fields[3]));
    }

    [Fact]
    public void ParsesInclusiveIntegerRangeListLiterals()
    {
        var host = CreateHost();

        Assert.Equal("(1 2 3 4 5 6 7 8 9 10)", Util.Dump(host.Eval("[1..10]")));
        Assert.Equal("(-3 -2 -1 0 1)", Util.Dump(host.Eval("[ -3 .. 1 ]")));
        Assert.Equal("(5)", Util.Dump(host.Eval("[5..5]")));
        Assert.Equal("()", Util.Dump(host.Eval("[5..3]")));
        Assert.Equal("(2147483647 2147483648)", Util.Dump(host.Eval("[2147483647..2147483648]")));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[1]")]
    [InlineData("[1...3]")]
    [InlineData("[1.5..3]")]
    [InlineData("[1..]")]
    public void RejectsMalformedRangeListLiterals(string expression)
    {
        var host = CreateHost();

        Assert.Throws<LispException>(() => host.Eval(expression));
    }

    [Fact]
    public void BuildsRangesWithPositiveAndNegativeSteps()
    {
        var host = CreateHost();

        Assert.Equal("(1 4 7 10)", Util.Dump(host.Eval("(range-step 1 10 3)")));
        Assert.Equal("(10 7 4 1)", Util.Dump(host.Eval("(range-step 10 1 -3)")));
        Assert.Equal("()", Util.Dump(host.Eval("(range-step 10 1 2)")));
        Assert.Equal("(5)", Util.Dump(host.Eval("(range-step 5 5 -1)")));
        Assert.Throws<RaiseException>(() => host.Eval("(range-step 1 10 0)"));
    }

    [Fact]
    public void PreservesStateAcrossHostEvaluations()
    {
        var host = CreateHost();

        host.Eval("(define embedded-value 41)");

        Assert.Equal(42, host.Eval("(+ embedded-value 1)"));
    }

    [Fact]
    public void ConfiguresHostFromOptions()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lisp-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var initPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "init.ss");
        var appPath = Path.Combine(directory, "app.ss");
        var output = new StringWriter();

        try
        {
            File.WriteAllText(appPath, "(define configured-value 41)");
            var host = new InterpreterHost(new InterpreterHostOptions
            {
                PrimitiveProfile = "full",
                InitPath = initPath,
                LibraryPaths = [directory],
                StartupMessagesEnabled = true,
                Output = output,
                DefaultSourceName = "<configured-host>"
            });

            Assert.Equal("configured-value", Util.Dump(host.EvalFile(appPath)));
            Assert.Equal(42, host.Eval("(+ configured-value 1)"));
            Assert.Contains("configured-host", Assert.Throws<LispException>(() => host.Eval("(DEFINE)"))!.SchemeSource?.SourceName);
            Assert.Same(output, host.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void KeepsSeparateHostsIndependent()
    {
        var first = CreateHost();
        var second = CreateHost();

        first.Eval("(define embedded-value 41)");

        Assert.Equal(42, first.Eval("(+ embedded-value 1)"));
        var exception = Assert.Throws<LispException>(() => second.Eval("embedded-value"));
        Assert.Contains("embedded-value", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EvaluatesFilesWithTheirSourcePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lisp-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var filePath = Path.Combine(directory, "embedded.ss");

        try
        {
            File.WriteAllText(filePath, "(DEFINE)");
            var host = CreateHost();

            var exception = Assert.Throws<LispException>(() => host.EvalFile(filePath));

            Assert.Equal(filePath, exception.SchemeSource?.SourceName);
            Assert.Contains("define", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ResolvesRelativeLoadsFromTheEvaluatedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lisp-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var childPath = Path.Combine(directory, "child.ss");
        var parentPath = Path.Combine(directory, "parent.ss");

        try
        {
            File.WriteAllText(childPath, "(define loaded-from-child 41)");
            File.WriteAllText(parentPath, "(load \"child.ss\") (+ loaded-from-child 1)");
            var host = CreateHost();

            Assert.Equal(42, host.EvalFile(parentPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task CancelsLongRunningEvaluationAndAllowsHostReuse()
    {
        var host = CreateHost();
        using var cancellation = new CancellationTokenSource();
        var evaluation = Task.Run(() => host.Eval("(let loop ((n 0)) (loop n))", cancellation.Token));

        cancellation.Cancel();

        await Assert.ThrowsAsync<UserInterruptException>(() => evaluation);
        Assert.Equal(42, host.Eval("(+ 40 2)"));
    }

    [Fact]
    public async Task RejectsConcurrentEvaluationOnOneHost()
    {
        var host = CreateHost();

        var first = Task.Run(() => host.Eval(
            "(begin (call-static 'System.Threading.Thread 'Sleep 100) 41)",
            "<first>"));
        await Task.Delay(10);

        var second = Task.Run(() => Record.Exception(() => host.Eval("42", "<second>")));
        var exception = await second;

        Assert.NotNull(exception);
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("evaluated concurrently", exception.Message, StringComparison.Ordinal);
        Assert.Equal(41, await first);
    }

    [Fact]
    public void KeepsInterpreterStateIsolated()
    {
        Assert.True(RuntimeIsolationChecks.RuntimeStateIsIsolated());
        Assert.True(RuntimeIsolationChecks.MacroTablesAreIsolated());
        Assert.True(RuntimeIsolationChecks.ModuleTablesAreIsolated());
        Assert.True(RuntimeIsolationChecks.MacroDocCommentsAreIsolated());
    }

    [Fact]
    public void ReportsMalformedFormsAsSchemeErrors()
    {
        Assert.True(RuntimeIsolationChecks.MalformedSpecialFormsReportSchemeErrors());
        Assert.True(RuntimeIsolationChecks.InvalidIfReportsSourceLocation());
        Assert.True(RuntimeIsolationChecks.InvalidDefineReportsSourceLocation());
    }

    [Fact]
    public void KeepsOrdinaryListsDistinctFromMultipleValues()
    {
        var host = CreateHost();

        var result = host.Eval("(call-with-values (lambda () '(1 2)) (lambda (value) (list 'one value)))");

        Assert.Equal("(one (1 2))", Util.Dump(result));
    }

    [Fact]
    public void PreservesZeroAndMultipleValues()
    {
        var host = CreateHost();

        Assert.Equal("()", Util.Dump(host.Eval("(call-with-values (lambda () (values)) list)")));
        Assert.Equal("(1 2 3)", Util.Dump(host.Eval("(call-with-values (lambda () (values 1 2 3)) list)")));
    }

    [Fact]
    public void DoesNotTreatLegacySentinelShapedListsAsMultipleValues()
    {
        var host = CreateHost();

        var result = host.Eval("(call-with-values (lambda () (cons '*multiple-values* '(1 2))) (lambda (value) value))");

        Assert.Equal("(*multiple-values* 1 2)", Util.Dump(result));
    }

    [Fact]
    public void RejectsInvalidCallWithValuesArity()
    {
        var host = CreateHost();

        var exception = Assert.Throws<LispException>(() => host.Eval("(call-with-values (lambda () 1))"));

        Assert.Contains("call-with-values: expected 2 arguments", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RaiseContinuableResumesAtTheCallSiteWithTheHandlersResult()
    {
        var host = CreateHost();

        var result = host.Eval(
            "(with-exception-handler (lambda (e) 99) (lambda () (+ 1 (+ 10 (raise-continuable 'x)))))");

        Assert.Equal(110, result);
    }

    [Fact]
    public void RaiseContinuableEscapesToTheNextOuterHandlerWhenAHandlerRaisesAgain()
    {
        var host = CreateHost();

        var result = host.Eval(
            "(let ((log '())) " +
            "  (with-exception-handler " +
            "    (lambda (e) (set! log (append log (list 'outer))) 'outer-handled) " +
            "    (lambda () " +
            "      (with-exception-handler " +
            "        (lambda (e) (set! log (append log (list 'inner))) (raise-continuable 'again)) " +
            "        (lambda () (raise-continuable 'first))))) " +
            "  log)");

        Assert.Equal("(inner outer)", Util.Dump(result));
    }

    [Fact]
    public void RaiseContinuableWithNoHandlerIsCatchableByTry()
    {
        var host = CreateHost();

        var result = host.Eval("(try (raise-continuable 'oops) 'caught)");

        Assert.Equal("caught", Util.Dump(result));
    }

    [Fact]
    public void EnvDisplaysMacrosAndAppliesItsFilterToThem()
    {
        var host = CreateHost();
        host.Eval("(define-syntax env-test-macro (syntax-rules () ((_ x) x)))");
        host.Eval("(define-syntax env-other-macro (syntax-rules () ((_ x) x)))");
        var originalOut = Console.Out;
        using var output = new StringWriter();

        try
        {
            Console.SetOut(output);
            host.Eval("(env \"env-test-macro\")");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        Assert.Contains("(define-syntax env-test-macro", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("(define-syntax env-other-macro", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void KeepsExceptionHandlerStackIsolated()
    {
        Assert.True(RuntimeIsolationChecks.ExceptionHandlerStackIsIsolated());
    }

    [Theory]
    [InlineData("(+ 1 2)", 3)]
    [InlineData("(car (let ((xs '(2 3 4))) `(1 ,@xs 5)))", 1)]
    [InlineData("(let-syntax ((twice (syntax-rules () ((_ x) (+ x x))))) (twice 21))", 42)]
    [InlineData("(let ((x 20)) (eval '(+ x 22)))", 42)]
    public void RepresentativeWorkloadsStayOnTheVm(string expression, int expected)
    {
        var host = CreateHost();
        host.Eval("(call-static 'Lisp.Program 'ResetTotals)");

        var result = host.Eval(expression);
        var emits = Convert.ToInt64(host.Eval("(call-static 'Lisp.Program 'GetTotalInterpEmits)"));
        var executions = Convert.ToInt64(host.Eval("(call-static 'Lisp.Program 'GetTotalInterpExecs)"));
        var treeWalkCalls = Convert.ToInt64(host.Eval("(call-static 'Lisp.Program 'GetTotalTreeWalkCalls)"));

        Assert.Equal(expected, result);
        Assert.Equal(0, emits);
        Assert.Equal(0, executions);
        Assert.Equal(0, treeWalkCalls);
    }
}
