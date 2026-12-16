namespace Lisp;

internal static class ReplSyntax
{
    internal static int Indentation(string text)
    {
        var (stack, _, inString, blockDepth) = Scan(text);
        return inString || blockDepth > 0 ? 0 : Math.Min(stack.Count * 2, 40);
    }

    internal static (int First, int Second)? MatchingPair(string text, int cursor)
    {
        var (_, pairs, _, _) = Scan(text);
        int index = cursor > 0 && IsDelimiter(text[cursor - 1]) ? cursor - 1 : cursor;
        return pairs.TryGetValue(index, out int other) ? (index, other) : null;
    }

    private static (Stack<(char Delimiter, int Index)> Stack, Dictionary<int, int> Pairs, bool InString, int BlockDepth) Scan(string text)
    {
        var stack = new Stack<(char Delimiter, int Index)>();
        var pairs = new Dictionary<int, int>();
        bool inString = false;
        bool lineComment = false;
        int blockDepth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (lineComment)
            {
                if (ch == '\n') lineComment = false;
                continue;
            }
            if (blockDepth > 0)
            {
                if (ch == '#' && next == '|') { blockDepth++; i++; }
                else if (ch == '|' && next == '#') { blockDepth--; i++; }
                continue;
            }
            if (inString)
            {
                if (ch == '\\' && next != '\0') i++;
                else if (ch == '"') inString = false;
                continue;
            }
            if (ch == ';') { lineComment = true; continue; }
            if (ch == '"') { inString = true; continue; }
            if (ch == '#' && next == '|') { blockDepth++; i++; continue; }
            if (ch == '#' && next == '\\')
            {
                i += 2;
                if (i < text.Length && char.IsLetter(text[i]))
                    while (i + 1 < text.Length && char.IsLetter(text[i + 1])) i++;
                continue;
            }
            if (ch is '(' or '[' or '{')
                stack.Push((ch, i));
            else if (ch is ')' or ']' or '}')
            {
                char expected = ch switch { ')' => '(', ']' => '[', _ => '{' };
                if (stack.TryPeek(out var opening) && opening.Delimiter == expected)
                {
                    stack.Pop();
                    pairs[opening.Index] = i;
                    pairs[i] = opening.Index;
                }
            }
        }
        return (stack, pairs, inString, blockDepth);
    }

    private static bool IsDelimiter(char ch) => ch is '(' or ')' or '[' or ']' or '{' or '}';
}
