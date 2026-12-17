using System.Globalization;
using Wcwidth;

namespace Lisp;

internal sealed class ReplLayout
{
    internal sealed class Row(int startColumn)
    {
        internal int StartColumn { get; } = startColumn;
        internal int EndColumn { get; set; } = startColumn;
        internal List<ConsoleOutput.Segment> Segments { get; } = [];
    }

    internal List<Row> Rows { get; } = [];
    internal (int Row, int Column) Caret { get; private set; }
    internal (int Row, int Column) End { get; private set; }
    private readonly int _limit;
    private int _column;

    private ReplLayout(int width, int firstColumn)
    {
        _limit = width - 1;
        _column = firstColumn;
        Rows.Add(new Row(firstColumn));
    }

    internal static ReplLayout Create(string text, int cursor, string? hint, int width, int firstColumn)
    {
        if (width < 3 || firstColumn < 0 || firstColumn >= width)
            throw new ArgumentOutOfRangeException(nameof(width), "The terminal is too narrow for the REPL.");
        var layout = new ReplLayout(width, firstColumn);
        var pair = ReplSyntax.MatchingPair(text, cursor);
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            int index = elements.ElementIndex;
            if (index == cursor) layout.Caret = (layout.Rows.Count - 1, layout._column);
            string element = elements.GetTextElement();
            if (element is "\n" or "\r\n")
            {
                layout.NewLine();
                layout.Add("...    ", false);
            }
            else
            {
                bool selected = pair is { } match && (match.First == index || match.Second == index);
                layout.Add(element, selected);
            }
        }
        layout.End = (layout.Rows.Count - 1, layout._column);
        if (cursor == text.Length) layout.Caret = layout.End;
        if (hint is not null)
        {
            layout.NewLine();
            layout.Add("  " + hint, false);
        }
        return layout;
    }

    private void NewLine()
    {
        _column = 0;
        Rows.Add(new Row(0));
    }

    private void Add(string text, bool highlighted)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            string element = elements.GetTextElement();
            if (element == "\t")
                element = new string(' ', 8 - _column % 8);
            else if (element.Length == 1 && char.IsControl(element[0]))
                element = element[0] == '\u007f' ? "^?" : "^" + (char)(element[0] ^ 0x40);

            int width = UnicodeCalculator.GetWidth(element);
            if (width < 0) { element = "?"; width = 1; }
            if (width > _limit) { element = "?"; width = 1; }
            if (_column + width > _limit) NewLine();
            var row = Rows[^1];
            var color = highlighted ? ConsoleColor.Cyan : (ConsoleColor?)null;
            row.Segments.Add(new ConsoleOutput.Segment(element, color));
            _column += width;
            row.EndColumn = _column;
        }
    }
}
