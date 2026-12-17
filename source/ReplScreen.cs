using System.Text;

namespace Lisp;

internal sealed class ReplScreen(string prompt)
{
    private (int Left, int Top) _origin;
    private int _width;
    private int _bottom;

    internal void StartPrompt()
    {
        Console.Write(prompt);
        _origin = Console.GetCursorPosition();
        _width = Console.BufferWidth;
        _bottom = _origin.Top;
    }

    internal void Render(ReplLineEditor editor, string? hint, bool moveToEnd = false)
    {
        int width = Console.BufferWidth;
        int height = Console.BufferHeight;
        if (width < 3 || height < 1)
            throw new InvalidOperationException("The terminal is too small for the REPL.");
        if (width != _width)
        {
            Console.WriteLine();
            StartPrompt();
            width = _width;
        }

        var layout = ReplLayout.Create(editor.Text, editor.Cursor, hint, width, _origin.Left);
        int visibleRows = Math.Min(layout.Rows.Count, height);
        int scroll = Math.Max(0, _origin.Top + visibleRows - height);
        if (scroll > 0)
        {
            Console.SetCursorPosition(0, height - 1);
            for (int i = 0; i < scroll; i++) Console.WriteLine();
            _origin.Top -= scroll;
            _bottom -= scroll;
        }

        var target = moveToEnd ? layout.End : layout.Caret;
        int viewport = Math.Clamp(target.Row - visibleRows + 1, 0, layout.Rows.Count - visibleRows);
        for (int i = 0; i < visibleRows; i++)
        {
            var row = layout.Rows[viewport + i];
            int top = _origin.Top + i;
            if (i == 0 && viewport == 0)
            {
                Console.SetCursorPosition(0, top);
                Console.Write(prompt);
            }
            Console.SetCursorPosition(row.StartColumn, top);
            ConsoleOutput.WriteSegments(MergeSegments(row.Segments));
            Console.Write(new string(' ', Math.Max(0, width - 1 - row.EndColumn)));
        }

        int newBottom = _origin.Top + visibleRows - 1;
        for (int row = newBottom + 1; row <= Math.Min(_bottom, height - 1); row++)
        {
            Console.SetCursorPosition(0, row);
            Console.Write(new string(' ', width - 1));
        }
        _bottom = newBottom;
        Console.SetCursorPosition(target.Column, _origin.Top + target.Row - viewport);
    }

    private static IEnumerable<ConsoleOutput.Segment> MergeSegments(IEnumerable<ConsoleOutput.Segment> segments)
    {
        var text = new StringBuilder();
        ConsoleColor? color = null;
        foreach (var segment in segments)
        {
            if (text.Length > 0 && color != segment.Color)
            {
                yield return new ConsoleOutput.Segment(text.ToString(), color);
                text.Clear();
            }
            color = segment.Color;
            text.Append(segment.Text);
        }
        if (text.Length > 0) yield return new ConsoleOutput.Segment(text.ToString(), color);
    }
}
