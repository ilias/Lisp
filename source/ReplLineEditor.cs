namespace Lisp;

internal sealed class ReplCompletion(InterpreterHost host)
{
    private const string Uri = "repl:completion";
    private readonly LanguageService _service = new(host);

    internal (int Start, string[] Matches) Find(string precedingLines, string text, int cursor)
    {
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
}

internal sealed class ReplLineEditor(IReadOnlyList<string> history, Func<string, int, (int Start, string[] Matches)> complete)
{
    internal string Text { get; private set; } = "";
    internal int Cursor { get; private set; }
    private int _historyIndex = history.Count;
    private string _pendingInput = "";
    private bool _previousWasTab;

    internal string[] HandleKey(ConsoleKeyInfo key)
    {
        bool tab = key.Key == ConsoleKey.Tab && key.Modifiers == 0;
        bool secondTab = tab && _previousWasTab;
        _previousWasTab = tab;
        if (tab)
        {
            var (start, matches) = complete(Text, Cursor);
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

    private void SetText(string text)
    {
        Text = text;
        Cursor = text.Length;
    }

    internal static string Read(string prompt, IReadOnlyList<string> history, ReplCompletion completion, string precedingLines)
    {
        var editor = new ReplLineEditor(history, (text, cursor) => completion.Find(precedingLines, text, cursor));
        Console.Write(prompt);
        var origin = Console.GetCursorPosition();
        int oldEnd = origin.Top * Console.BufferWidth + origin.Left;

        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter)
            {
                MoveToEnd(editor, origin);
                Console.WriteLine();
                return editor.Text;
            }

            var matches = editor.HandleKey(key);
            if (matches.Length > 0)
            {
                MoveToEnd(editor, origin);
                Console.WriteLine();
                Console.WriteLine(string.Join("  ", matches));
                Console.Write(prompt);
                origin = Console.GetCursorPosition();
                oldEnd = origin.Top * Console.BufferWidth + origin.Left;
            }
            Redraw(editor, ref origin, ref oldEnd);
        }
    }

    private static void MoveToEnd(ReplLineEditor editor, (int Left, int Top) origin)
    {
        int width = Console.BufferWidth;
        int end = PositionAfter(origin, editor.Text, editor.Text.Length, width);
        Console.SetCursorPosition(end % width, end / width);
    }

    private static void Redraw(ReplLineEditor editor, ref (int Left, int Top) origin, ref int oldEnd)
    {
        int width = Console.BufferWidth;
        Console.SetCursorPosition(origin.Left, origin.Top);
        Console.Write(editor.Text);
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
