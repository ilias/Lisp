namespace Lisp;

internal sealed class ReplPromptCancelledException : Exception;

internal sealed class ReplCompletion(InterpreterHost host)
{
    private const string Uri = "repl:completion";
    private readonly LanguageService _service = new(host);
    private static readonly string[] Commands =
    [
        ":help", ":quit", ":exit", ":env", ":infix", ":doc", ":expand", ":disasm",
        ":load", ":time", ":bench", ":stats", ":profile", ":break", ":continue",
        ":step", ":next", ":finish", ":out", ":backtrace", ":locals", ":history"
    ];

    internal (int Start, string[] Matches) Find(string precedingLines, string text, int cursor)
    {
        int commandStart = 0;
        while (commandStart < text.Length && char.IsWhiteSpace(text[commandStart])) commandStart++;
        if (precedingLines.Length == 0 && commandStart < text.Length && text[commandStart] == ':')
        {
            int commandEnd = commandStart;
            while (commandEnd < text.Length && !char.IsWhiteSpace(text[commandEnd])) commandEnd++;
            if (cursor <= commandEnd && cursor > commandStart)
            {
                string prefix = text[commandStart..cursor];
                return (commandStart, Commands.Where(command => command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray());
            }
            if (text[commandStart..commandEnd].Equals(":load", StringComparison.OrdinalIgnoreCase))
            {
                int pathStart = commandEnd;
                while (pathStart < text.Length && char.IsWhiteSpace(text[pathStart])) pathStart++;
                if (cursor >= pathStart)
                    return (pathStart, CompletePath(text[pathStart..cursor]));
            }
        }

        string document = precedingLines + text;
        var (line, character) = Position(precedingLines, text, cursor);
        _service.Open(Uri, 1, document);
        var matches = _service.Complete(Uri, line, character, int.MaxValue);
        if (matches.Count == 0)
            return (cursor, []);

        int start = cursor - (character - matches[0].TextEdit.Range.Start.Character);
        return start == cursor
            ? (cursor, [])
            : (start, matches.Select(item => item.Label).ToArray());
    }

    internal string Documentation(string precedingLines, string text, int cursor)
    {
        _service.Open(Uri, 1, precedingLines + text);
        var (line, character) = Position(precedingLines, text, cursor);
        var hover = _service.Hover(Uri, line, character);
        if (hover is null)
            return "No documentation for the symbol at the cursor.";
        return hover.Contents.Value.Replace("```scheme", "", StringComparison.Ordinal)
            .Replace("```", "", StringComparison.Ordinal)
            .Replace("**", "", StringComparison.Ordinal)
            .Replace("`", "", StringComparison.Ordinal).Trim();
    }

    internal string? Signature(string precedingLines, string text, int cursor)
    {
        string document = precedingLines + text;
        var target = ReplSyntax.ActiveProcedure(document, precedingLines.Length + cursor);
        if (target is null) return null;
        _service.Open(Uri, 1, document);
        var (line, character) = Position("", document, target.Value.End);
        var match = _service.Complete(Uri, line, character, int.MaxValue)
            .FirstOrDefault(item => item.Kind == 3 && item.Label == target.Value.Name);
        if (match?.Detail is not { Length: > 0 } detail || detail == "Primitive") return null;
        return detail.Split('\n')[0].TrimEnd('\r');
    }

    private static (int Line, int Character) Position(string precedingLines, string text, int cursor)
    {
        string prefix = precedingLines + text[..cursor];
        int line = prefix.Count(ch => ch == '\n');
        int lastNewline = prefix.LastIndexOf('\n');
        return (line, prefix.Length - lastNewline - 1);
    }

    private static string[] CompletePath(string prefix)
    {
        int separator = prefix.LastIndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        string directoryPrefix = separator < 0 ? "" : prefix[..(separator + 1)];
        string namePrefix = prefix[(separator + 1)..];
        string directory = directoryPrefix.Length == 0 ? "." : directoryPrefix;
        try
        {
            return Directory.EnumerateFileSystemEntries(directory)
                .Select(path => (Name: Path.GetFileName(path), IsDirectory: Directory.Exists(path)))
                .Where(entry => entry.Name.StartsWith(namePrefix, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(entry => directoryPrefix + entry.Name + (entry.IsDirectory ? Path.DirectorySeparatorChar : ""))
                .ToArray();
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }
}

internal sealed class ReplLineEditor(IReadOnlyList<string> history, Func<string, int, (int Start, string[] Matches)> complete)
{
    internal string Text { get; private set; } = "";
    internal int Cursor { get; private set; }
    private int _historyIndex = history.Count;
    private string _pendingInput = "";
    private bool _previousWasTab;
    private int _completionStart;
    private bool _pendingSurrogate;
    private readonly Stack<(string Text, int Cursor)> _undo = new();
    private readonly Stack<(string Text, int Cursor)> _redo = new();

    internal string[] HandleKey(ConsoleKeyInfo key)
    {
        if (!char.IsLowSurrogate(key.KeyChar)) _pendingSurrogate = false;
        bool tab = key.Key == ConsoleKey.Tab && key.Modifiers == 0;
        bool secondTab = tab && _previousWasTab;
        _previousWasTab = tab;
        if (tab)
        {
            var (start, matches) = complete(Text, Cursor);
            _completionStart = start;
            if (matches.Length == 1 && !secondTab)
            {
                _completionStart = start;
                AcceptCompletion(matches[0]);
                _previousWasTab = false;
            }
            return secondTab && matches.Length > 0 ? matches : [];
        }

        bool control = (key.Modifiers & ConsoleModifiers.Control) != 0;
        switch (key.Key)
        {
            case ConsoleKey.LeftArrow:
            case ConsoleKey.B when control:
                Cursor = PreviousTextElement(Cursor);
                break;
            case ConsoleKey.RightArrow:
            case ConsoleKey.F when control:
                Cursor = NextTextElement(Cursor);
                break;
            case ConsoleKey.Home:
            case ConsoleKey.A when control:
                Cursor = LineStart(Cursor);
                break;
            case ConsoleKey.End:
            case ConsoleKey.E when control:
                Cursor = LineEnd(Cursor);
                break;
            case ConsoleKey.Backspace:
            case ConsoleKey.H when control:
                if (Cursor > 0) { int previous = PreviousTextElement(Cursor); Remove(previous, Cursor - previous); }
                break;
            case ConsoleKey.Delete:
            case ConsoleKey.D when control:
                if (Cursor < Text.Length) Remove(Cursor, NextTextElement(Cursor) - Cursor);
                break;
            case ConsoleKey.U when control:
                int lineStart = LineStart(Cursor);
                Remove(lineStart, Cursor - lineStart);
                break;
            case ConsoleKey.K when control:
                Remove(Cursor, LineEnd(Cursor) - Cursor);
                break;
            case ConsoleKey.W when control:
                int start = Cursor;
                while (start > 0 && !char.IsWhiteSpace(Text[start - 1])) start--;
                Remove(start, Cursor - start);
                break;
            case ConsoleKey.L when control:
            case ConsoleKey.Escape:
                if (Text.Length > 0) { SaveUndo(); Text = ""; Cursor = 0; }
                break;
            case ConsoleKey.UpArrow:
            case ConsoleKey.P when control:
                if (!control && MoveVertical(-1)) break;
                if (_historyIndex > 0)
                {
                    if (_historyIndex == history.Count) _pendingInput = Text;
                    SetText(history[--_historyIndex]);
                }
                break;
            case ConsoleKey.DownArrow:
            case ConsoleKey.N when control:
                if (!control && MoveVertical(1)) break;
                if (_historyIndex < history.Count)
                {
                    _historyIndex++;
                    SetText(_historyIndex == history.Count ? _pendingInput : history[_historyIndex]);
                }
                break;
            case ConsoleKey.T when control:
                if (Cursor > 0 && Text.Length > 1)
                {
                    int right = Cursor == Text.Length ? PreviousTextElement(Cursor) : Cursor;
                    int left = PreviousTextElement(right);
                    if (left < right)
                    {
                        int end = NextTextElement(right);
                        SaveUndo();
                        Text = Text[..left] + Text[right..end] + Text[left..right] + Text[end..];
                        Cursor = end;
                    }
                }
                break;
            case ConsoleKey.Z when control:
                Restore(_undo, _redo);
                break;
            case ConsoleKey.Y when control:
                Restore(_redo, _undo);
                break;
            default:
                if (!control && (key.Modifiers & ConsoleModifiers.Alt) == 0 && !char.IsControl(key.KeyChar))
                    InsertText(key.KeyChar.ToString());
                break;
        }
        return [];
    }

    private void Remove(int start, int count)
    {
        if (count == 0) return;
        _pendingSurrogate = false;
        SaveUndo();
        Text = Text.Remove(start, count);
        Cursor = start;
    }

    internal void SetText(string text)
    {
        _pendingSurrogate = false;
        if (Text != text) SaveUndo();
        Text = text;
        Cursor = text.Length;
    }

    internal void InsertText(string text)
    {
        if (text.Length == 0) return;
        bool completesSurrogate = _pendingSurrogate && text.Length == 1 && char.IsLowSurrogate(text[0]) &&
            Cursor > 0 && char.IsHighSurrogate(Text[Cursor - 1]);
        if (!completesSurrogate) SaveUndo();
        _pendingSurrogate = text.Length == 1 && char.IsHighSurrogate(text[0]);
        Text = Text.Insert(Cursor, text);
        Cursor += text.Length;
        _previousWasTab = false;
    }

    internal void AcceptCompletion(string match)
    {
        _pendingSurrogate = false;
        if (Text[_completionStart..Cursor] != match) SaveUndo();
        Text = Text[.._completionStart] + match + Text[Cursor..];
        Cursor = _completionStart + match.Length;
        _previousWasTab = false;
    }

    private void SaveUndo()
    {
        _undo.Push((Text, Cursor));
        _redo.Clear();
    }

    private void Restore(Stack<(string Text, int Cursor)> source, Stack<(string Text, int Cursor)> destination)
    {
        if (!source.TryPop(out var previous)) return;
        destination.Push((Text, Cursor));
        (Text, Cursor) = previous;
    }

    private int PreviousTextElement(int index)
    {
        if (index == 0) return 0;
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(Text);
        for (int i = starts.Length - 1; i >= 0; i--)
            if (starts[i] < index) return starts[i];
        return 0;
    }

    private int NextTextElement(int index)
    {
        if (index >= Text.Length) return Text.Length;
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(Text);
        foreach (int start in starts)
            if (start > index) return start;
        return Text.Length;
    }

    private int LineStart(int index) => index == 0 ? 0 : Text.LastIndexOf('\n', index - 1) + 1;
    private int LineEnd(int index)
    {
        int end = Text.IndexOf('\n', index);
        return end < 0 ? Text.Length : end;
    }

    private bool MoveVertical(int direction)
    {
        int start = LineStart(Cursor);
        int end = LineEnd(Cursor);
        if ((direction < 0 && start == 0) || (direction > 0 && end == Text.Length)) return false;
        int targetStart = direction < 0 ? LineStart(start - 1) : end + 1;
        int targetEnd = LineEnd(targetStart);
        int column = 0;
        for (int position = start; position < Cursor; position = NextTextElement(position)) column++;
        int target = targetStart;
        while (column-- > 0 && target < targetEnd) target = NextTextElement(target);
        Cursor = target;
        return true;
    }

    internal static string? Read(string prompt, IReadOnlyList<string> history, ReplCompletion completion, string precedingLines, Func<string, bool>? needsMore = null)
    {
        bool bracketedPaste = (OperatingSystem.IsWindows()
            ? Environment.GetEnvironmentVariable("WT_SESSION") is not null
            : Environment.GetEnvironmentVariable("TERM") is { } term && term != "dumb");
        bool previousControlMode = Console.TreatControlCAsInput;
        Console.TreatControlCAsInput = true;
        try
        {
            if (bracketedPaste) Console.Write("\u001b[?2004h");
            return ReadCore(prompt, history, completion, precedingLines, needsMore);
        }
        catch (ReplPromptCancelledException)
        {
            Console.WriteLine("^C");
            return null;
        }
        finally
        {
            try
            {
                if (bracketedPaste) Console.Write("\u001b[?2004l");
            }
            finally
            {
                Console.TreatControlCAsInput = previousControlMode;
            }
        }
    }

    internal static ConsoleKeyInfo ReadConsoleKey()
    {
        var key = Console.ReadKey(true);
        if (key.Key == ConsoleKey.C && (key.Modifiers & ConsoleModifiers.Control) != 0)
            throw new ReplPromptCancelledException();
        return key;
    }

    private static string ReadCore(string prompt, IReadOnlyList<string> history, ReplCompletion completion, string precedingLines, Func<string, bool>? needsMore)
    {
        var editor = new ReplLineEditor(history, (text, cursor) => completion.Find(precedingLines, text, cursor));
        var pasteInput = new ReplPasteInput();
        if (precedingLines.Length > 0)
            editor.SetText(new string(' ', ReplSyntax.Indentation(precedingLines)));
        var screen = new ReplScreen(prompt);
        screen.StartPrompt();
        void Render(bool showHint = true, bool moveToEnd = false) =>
            screen.Render(editor, showHint ? completion.Signature(precedingLines, editor.Text, editor.Cursor) : null, moveToEnd);
        Render();

        ConsoleKeyInfo? pendingKey = null;
        while (true)
        {
            var key = pendingKey ?? pasteInput.ReadKey();
            pendingKey = null;
            if (key.Key == ConsoleKey.F2 || pasteInput.IsStart(key))
            {
                bool manual = key.Key == ConsoleKey.F2;
                if (manual)
                {
                    Render(false, true);
                    Console.WriteLine();
                    Console.WriteLine("Paste mode: paste text, then press F2 to finish.");
                }
                var (pasted, unsupportedInput) = pasteInput.ReadPaste(manual);
                editor.InsertText(pasted);
                if (manual || unsupportedInput)
                {
                    if (!manual)
                    {
                        Render(false, true);
                        Console.WriteLine();
                    }
                    if (unsupportedInput)
                        Console.WriteLine("Paste contained unsupported terminal keys; review the input before submitting.");
                    screen.StartPrompt();
                }
                Render();
                continue;
            }
            if (key.Key == ConsoleKey.Enter)
            {
                if (editor.Cursor < editor.Text.Length || (needsMore?.Invoke(editor.Text) ?? false))
                {
                    editor.InsertText("\n" + new string(' ', ReplSyntax.Indentation(precedingLines + editor.Text[..editor.Cursor])));
                    Render();
                    continue;
                }
                Render(false, true);
                Console.WriteLine();
                return editor.Text;
            }

            if (key.Key == ConsoleKey.F1 || (key.Key == ConsoleKey.R && key.Modifiers == ConsoleModifiers.Control))
            {
                Render(false, true);
                Console.WriteLine();
                if (key.Key == ConsoleKey.F1)
                    Console.WriteLine(completion.Documentation(precedingLines, editor.Text, editor.Cursor));
                else
                {
                    var selected = ReadHistorySearch(history);
                    if (selected is not null) editor.SetText(selected);
                }
                screen.StartPrompt();
            }
            else
            {
                try
                {
                    var matches = editor.HandleKey(key);
                    if (matches.Length > 0)
                    {
                        Render(false, true);
                        Console.WriteLine();
                        Console.WriteLine(string.Join("  ", matches));
                        var (selected, forwarded) = ReadCompletionMenu(matches);
                        if (selected is not null) editor.AcceptCompletion(selected);
                        pendingKey = forwarded;
                        screen.StartPrompt();
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    Render(false, true);
                    Console.WriteLine();
                    Console.WriteLine($"Completion error: {exception.Message}");
                    screen.StartPrompt();
                }
            }
            Render();
        }
    }

    private static (string? Selected, ConsoleKeyInfo? Forwarded) ReadCompletionMenu(string[] matches)
    {
        var menu = new ReplCompletionMenu(matches);
        while (true)
        {
            WriteStatus($"[{menu.Index + 1}/{menu.Count}] {menu.Selected} (Up/Down, Enter, Esc)");
            var key = ReadConsoleKey();
            switch (menu.HandleKey(key))
            {
                case ReplMenuAction.Accept:
                    Console.WriteLine();
                    return (menu.Selected, null);
                case ReplMenuAction.Cancel:
                    Console.WriteLine();
                    return (null, null);
                case ReplMenuAction.Forward:
                    Console.WriteLine();
                    return (null, key);
            }
        }
    }

    private static string? ReadHistorySearch(IReadOnlyList<string> history)
    {
        var search = new ReplHistorySearch(history);
        search.Previous();
        while (true)
        {
            string match = search.Match?.Replace('\r', ' ').Replace('\n', ' ') ?? "(no match)";
            WriteStatus($"(reverse search) {search.Query}: {match}");
            var key = ReadConsoleKey();
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return search.Match;
            }
            if (key.Key == ConsoleKey.Escape || (key.Key == ConsoleKey.G && key.Modifiers == ConsoleModifiers.Control))
            {
                Console.WriteLine();
                return null;
            }
            if (key.Key == ConsoleKey.R && key.Modifiers == ConsoleModifiers.Control)
                search.Previous();
            else if (key.Key == ConsoleKey.Backspace)
                search.Backspace();
            else if ((key.Modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) == 0 && !char.IsControl(key.KeyChar))
                search.Append(key.KeyChar);
        }
    }

    private static void WriteStatus(string text)
    {
        int width = Math.Max(1, Console.BufferWidth - 1);
        if (text.Length > width) text = text[..width];
        Console.Write('\r');
        Console.Write(text.PadRight(width));
    }

}
