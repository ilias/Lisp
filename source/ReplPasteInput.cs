using System.Diagnostics;
using System.Text;

namespace Lisp;

internal sealed class ReplPasteInput(Func<ConsoleKeyInfo>? readKey = null, Func<bool>? keyAvailable = null)
{
    private readonly Queue<ConsoleKeyInfo> _pending = new();
    private readonly Func<ConsoleKeyInfo> _readKey = readKey ?? ReplLineEditor.ReadConsoleKey;
    private readonly Func<bool> _keyAvailable = keyAvailable ?? (() => Console.KeyAvailable);

    internal ConsoleKeyInfo ReadKey() => _pending.TryDequeue(out var key) ? key : _readKey();

    internal bool IsStart(ConsoleKeyInfo key) => IsMarker(key, "[200~");

    internal (string Text, bool UnsupportedInput) ReadPaste(bool manual)
    {
        var text = new StringBuilder();
        bool unsupportedInput = false;
        while (true)
        {
            var key = ReadKey();
            if (manual && key.Key == ConsoleKey.F2) break;
            if (IsMarker(key, "[201~"))
            {
                if (!manual) break;
                continue;
            }
            if (manual && IsMarker(key, "[200~")) continue;
            if (key.Key == ConsoleKey.Enter)
                text.Append(key.KeyChar == '\n' ? '\n' : '\r');
            else if (key.Key == ConsoleKey.Tab)
                text.Append('\t');
            else if (key.Key == ConsoleKey.Escape)
                text.Append('\u001b');
            else if ((key.Modifiers & ConsoleModifiers.Alt) != 0 && key.KeyChar == '[')
                text.Append("\u001b[");
            else if (key.KeyChar != '\0')
                text.Append(key.KeyChar);
            else
                unsupportedInput = true;
        }
        return (text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'), unsupportedInput);
    }

    private bool IsMarker(ConsoleKeyInfo first, string suffix)
    {
        bool altBracket = first.KeyChar == '[' && (first.Modifiers & ConsoleModifiers.Alt) != 0;
        if (first.Key != ConsoleKey.Escape && !altBracket) return false;
        int index = altBracket ? 1 : 0;
        var consumed = new List<ConsoleKeyInfo>();
        while (index < suffix.Length)
        {
            var timer = Stopwatch.StartNew();
            while (_pending.Count == 0 && !_keyAvailable() && timer.ElapsedMilliseconds < 100)
                Thread.Sleep(1);
            if (_pending.Count == 0 && !_keyAvailable()) break;
            var next = ReadKey();
            consumed.Add(next);
            if (next.KeyChar != suffix[index]) break;
            index++;
        }
        if (index == suffix.Length) return true;
        var remaining = _pending.ToArray();
        _pending.Clear();
        foreach (var key in consumed) _pending.Enqueue(key);
        foreach (var key in remaining) _pending.Enqueue(key);
        return false;
    }
}
