namespace Lisp;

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
        int line = precedingLines.Count(ch => ch == '\n');
        _service.Open(Uri, 1, document);
        var matches = _service.Complete(Uri, line, cursor, int.MaxValue);
        if (matches.Count == 0)
            return (cursor, []);

        int start = matches[0].TextEdit.Range.Start.Character;
        return start == cursor
            ? (cursor, [])
            : (start, matches.Select(item => item.Label).ToArray());
    }

    internal string Documentation(string precedingLines, string text, int cursor)
    {
        _service.Open(Uri, 1, precedingLines + text);
        int line = precedingLines.Count(ch => ch == '\n');
        var hover = _service.Hover(Uri, line, cursor);
        if (hover is null)
            return "No documentation for the symbol at the cursor.";
        return hover.Contents.Value.Replace("```scheme", "", StringComparison.Ordinal)
            .Replace("```", "", StringComparison.Ordinal)
            .Replace("**", "", StringComparison.Ordinal)
            .Replace("`", "", StringComparison.Ordinal).Trim();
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

    internal string[] HandleKey(ConsoleKeyInfo key)
    {
        bool tab = key.Key == ConsoleKey.Tab && key.Modifiers == 0;
        bool secondTab = tab && _previousWasTab;
        _previousWasTab = tab;
        if (tab)
        {
            var (start, matches) = complete(Text, Cursor);
            _completionStart = start;
            if (matches.Length == 1 && !secondTab)
            {
                Text = Text[..start] + matches[0] + Text[Cursor..];
                Cursor = start + matches[0].Length;
                _previousWasTab = false;
            }
            return secondTab && matches.Length > 0 ? matches : [];
        }

        bool control = (key.Modifiers & ConsoleModifiers.Control) != 0;
        switch (key.Key)
        {
            case ConsoleKey.LeftArrow:
            case ConsoleKey.B when control:
                Cursor = Math.Max(0, Cursor - 1);
                break;
            case ConsoleKey.RightArrow:
            case ConsoleKey.F when control:
                Cursor = Math.Min(Text.Length, Cursor + 1);
                break;
            case ConsoleKey.Home:
            case ConsoleKey.A when control:
                Cursor = 0;
                break;
            case ConsoleKey.End:
            case ConsoleKey.E when control:
                Cursor = Text.Length;
                break;
            case ConsoleKey.Backspace:
            case ConsoleKey.H when control:
                if (Cursor > 0) Remove(Cursor - 1, 1);
                break;
            case ConsoleKey.Delete:
            case ConsoleKey.D when control:
                if (Cursor < Text.Length) Remove(Cursor, 1);
                break;
            case ConsoleKey.U when control:
                Remove(0, Cursor);
                break;
            case ConsoleKey.K when control:
                Remove(Cursor, Text.Length - Cursor);
                break;
            case ConsoleKey.W when control:
                int start = Cursor;
                while (start > 0 && Text[start - 1] != ' ') start--;
                Remove(start, Cursor - start);
                break;
            case ConsoleKey.L when control:
            case ConsoleKey.Escape:
                Text = "";
                Cursor = 0;
                break;
            case ConsoleKey.UpArrow:
            case ConsoleKey.P when control:
                if (_historyIndex > 0)
                {
                    if (_historyIndex == history.Count) _pendingInput = Text;
                    SetText(history[--_historyIndex]);
                }
                break;
            case ConsoleKey.DownArrow:
            case ConsoleKey.N when control:
                if (_historyIndex < history.Count)
                {
                    _historyIndex++;
                    SetText(_historyIndex == history.Count ? _pendingInput : history[_historyIndex]);
                }
                break;
            case ConsoleKey.T when control:
                if (Cursor > 0 && Text.Length > 1)
                {
                    int right = Math.Min(Cursor, Text.Length - 1);
                    var chars = Text.ToCharArray();
                    (chars[right - 1], chars[right]) = (chars[right], chars[right - 1]);
                    Text = new string(chars);
                    Cursor = right + 1;
                }
                break;
            default:
                if (!control && (key.Modifiers & ConsoleModifiers.Alt) == 0 && !char.IsControl(key.KeyChar))
                {
                    Text = Text.Insert(Cursor, key.KeyChar.ToString());
                    Cursor++;
                }
                break;
        }
        return [];
    }

    private void Remove(int start, int count)
    {
        Text = Text.Remove(start, count);
        Cursor = start;
    }

    internal void SetText(string text)
    {
        Text = text;
        Cursor = text.Length;
    }

    internal void AcceptCompletion(string match)
    {
        Text = Text[.._completionStart] + match + Text[Cursor..];
        Cursor = _completionStart + match.Length;
        _previousWasTab = false;
    }

    internal static string Read(string prompt, IReadOnlyList<string> history, ReplCompletion completion, string precedingLines)
    {
        var editor = new ReplLineEditor(history, (text, cursor) => completion.Find(precedingLines, text, cursor));
        if (precedingLines.Length > 0)
            editor.SetText(new string(' ', ReplSyntax.Indentation(precedingLines)));
        Console.Write(prompt);
        var origin = Console.GetCursorPosition();
        int oldEnd = origin.Top * Console.BufferWidth + origin.Left;
        Redraw(editor, precedingLines, ref origin, ref oldEnd);

        ConsoleKeyInfo? pendingKey = null;
        while (true)
        {
            var key = pendingKey ?? Console.ReadKey(true);
            pendingKey = null;
            if (key.Key == ConsoleKey.Enter)
            {
                MoveToEnd(editor, origin);
                Console.WriteLine();
                return editor.Text;
            }

            if (key.Key == ConsoleKey.F1 || (key.Key == ConsoleKey.R && key.Modifiers == ConsoleModifiers.Control))
            {
                MoveToEnd(editor, origin);
                Console.WriteLine();
                if (key.Key == ConsoleKey.F1)
                    Console.WriteLine(completion.Documentation(precedingLines, editor.Text, editor.Cursor));
                else
                {
                    var selected = ReadHistorySearch(history);
                    if (selected is not null) editor.SetText(selected);
                }
                Console.Write(prompt);
                origin = Console.GetCursorPosition();
                oldEnd = origin.Top * Console.BufferWidth + origin.Left;
            }
            else
            {
                try
                {
                    var matches = editor.HandleKey(key);
                    if (matches.Length > 0)
                    {
                        MoveToEnd(editor, origin);
                        Console.WriteLine();
                        Console.WriteLine(string.Join("  ", matches));
                        var (selected, forwarded) = ReadCompletionMenu(matches);
                        if (selected is not null) editor.AcceptCompletion(selected);
                        pendingKey = forwarded;
                        Console.Write(prompt);
                        origin = Console.GetCursorPosition();
                        oldEnd = origin.Top * Console.BufferWidth + origin.Left;
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    MoveToEnd(editor, origin);
                    Console.WriteLine();
                    Console.WriteLine($"Completion error: {exception.Message}");
                    Console.Write(prompt);
                    origin = Console.GetCursorPosition();
                    oldEnd = origin.Top * Console.BufferWidth + origin.Left;
                }
            }
            Redraw(editor, precedingLines, ref origin, ref oldEnd);
        }
    }

    private static (string? Selected, ConsoleKeyInfo? Forwarded) ReadCompletionMenu(string[] matches)
    {
        var menu = new ReplCompletionMenu(matches);
        while (true)
        {
            WriteStatus($"[{menu.Index + 1}/{menu.Count}] {menu.Selected} (Up/Down, Enter, Esc)");
            var key = Console.ReadKey(true);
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
            var key = Console.ReadKey(true);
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

    private static void MoveToEnd(ReplLineEditor editor, (int Left, int Top) origin)
    {
        int width = Console.BufferWidth;
        int end = PositionAfter(origin, editor.Text, editor.Text.Length, width);
        Console.SetCursorPosition(end % width, end / width);
    }

    private static void Redraw(ReplLineEditor editor, string precedingLines, ref (int Left, int Top) origin, ref int oldEnd)
    {
        int width = Console.BufferWidth;
        Console.SetCursorPosition(origin.Left, origin.Top);
        WriteWithMatchingParens(precedingLines, editor.Text, editor.Cursor);
        var actualEnd = Console.GetCursorPosition();
        int expectedEnd = PositionAfter(origin, editor.Text, editor.Text.Length, width);
        int scroll = Math.Max(0, expectedEnd / width - actualEnd.Top);
        origin.Top -= scroll;
        oldEnd -= scroll * width;
        int end = actualEnd.Top * width + actualEnd.Left;
        if (oldEnd > end)
        {
            Console.Write(new string(' ', oldEnd - end));
            var clearedEnd = Console.GetCursorPosition();
            int clearScroll = Math.Max(0, oldEnd / width - clearedEnd.Top);
            origin.Top -= clearScroll;
            end -= clearScroll * width;
        }
        oldEnd = end;
        int cursor = PositionAfter(origin, editor.Text, editor.Cursor, width);
        Console.SetCursorPosition(cursor % width, cursor / width);
    }

    private static void WriteWithMatchingParens(string precedingLines, string text, int cursor)
    {
        var pair = ReplSyntax.MatchingPair(precedingLines + text, precedingLines.Length + cursor);
        if (pair is null || ConsoleOutput.NoColor)
        {
            Console.Write(text);
            return;
        }

        int first = pair.Value.First - precedingLines.Length;
        int second = pair.Value.Second - precedingLines.Length;
        var segments = new List<ConsoleOutput.Segment>();
        int start = 0;
        foreach (int index in new[] { first, second }.Where(index => index >= 0 && index < text.Length).Order())
        {
            if (index > start) segments.Add(new ConsoleOutput.Segment(text[start..index]));
            segments.Add(new ConsoleOutput.Segment(text[index].ToString(), ConsoleColor.Cyan));
            start = index + 1;
        }
        if (start < text.Length) segments.Add(new ConsoleOutput.Segment(text[start..]));
        ConsoleOutput.WriteSegments(segments);
    }

    private static int PositionAfter((int Left, int Top) origin, string text, int length, int width)
    {
        int position = origin.Top * width + origin.Left;
        for (int i = 0; i < length; i++)
        {
            if (text[i] == '\r') continue;
            if (text[i] == '\n') position = (position / width + 1) * width;
            else position++;
        }
        return position;
    }
}
