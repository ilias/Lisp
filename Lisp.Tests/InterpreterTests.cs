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
    public void EvaluatesArithmeticAndTailRecursiveLoop()
    {
        var host = CreateHost();

        var result = host.Eval("(let loop ((i 0) (acc 0)) (if (= i 10000) acc (loop (+ i 1) (+ acc i))))");

        Assert.Equal(49_995_000, result);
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
        var evaluation = Task.Run(() => host.Eval("(let loop () (loop))", cancellation.Token));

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

        Assert.Contains("(macro env-test-macro)", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("(macro env-other-macro)", output.ToString(), StringComparison.Ordinal);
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
