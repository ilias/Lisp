using System.Text;
using System.Text.Json;
using Lisp;
using Lisp.LanguageServer;
using Xunit;

namespace Lisp.Tests;

public sealed class LanguageServerTests
{
    private static InterpreterHost CreateHost()
    {
        var host = new InterpreterHost(new InterpreterHostOptions
        {
            PrimitiveProfile = "full",
            Output = TextWriter.Null,
            Error = TextWriter.Null,
            DiagnosticOutput = TextWriter.Null
        });
        host.LoadInitFromBaseDirectory();
        return host;
    }

    [Fact]
    public void ReplDoubleTabListsSessionMatchesWithoutChangingInput()
    {
        var host = CreateHost();
        host.Eval("(define set-custom-value 1)");
        var completion = new ReplCompletion(host);
        var editor = new ReplLineEditor([], (text, cursor) => completion.Find("", text, cursor));
        foreach (char ch in "(set-") editor.HandleKey(Key(ch));

        Assert.Empty(editor.HandleKey(Tab()));
        var matches = editor.HandleKey(Tab());

        Assert.Contains("set-of", matches);
        Assert.Contains("set-custom-value", matches);
        Assert.Equal("(set-", editor.Text);
        Assert.Equal(5, editor.Cursor);

        editor.HandleKey(new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false));
        Assert.Empty(editor.HandleKey(Tab()));
    }

    [Fact]
    public void ReplTabCompletesUniqueMatchAtCursorAndPreservesSuffix()
    {
        var host = CreateHost();
        host.Eval("(define unique-completion-name 1)");
        var completion = new ReplCompletion(host);
        var editor = new ReplLineEditor([], (text, cursor) => completion.Find("", text, cursor));
        foreach (char ch in "(unique-comp)") editor.HandleKey(Key(ch));
        editor.HandleKey(new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false));

        Assert.Empty(editor.HandleKey(Tab()));
        Assert.Equal("(unique-completion-name)", editor.Text);
        Assert.Equal(editor.Text.Length - 1, editor.Cursor);
    }

    [Fact]
    public void ReplCompletionUsesContinuationContextAndIgnoresEmptyPrefixes()
    {
        var completion = new ReplCompletion(CreateHost());
        var (start, matches) = completion.Find("(define buffer-name 1)\n", "(buffer-", 8);
        Assert.Equal(1, start);
        Assert.Contains("buffer-name", matches);
        Assert.Empty(completion.Find("", "(", 1).Matches);
    }

    [Fact]
    public void ReplCompletionDoesNotTruncateLargeMatchLists()
    {
        var host = CreateHost();
        for (int i = 0; i < 105; i++)
            host.Eval($"(define repl-completion-test-{i} {i})");

        var completion = new ReplCompletion(host);
        Assert.Equal(105, completion.Find("", "repl-completion-test-", 21).Matches.Length);
    }

    [Fact]
    public void ReplEditingResetsDoubleTabAndPreservesHistoryDraft()
    {
        var editor = new ReplLineEditor(["previous"], (_, _) => (0, ["first", "second"]));
        editor.HandleKey(Key('x'));
        Assert.Empty(editor.HandleKey(Tab()));
        editor.HandleKey(Key('y'));
        editor.HandleKey(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, false, false, false));
        Assert.Empty(editor.HandleKey(Tab()));
        Assert.Equal(2, editor.HandleKey(Tab()).Length);
        editor.HandleKey(new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false));
        Assert.Equal("previous", editor.Text);
        editor.HandleKey(new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false));
        Assert.Equal("x", editor.Text);
        Assert.Equal(1, editor.Cursor);
    }

    [Fact]
    public void ReplCompletionMenuNavigatesAcceptsAndPreservesSuffix()
    {
        var editor = new ReplLineEditor([], (_, _) => (1, ["alpha", "alphabet"]));
        foreach (char ch in "(al)") editor.HandleKey(Key(ch));
        editor.HandleKey(Special(ConsoleKey.LeftArrow));
        editor.HandleKey(Tab());
        var menu = new ReplCompletionMenu(editor.HandleKey(Tab()));

        Assert.Equal(ReplMenuAction.Continue, menu.HandleKey(Special(ConsoleKey.DownArrow)));
        Assert.Equal("alphabet", menu.Selected);
        Assert.Equal(ReplMenuAction.Accept, menu.HandleKey(Special(ConsoleKey.Enter)));
        editor.AcceptCompletion(menu.Selected);
        Assert.Equal("(alphabet)", editor.Text);
        Assert.Equal(editor.Text.Length - 1, editor.Cursor);
        Assert.Equal(ReplMenuAction.Cancel, menu.HandleKey(Special(ConsoleKey.Escape)));
        Assert.Equal(ReplMenuAction.Forward, menu.HandleKey(Key('x')));
    }

    [Fact]
    public void ReplCompletesCommandsAndLoadPathsWithSpaces()
    {
        var completion = new ReplCompletion(CreateHost());
        Assert.Contains(":help", completion.Find("", ":he", 3).Matches);
        Assert.Contains(":history", completion.Find("", ":hi", 3).Matches);
        string directory = Path.Combine(Path.GetTempPath(), $"lisp-completion-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "my file.ss");
        string nested = Path.Combine(directory, "my folder");
        try
        {
            File.WriteAllText(file, "");
            Directory.CreateDirectory(nested);
            string input = ":load " + Path.Combine(directory, "my ");
            var (start, matches) = completion.Find("", input, input.Length);
            Assert.Equal(6, start);
            Assert.Contains(file, matches);
            Assert.Contains(nested + Path.DirectorySeparatorChar, matches);
            string missing = ":load " + Path.Combine(directory, "missing", "x");
            Assert.Empty(completion.Find("", missing, missing.Length).Matches);
        }
        finally
        {
            File.Delete(file);
            Directory.Delete(nested);
            Directory.Delete(directory);
        }
    }

    [Fact]
    public void ReplDocumentationUsesSymbolAtCursor()
    {
        var completion = new ReplCompletion(CreateHost());
        Assert.Contains("first element", completion.Documentation("", "(car '(1))", 3));
        Assert.Contains("No documentation", completion.Documentation("", "(unknown-name)", 5));
    }

    [Fact]
    public void ReplReverseHistorySearchFindsOlderMatchesAndHandlesNoMatch()
    {
        var search = new ReplHistorySearch(["(display 1)", "(+ 2 3)", "(display 4)"]);
        foreach (char ch in "display") search.Append(ch);
        Assert.Equal("(display 4)", search.Match);
        search.Previous();
        Assert.Equal("(display 1)", search.Match);
        search.Append('z');
        Assert.Null(search.Match);
        search.Backspace();
        Assert.Equal("(display 4)", search.Match);
    }

    [Fact]
    public void ReplParenthesisAssistanceIgnoresStringsCommentsAndCharacters()
    {
        const string input = "(list \"(\" #\\) #| ( #| ) |# ) |# (x))";
        var pair = ReplSyntax.MatchingPair(input, input.Length);
        Assert.NotNull(pair);
        Assert.Equal((input.Length - 1, 0), pair.Value);
        Assert.Null(ReplSyntax.MatchingPair(input, input.IndexOf('"') + 2));
        Assert.Equal(2, ReplSyntax.Indentation("(list \"(\" #\\) ; (\n"));
        Assert.Equal(0, ReplSyntax.Indentation("(display \"unfinished\n"));
        Assert.Equal(0, ReplSyntax.Indentation("(list #| unfinished\n"));
        Assert.Equal(4, ReplSyntax.Indentation("(let ((x 1))\n  (display x\n"));
    }

    [Fact]
    public void ReplMultilineNavigationAndUndoRedoPreserveTextElements()
    {
        var editor = new ReplLineEditor([], (_, _) => (0, []));
        editor.InsertText("(first\n  \U0001F600e\u0301)");
        editor.HandleKey(Special(ConsoleKey.LeftArrow));
        editor.HandleKey(Special(ConsoleKey.Backspace));
        Assert.Equal("(first\n  \U0001F600)", editor.Text);
        editor.HandleKey(Control(ConsoleKey.Z));
        Assert.Equal("(first\n  \U0001F600e\u0301)", editor.Text);
        editor.HandleKey(Control(ConsoleKey.Y));
        Assert.Equal("(first\n  \U0001F600)", editor.Text);
        editor.HandleKey(Special(ConsoleKey.UpArrow));
        Assert.Equal(3, editor.Cursor);
        editor.HandleKey(Special(ConsoleKey.DownArrow));
        Assert.Equal(editor.Text.Length - 1, editor.Cursor);
    }

    [Fact]
    public void ReplUndoRestoresPastedInputAndClearsRedoAfterNewEdit()
    {
        var editor = new ReplLineEditor([], (_, _) => (0, []));
        editor.InsertText("(+ 1 2)\n(+ 3 4)");
        editor.HandleKey(Control(ConsoleKey.Z));
        Assert.Equal("", editor.Text);
        editor.HandleKey(Control(ConsoleKey.Y));
        Assert.Equal("(+ 1 2)\n(+ 3 4)", editor.Text);
        editor.HandleKey(Control(ConsoleKey.Z));
        editor.InsertText("x");
        editor.HandleKey(Control(ConsoleKey.Y));
        Assert.Equal("x", editor.Text);
    }

    [Fact]
    public void ReplUndoDoesNotLeaveHalfOfATypedSurrogatePair()
    {
        var editor = new ReplLineEditor([], (_, _) => (0, []));
        editor.HandleKey(Key('\ud83d'));
        editor.HandleKey(Key('\ude00'));
        Assert.Equal("\U0001F600", editor.Text);
        editor.HandleKey(Control(ConsoleKey.Z));
        Assert.Empty(editor.Text);
        editor.HandleKey(Control(ConsoleKey.Y));
        Assert.Equal("\U0001F600", editor.Text);
    }

    [Fact]
    public void ReplLayoutMeasuresUnicodeAndHighlightsAcrossLines()
    {
        const string input = "(\u4e2d\U0001F600e\u0301\nx)";
        var layout = ReplLayout.Create(input, input.Length, null, 20, 6);
        Assert.Equal((1, 9), layout.Caret);
        Assert.Contains(layout.Rows[0].Segments, segment => segment.Text == "(" && segment.Color == ConsoleColor.Cyan);
        Assert.Contains(layout.Rows[1].Segments, segment => segment.Text == ")" && segment.Color == ConsoleColor.Cyan);

        var wrapped = ReplLayout.Create("abcdefghij", 10, null, 10, 0);
        Assert.Equal((1, 1), wrapped.End);
        var tabbed = ReplLayout.Create("X\tY", 3, null, 20, 0);
        Assert.Equal((0, 9), tabbed.End);
        var control = ReplLayout.Create("\u001b", 1, null, 20, 0);
        Assert.Equal("^[", Assert.Single(control.Rows[0].Segments).Text);
    }

    [Fact]
    public void ReplCompletesAndShowsSignaturesAcrossMultipleLines()
    {
        var host = CreateHost();
        host.Eval("(define (repl-signature-example value other) value)");
        var completion = new ReplCompletion(host);
        const string input = "(begin\n  (repl-signature-exa";
        var matches = completion.Find("", input, input.Length);
        Assert.Equal(input.LastIndexOf("repl", StringComparison.Ordinal), matches.Start);
        Assert.Contains("repl-signature-example", matches.Matches);

        const string call = "(begin\n  (repl-signature-example 1 ";
        Assert.Contains("value", completion.Signature("", call, call.Length));
        Assert.Contains("car", completion.Signature("", "(car ", 5));
        Assert.Null(completion.Signature("", "(car \"unclosed", 14));
        Assert.Null(completion.Signature("", "(car ; comment", 14));
        Assert.Null(completion.Signature("", "'(car ", 6));
    }

    [Fact]
    public void ReplBracketedPastePreservesMultilineInputAndFollowingKeys()
    {
        var keys = new Queue<ConsoleKeyInfo>(
            "\u001b[200~(+ 1 2)\r\n(+ 3 4)\u001b[201~".Select(PasteKey).Append(Special(ConsoleKey.Enter)));
        var paste = new ReplPasteInput(() => keys.Dequeue(), () => keys.Count > 0);
        Assert.True(paste.IsStart(paste.ReadKey()));
        var result = paste.ReadPaste(false);
        Assert.Equal("(+ 1 2)\n(+ 3 4)", result.Text);
        Assert.False(result.UnsupportedInput);
        Assert.Equal(ConsoleKey.Enter, paste.ReadKey().Key);
    }

    [Fact]
    public void ReplPastePreservesFailedMarkerInputAndReportsUnsupportedKeys()
    {
        var keys = new Queue<ConsoleKeyInfo>("\u001b[20x".Select(PasteKey));
        var paste = new ReplPasteInput(() => keys.Dequeue(), () => keys.Count > 0);
        Assert.False(paste.IsStart(paste.ReadKey()));
        Assert.Equal("[20x", new string(Enumerable.Range(0, 4).Select(_ => paste.ReadKey().KeyChar).ToArray()));

        keys = new Queue<ConsoleKeyInfo>([PasteKey('x'), Special(ConsoleKey.LeftArrow), Special(ConsoleKey.F2)]);
        paste = new ReplPasteInput(() => keys.Dequeue(), () => keys.Count > 0);
        var result = paste.ReadPaste(true);
        Assert.Equal("x", result.Text);
        Assert.True(result.UnsupportedInput);
    }

    private static ConsoleKeyInfo PasteKey(char ch) =>
        new(ch, ch switch { '\u001b' => ConsoleKey.Escape, '\r' or '\n' => ConsoleKey.Enter, '\t' => ConsoleKey.Tab, _ => ConsoleKey.A },
            false, false, false);

    private static ConsoleKeyInfo Control(ConsoleKey key) =>
        new('\0', key, false, false, true);

    private static ConsoleKeyInfo Special(ConsoleKey key) =>
        new('\0', key, false, false, false);

    private static ConsoleKeyInfo Key(char ch) =>
        new(ch, ConsoleKey.A, false, false, false);

    private static ConsoleKeyInfo Tab() =>
        new('\t', ConsoleKey.Tab, false, false, false);

    [Fact]
    public void CompletionIncludesWorkspaceDefinitionsAndReplacesThePrefix()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/math.ss";
        service.Open(uri, 1, "(define (square n) (* n n))\n(squ");

        var completion = Assert.Single(service.Complete(uri, 1, 4), item => item.Label == "square");

        Assert.Equal(3, completion.Kind);
        Assert.Equal(new LspPosition(1, 1), completion.TextEdit.Range.Start);
        Assert.Equal(new LspPosition(1, 4), completion.TextEdit.Range.End);
        Assert.Equal("square", completion.TextEdit.NewText);
    }

    [Fact]
    public void DefinitionAndHoverResolveOpenBufferSymbolsAndPrimitiveDocs()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/math.ss";
        service.Open(uri, 1, "(define (square n) (* n n))\n(square 4)\n(car '(a b))");

        var definition = service.FindDefinition(uri, 1, 3);
        var localHover = service.Hover(uri, 1, 3);
        var primitiveHover = service.Hover(uri, 2, 2);

        Assert.NotNull(definition);
        Assert.Equal(uri, definition.Uri);
        Assert.Equal(new LspPosition(0, 9), definition.Range.Start);
        Assert.Contains("(define (square n))", localHover!.Contents.Value);
        Assert.Contains("first element", primitiveHover!.Contents.Value);
    }

    [Fact]
    public void CompletionAndHoverIncludeStartupAndSessionMacros()
    {
        var host = CreateHost();
        var service = new LanguageService(host);
        const string uri = "file:///workspace/macros.ss";
        service.Open(uri, 1, "(set-");
        var macro = Assert.Single(service.Complete(uri, 0, 5), item => item.Label == "set-of");
        Assert.Equal(14, macro.Kind);
        Assert.Contains("comprehension", macro.Documentation);

        service.Change(uri, 2, "(set-of x (x in '(1 2)))");
        Assert.Contains("comprehension", service.Hover(uri, 0, 4)!.Contents.Value);

        host.Eval(";; Produce its argument.\n(macro my-template () ((_ x) x))");
        service.Change(uri, 3, "(my-tem");
        Assert.Contains(service.Complete(uri, 0, 7), item => item.Label == "my-template");
        service.Change(uri, 4, "(my-template 1)");
        Assert.Contains("Produce its argument", service.Hover(uri, 0, 5)!.Contents.Value);
    }

    [Fact]
    public void CompletionAndHoverIncludePunctuationPrefixedLibraryFunctions()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/numbers.ss";
        service.Open(uri, 1, "!");

        var completions = service.Complete(uri, 0, 1);
        Assert.Contains(completions, item => item.Label == "!");
        Assert.Contains(completions, item => item.Label == "!f");

        service.Change(uri, 2, "(!f 5)");
        Assert.Contains("factorial", service.Hover(uri, 0, 2)!.Contents.Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DiagnosticsIgnoreDelimitersInStringsAndCommentsAndReportMalformedInput()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/diagnostics.ss";

        service.Open(uri, 1, "(display \")\") ; )\n(+ 1 2)");
        Assert.Empty(service.GetDiagnostics(uri));

        service.Change(uri, 2, "(+ 1 2))");
        var diagnostic = Assert.Single(service.GetDiagnostics(uri));
        Assert.Contains("Unmatched closing delimiter", diagnostic.Message);
        Assert.Equal(new LspPosition(0, 7), diagnostic.Range.Start);

        service.Change(uri, 3, "(+ 1 2");
        Assert.NotEmpty(service.GetDiagnostics(uri));
    }

    [Fact]
    public void InfixDelimitersWorkWithDiagnosticsAndCompletion()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/infix.ss";
        service.Open(uri, 1, "(define value 3)\n{value + (2 * 3)}");
        Assert.Empty(service.GetDiagnostics(uri));
        Assert.NotNull(service.FindDefinition(uri, 1, 3));

        service.Change(uri, 2, "{(missing + 2) * (abs -3)}");
        Assert.Contains(service.GetDiagnostics(uri), d => d.Message.Contains("'missing'"));
        Assert.DoesNotContain(service.GetDiagnostics(uri), d => d.Message.Contains("'abs'"));

        service.Change(uri, 3, "(define value 3)\n{val}");
        Assert.Contains(service.Complete(uri, 1, 4), item => item.Label == "value");
        service.Change(uri, 4, "{1 + 2");
        Assert.Contains(service.GetDiagnostics(uri), d => d.Message.Contains("expected '}'"));
        service.Change(uri, 5, "}");
        Assert.Contains(service.GetDiagnostics(uri), d => d.Message.Contains("Unmatched closing delimiter"));
    }

    [Fact]
    public void RegisteredInfixOperatorsRefreshLanguageDiagnostics()
    {
        using var output = new StringWriter();
        var host = new InterpreterHost(new InterpreterHostOptions { DiagnosticOutput = output });
        host.LoadInitFromBaseDirectory();
        host.Eval("(define (combine a b) (+ a b))");
        var service = new LanguageService(host);
        const string uri = "file:///workspace/custom-infix.ss";
        service.Open(uri, 1, "{(1 combine 2) * 3}");
        Assert.NotEmpty(service.GetDiagnostics(uri));

        host.ExecuteReplCommand(":infix combine 3");

        Assert.Empty(service.GetDiagnostics(uri));
        service.Change(uri, 2, "{(missing combine 2) * 3}");
        Assert.Contains(service.GetDiagnostics(uri), d => d.Message.Contains("'missing'"));
        Assert.DoesNotContain(service.GetDiagnostics(uri), d => d.Message.Contains("'combine'"));
    }

    [Fact]
    public void DiagnosticsWarnAboutUnboundNamesAndKnownProcedureArityAtIdentifierRanges()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/check.ss";
        service.Open(uri, 1, "(define (my-square n) (* n n))\r\n(my-square 1 2)\r\n(define value missing)");

        var diagnostics = service.GetDiagnostics(uri);
        Assert.Equal(2, diagnostics.Count);
        var arity = Assert.Single(diagnostics, d => d.Message.Contains("expects exactly 1"));
        Assert.Equal(2, arity.Severity);
        Assert.Equal(new LspRange(new LspPosition(1, 1), new LspPosition(1, 10)), arity.Range);
        var unbound = Assert.Single(diagnostics, d => d.Message.Contains("'missing'"));
        Assert.Equal(new LspRange(new LspPosition(2, 14), new LspPosition(2, 21)), unbound.Range);
    }

    [Fact]
    public void DiagnosticsRespectLexicalScopesVariadicCallsAndSyntax()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/scopes.ss";
        service.Open(uri, 1, """
            (define (many a . rest) rest)
            (many 1 2 3)
            (let ((x 1)) (let* ((y x) (z y)) (+ x y z)))
            (letrec ((f (lambda (n) (if n (f #f) n)))) (f #t))
            (lambda (x) (define (local y) (+ x y)) (local 1))
            '(unbound (missing))
            `(quoted ,unknown)
            (set-of x (x in '(1 2)))
            (unknown-macro arbitrary syntax)
            """);

        var diagnostic = Assert.Single(service.GetDiagnostics(uri));
        Assert.Contains("'unknown-macro'", diagnostic.Message);
        Assert.DoesNotContain("arbitrary", diagnostic.Message);

        service.Change(uri, 2, "(define (many a . rest) rest)\n(many)");
        Assert.Contains(service.GetDiagnostics(uri), d => d.Message.Contains("at least 1"));
    }

    [Fact]
    public void DiagnosticsUseCurrentOpenBuffersAndSessionBindings()
    {
        var host = CreateHost();
        var service = new LanguageService(host);
        const string first = "file:///workspace/a.ss";
        const string second = "file:///workspace/b.ss";
        service.Open(first, 1, "(other 1)\nsession-value");
        Assert.Equal(2, service.GetDiagnostics(first).Count);
        service.Open(second, 1, "(define (other x) x)");
        host.Eval("(define session-value 42)");
        service.Change(first, 1, "(ignored stale text)");
        Assert.Empty(service.GetDiagnostics(first));
        service.Change(second, 2, "(define (other x y) x)");
        Assert.Contains(service.GetDiagnostics(first), d => d.Message.Contains("expects exactly 2"));
        service.Change(first, 1, "(ignored stale text)");
        Assert.Contains(service.GetDiagnostics(first), d => d.Message.Contains("expects exactly 2"));
        service.Close(second);
        Assert.Contains(service.GetDiagnostics(first), d => d.Message.Contains("Possibly unbound name 'other'"));
    }

    [Fact]
    public void DiagnosticsRecognizeDefinitionsInOpenBufferBeginAndAvoidReassignedArities()
    {
        var service = new LanguageService(CreateHost());
        const string first = "file:///workspace/first.ss";
        const string second = "file:///workspace/second.ss";
        service.Open(first, 1, "(helper 1 2)");
        service.Open(second, 1, "(begin (define (helper x) x) (set! helper (lambda (x y) x)))");
        Assert.Empty(service.GetDiagnostics(first));
        service.Change(second, 2, "(begin (define (helper x) x))");
        Assert.Contains(service.GetDiagnostics(first), d => d.Message.Contains("expects exactly 1"));
    }

    [Fact]
    public void DiagnosticsCheckLibraryAndCurrentSessionClosureArities()
    {
        var host = CreateHost();
        host.Eval("(define (session-fixed a b) a)");
        host.Eval("(define (session-rest a b . rest) rest)");
        host.Eval("(define (session-zero) 1)");
        host.Eval("(define (session-all . rest) rest)");
        var service = new LanguageService(host);
        const string uri = "file:///workspace/session-arities.ss";
        service.Open(uri, 1, """
            (!)
            (!f 1 2)
            (session-fixed 1)
            (session-rest 1)
            (session-rest 1 2 3 4)
            (session-zero 1)
            (session-all)
            (session-all 1 2 3)
            (let ((! (lambda (a b) a))) (! 1 2))
            ((lambda (!f) (!f 1 2)) list)
            """);

        var diagnostics = service.GetDiagnostics(uri);
        Assert.Equal(5, diagnostics.Count);
        Assert.Contains(diagnostics, d => d.Message.Contains("'!' expects exactly 1") &&
            d.Range == new LspRange(new LspPosition(0, 1), new LspPosition(0, 2)));
        Assert.Contains(diagnostics, d => d.Message.Contains("'!f' expects exactly 1"));
        Assert.Contains(diagnostics, d => d.Message.Contains("'session-fixed' expects exactly 2"));
        Assert.Contains(diagnostics, d => d.Message.Contains("'session-rest' expects at least 2"));
        Assert.Contains(diagnostics, d => d.Message.Contains("'session-zero' expects exactly 0"));
        Assert.All(diagnostics, d => Assert.Equal(2, d.Severity));

        host.Eval("(define (session-fixed a) a)");
        service.Change(uri, 1, "ignored stale version");
        Assert.DoesNotContain(service.GetDiagnostics(uri), d => d.Message.Contains("'session-fixed'"));
    }

    [Fact]
    public void DiagnosticsSuppressSessionArityWhenOpenBuffersRebindTheName()
    {
        var host = CreateHost();
        host.Eval("(define (session-proc a) a)");
        var service = new LanguageService(host);
        const string first = "file:///workspace/call.ss";
        const string second = "file:///workspace/rebind.ss";
        service.Open(first, 1, "(session-proc 1 2)");
        Assert.Contains(service.GetDiagnostics(first), d => d.Message.Contains("expects exactly 1"));
        service.Open(second, 1, "(define (session-proc a b) a)");
        Assert.Empty(service.GetDiagnostics(first));
        service.Change(second, 2, "(set! session-proc (lambda (a b) a))");
        Assert.Empty(service.GetDiagnostics(first));
        service.Close(second);
        Assert.Contains(service.GetDiagnostics(first), d => d.Message.Contains("expects exactly 1"));
    }

    [Fact]
    public void DiagnosticsSkipLiteralsAndLambdaShorthandWithoutLosingFollowingForms()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/literals.ss";
        service.Open(uri, 1, """
            (define identity \x.x)
            (list 42 -123 1.5 +1i +inf.0 #x1f "text" #\))
            missing-after-shorthand
            -hi
            """);
        var diagnostics = service.GetDiagnostics(uri);
        var diagnostic = Assert.Single(diagnostics, d => d.Message.Contains("'missing-after-shorthand'"));
        Assert.Contains("'missing-after-shorthand'", diagnostic.Message);
        Assert.Equal(new LspRange(new LspPosition(2, 0), new LspPosition(2, 23)), diagnostic.Range);
        Assert.Contains(diagnostics, d => d.Message.Contains("'-hi'"));
    }

    [Fact]
    public void DiagnosticsReportCommonFormMistakesWithoutAnalyzingMacroTemplates()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/forms.ss";
        service.Open(uri, 1, """
            (define-syntax my-syntax (syntax-rules () ((_ x) (unbound x))))
            (my-syntax not-an-expression)
            (if #t)
            (set! 12 3)
            (lambda (x))
            """);

        var diagnostics = service.GetDiagnostics(uri);
        Assert.Equal(3, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal(2, d.Severity));
        Assert.Contains(diagnostics, d => d.Message.Contains("if expects 2 or 3"));
        var target = Assert.Single(diagnostics, d => d.Message.Contains("expects a name"));
        Assert.Equal(new LspRange(new LspPosition(3, 6), new LspPosition(3, 8)), target.Range);
        Assert.Contains(diagnostics, d => d.Message.Contains("lambda expects"));
    }

    [Fact]
    public async Task ServerImplementsInitializeAndPublishesOpenDocumentDiagnostics()
    {
        var service = new LanguageService(CreateHost());
        var server = new LspServer(service);
        using var input = new MemoryStream();
        AppendMessage(input, new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { } });
        AppendMessage(input, new
        {
            jsonrpc = "2.0",
            method = "textDocument/didOpen",
            @params = new
            {
                textDocument = new { uri = "file:///workspace/error.ss", version = 1, text = "(+ 1 2))" }
            }
        });
        AppendMessage(input, new { jsonrpc = "2.0", id = 2, method = "shutdown", @params = (object?)null });
        AppendMessage(input, new { jsonrpc = "2.0", method = "exit" });
        input.Position = 0;
        using var output = new MemoryStream();

        await server.RunAsync(input, output);

        var messages = ReadMessages(output.ToArray());
        Assert.Contains(messages, message =>
            message.TryGetProperty("id", out var id) && id.GetInt32() == 1 &&
            message.GetProperty("result").GetProperty("capabilities").GetProperty("definitionProvider").GetBoolean());
        Assert.Contains(messages, message =>
            message.TryGetProperty("method", out var method) && method.GetString() == "textDocument/publishDiagnostics" &&
            message.GetProperty("params").GetProperty("diagnostics").GetArrayLength() == 1);
        Assert.Contains(messages, message =>
            message.TryGetProperty("id", out var id) && id.GetInt32() == 2 && message.GetProperty("result").ValueKind == JsonValueKind.Null);
    }

    private static void AppendMessage(Stream stream, object message)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message);
        byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
        stream.Write(header);
        stream.Write(payload);
    }

    private static IReadOnlyList<JsonElement> ReadMessages(byte[] bytes)
    {
        var messages = new List<JsonElement>();
        int offset = 0;
        while (offset < bytes.Length)
        {
            int headerEnd = Array.IndexOf(bytes, (byte)'\r', offset);
            string header = Encoding.ASCII.GetString(bytes, offset, headerEnd - offset);
            int contentLength = int.Parse(header["Content-Length: ".Length..]);
            int bodyStart = headerEnd + 4;
            using var document = JsonDocument.Parse(bytes.AsMemory(bodyStart, contentLength));
            messages.Add(document.RootElement.Clone());
            offset = bodyStart + contentLength;
        }
        return messages;
    }
}
