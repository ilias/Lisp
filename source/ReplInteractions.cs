namespace Lisp;

internal enum ReplMenuAction { Continue, Accept, Cancel, Forward }

internal sealed class ReplCompletionMenu(string[] matches)
{
    internal int Index { get; private set; }
    internal string Selected => matches[Index];
    internal int Count => matches.Length;

    internal ReplMenuAction HandleKey(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.DownArrow:
                Index = (Index + 1) % matches.Length;
                return ReplMenuAction.Continue;
            case ConsoleKey.UpArrow:
                Index = (Index + matches.Length - 1) % matches.Length;
                return ReplMenuAction.Continue;
            case ConsoleKey.Tab:
                Index = (Index + (key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? matches.Length - 1 : 1)) % matches.Length;
                return ReplMenuAction.Continue;
            case ConsoleKey.Enter:
                return ReplMenuAction.Accept;
            case ConsoleKey.Escape:
                return ReplMenuAction.Cancel;
            default:
                return ReplMenuAction.Forward;
        }
    }
}

internal sealed class ReplHistorySearch(IReadOnlyList<string> history)
{
    internal string Query { get; private set; } = "";
    internal string? Match => _index >= 0 ? history[_index] : null;
    private int _index = -1;

    internal void Append(char ch)
    {
        Query += ch;
        FindFrom(history.Count - 1);
    }

    internal void Backspace()
    {
        if (Query.Length == 0) return;
        Query = Query[..^1];
        FindFrom(history.Count - 1);
    }

    internal void Previous() => FindFrom(_index < 0 ? history.Count - 1 : _index - 1);

    private void FindFrom(int start)
    {
        _index = -1;
        for (int i = start; i >= 0; i--)
        {
            if (!history[i].Contains(Query, StringComparison.OrdinalIgnoreCase)) continue;
            _index = i;
            return;
        }
    }
}
