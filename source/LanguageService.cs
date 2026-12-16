namespace Lisp;

public sealed class LanguageService(InterpreterHost host)
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "and", "begin", "case", "cond", "define", "define-library", "define-syntax",
        "do", "if", "lambda", "let", "let*", "let-syntax", "letrec", "letrec*",
        "letrec-syntax", "macro", "quote", "quasiquote", "set!", "syntax-rules",
        "try", "throw", "error", "raise", "unquote", "unquote-splicing"
    };

    private readonly Dictionary<string, OpenDocument> _documents = new(StringComparer.Ordinal);
    private int _infixOperatorRevision;

    public void Open(string uri, int version, string text) =>
        _documents[uri] = CreateDocument(uri, version, text);

    public void Change(string uri, int version, string text)
    {
        if (_documents.TryGetValue(uri, out var current) && version <= current.Version)
            return;

        _documents[uri] = CreateDocument(uri, version, text);
    }

    public void Close(string uri) => _documents.Remove(uri);

    public IReadOnlyList<LspDiagnostic> GetDiagnostics(string uri)
    {
        if (_infixOperatorRevision != host.Program.Context.InfixOperatorRevision)
        {
            foreach (var (key, open) in _documents.ToArray())
                _documents[key] = CreateDocument(key, open.Version, open.Text);
            _infixOperatorRevision = host.Program.Context.InfixOperatorRevision;
        }
        if (!_documents.TryGetValue(uri, out var document))
            return [];
        if (document.Diagnostics.Count != 0)
            return document.Diagnostics;

        return LanguageDiagnostics.Analyze(
            document.Text,
            _documents.Values.Select(item => item.Text),
            host.Program.InitEnv.table.Select(pair => (pair.Key.ToString(), pair.Value)),
            host.Program.Context.Macros.Keys.Select(symbol => symbol.ToString()!),
            host.Program.Context.InfixOperators.Keys);
    }

    public IReadOnlyList<LspCompletionItem> Complete(string uri, int line, int character) =>
        Complete(uri, line, character, 100);

    internal IReadOnlyList<LspCompletionItem> Complete(string uri, int line, int character, int limit)
    {
        if (!_documents.TryGetValue(uri, out var document))
            return [];

        int offset = OffsetAt(document.Text, line, character);
        int prefixStart = offset;
        while (prefixStart > 0 && !IsTokenDelimiter(document.Text[prefixStart - 1]))
            prefixStart--;
        var prefix = document.Text[prefixStart..offset];
        var candidates = new Dictionary<string, CompletionCandidate>(StringComparer.Ordinal);

        foreach (var (symbol, value) in host.Program.InitEnv.table)
        {
            string name = symbol.ToString();
            candidates[name] = new CompletionCandidate(
                name,
                IsCallable(value) ? 3 : 6,
                DescribeValue(name, value),
                GetValueDocumentation(value));
        }

        foreach (var symbol in host.Program.Context.Macros.Keys)
        {
            string name = symbol.ToString()!;
            host.Program.Context.MacroDocComments.TryGetValue(symbol, out var documentation);
            candidates[name] = new CompletionCandidate(name, 14, "Scheme macro", documentation);
        }

        foreach (var keyword in Keywords)
            candidates.TryAdd(keyword, new CompletionCandidate(keyword, 14, "Scheme special form", null));

        foreach (var openDocument in _documents.Values)
        foreach (var definition in openDocument.Definitions)
        {
            candidates[definition.Name] = new CompletionCandidate(
                definition.Name,
                definition.IsProcedure ? 3 : definition.IsKeyword ? 14 : 6,
                definition.Signature,
                definition.Documentation);
        }

        var start = PositionAt(document.Text, prefixStart);
        var end = PositionAt(document.Text, offset);
        return candidates.Values
            .Where(item => item.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Label.StartsWith(prefix, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(item => item.Label.Length)
            .ThenBy(item => item.Label, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select((item, index) => new LspCompletionItem(
                item.Label,
                item.Kind,
                item.Detail,
                item.Documentation,
                new LspTextEdit(new LspRange(start, end), item.Label),
                index.ToString("D3")))
            .ToArray();
    }

    public LspHover? Hover(string uri, int line, int character)
    {
        if (!_documents.TryGetValue(uri, out var document))
            return null;

        var word = WordAt(document.Text, OffsetAt(document.Text, line, character));
        if (word is null)
            return null;

        var definition = document.Definitions.FirstOrDefault(item => item.Name == word)
            ?? _documents.Values.SelectMany(item => item.Definitions).FirstOrDefault(item => item.Name == word);
        if (definition is not null)
        {
            var detail = string.IsNullOrWhiteSpace(definition.Documentation)
                ? $"```scheme\n{definition.Signature}\n```"
                : $"```scheme\n{definition.Signature}\n```\n\n{definition.Documentation}";
            return new LspHover(new LspMarkupContent("markdown", detail), definition.Range);
        }

        var macro = host.Program.Context.Macros.Keys.FirstOrDefault(symbol => symbol.ToString() == word);
        if (macro is not null)
        {
            host.Program.Context.MacroDocComments.TryGetValue(macro, out var documentation);
            var detail = $"**Scheme macro** `{word}`";
            if (!string.IsNullOrWhiteSpace(documentation))
                detail += $"\n\n```scheme\n{documentation.Trim()}\n```";
            return new LspHover(new LspMarkupContent("markdown", detail));
        }

        if (Keywords.Contains(word))
            return new LspHover(new LspMarkupContent("markdown", $"**Scheme form** `{word}`"));

        if (Prim.GetDocumentation(word) is { } primitiveDocumentation)
            return new LspHover(new LspMarkupContent("markdown", $"```scheme\n{primitiveDocumentation}\n```"));

        var binding = host.Program.InitEnv.table.FirstOrDefault(pair => pair.Key.ToString() == word);
        if (binding.Key is not null)
        {
            string description = binding.Value is Closure closure
                ? $"```scheme\n({word}{FormatParameterSuffix(closure)})\n```" +
                    (string.IsNullOrWhiteSpace(closure.DocComment) ? string.Empty : $"\n\n{closure.DocComment}")
                : $"`{word}` — {binding.Value.GetType().Name}";
            return new LspHover(new LspMarkupContent("markdown", description));
        }

        return null;
    }

    public LspLocation? FindDefinition(string uri, int line, int character)
    {
        if (!_documents.TryGetValue(uri, out var document))
            return null;

        var word = WordAt(document.Text, OffsetAt(document.Text, line, character));
        if (word is null)
            return null;

        var definition = document.Definitions.FirstOrDefault(item => item.Name == word)
            ?? _documents.Values.SelectMany(item => item.Definitions).FirstOrDefault(item => item.Name == word);
        return definition is null ? null : new LspLocation(definition.Uri, definition.Range);
    }

    private OpenDocument CreateDocument(string uri, int version, string text)
    {
        var source = new Util.SourceDocument(text, uri);
        var diagnostics = new List<LspDiagnostic>();
        var definitions = new List<SourceDefinition>();

        FindUnmatchedClosers(text, source, diagnostics);

        int offset = 0;
        while (offset < text.Length)
        {
            string remaining = text[offset..];
            string? documentation = Util.ExtractDocComment(remaining);
            object? form;
            string after;
            try
            {
                using var scope = Util.PushSourceContext(source, offset);
                (form, after) = host.ParseForLanguageService(remaining);
            }
            catch (Exception exception)
            {
                SourceSpan? errorSpan = exception is LispException lispException ? lispException.SchemeSource : null;
                var range = errorSpan is { } span
                    ? RangeFromSpan(span)
                    : RangeAtOffset(source, offset, Math.Min(offset + 1, text.Length));
                if (!diagnostics.Any(diagnostic => diagnostic.Range == range))
                    diagnostics.Add(new LspDiagnostic(range, 1, "lisp", exception.Message));
                break;
            }

            int consumed = remaining.Length - after.Length;
            if (consumed <= 0)
                break;

            if (form is Pair pair)
                AddDefinition(pair, uri, documentation, source, definitions);

            offset += consumed;
        }

        return new OpenDocument(text, version, definitions, diagnostics);
    }

    private static void AddDefinition(
        Pair form,
        string uri,
        string? documentation,
        Util.SourceDocument source,
        ICollection<SourceDefinition> definitions)
    {
        string formName = form.car?.ToString() ?? string.Empty;
        if (formName is not ("define" or "define-syntax" or "macro"))
            return;

        var arguments = form.CdrPair?.car;
        string name;
        bool isProcedure = false;
        bool isKeyword = formName is "define-syntax" or "macro";
        string signature;

        if (formName == "define" && arguments is Pair procedure && procedure.car is Symbol procedureName)
        {
            name = procedureName.ToString();
            isProcedure = true;
            signature = $"(define {Util.Dump(procedure)})";
        }
        else if (arguments is Symbol variableName)
        {
            name = variableName.ToString();
            signature = $"({formName} {name} ...)";
        }
        else
        {
            return;
        }

        var span = Util.GetSource(form) ?? source.GetSpan(0, 0);
        int formOffset = OffsetAt(source.Text, span.StartLine - 1, span.StartColumn - 1);
        int nameOffset = FindIdentifier(source.Text, name, formOffset);
        var range = RangeAtOffset(source, nameOffset, nameOffset + name.Length);
        definitions.Add(new SourceDefinition(name, uri, range, documentation, signature, isProcedure, isKeyword));
    }

    private static void FindUnmatchedClosers(string text, Util.SourceDocument source, ICollection<LspDiagnostic> diagnostics)
    {
        var delimiters = new Stack<(char Expected, int Offset)>();
        bool inString = false;
        bool escaped = false;
        bool inComment = false;

        for (int index = 0; index < text.Length; index++)
        {
            char current = text[index];
            if (inComment)
            {
                if (current is '\r' or '\n')
                    inComment = false;
                continue;
            }

            if (inString)
            {
                if (escaped)
                    escaped = false;
                else if (current == '\\')
                    escaped = true;
                else if (current == '"')
                    inString = false;
                continue;
            }

            if (text.AsSpan(index).StartsWith("#|", StringComparison.Ordinal))
            {
                int depth = 1;
                index += 2;
                while (index < text.Length && depth > 0)
                {
                    if (text.AsSpan(index).StartsWith("#|", StringComparison.Ordinal))
                    {
                        depth++;
                        index += 2;
                    }
                    else if (text.AsSpan(index).StartsWith("|#", StringComparison.Ordinal))
                    {
                        depth--;
                        index += 2;
                    }
                    else
                    {
                        index++;
                    }
                }
                index--;
                continue;
            }

            if (current == ';')
            {
                inComment = true;
                continue;
            }
            if (current == '"')
            {
                inString = true;
                continue;
            }
            if (current == '#' && index + 1 < text.Length && text[index + 1] == '\\')
            {
                index = SkipCharacterLiteral(text, index + 2) - 1;
                continue;
            }

            if (current == '(')
                delimiters.Push((')', index));
            else if (current == '[')
                delimiters.Push((']', index));
            else if (current == '{')
                delimiters.Push(('}', index));
            else if (current is ')' or ']' or '}')
            {
                if (delimiters.Count > 0 && delimiters.Peek().Expected == current)
                    delimiters.Pop();
                else
                {
                    var range = RangeAtOffset(source, index, index + 1);
                    diagnostics.Add(new LspDiagnostic(range, 1, "lisp", $"Unmatched closing delimiter '{current}'."));
                }
            }
        }

        if (delimiters.TryPeek(out var unclosed))
        {
            var range = RangeAtOffset(source, text.Length, text.Length);
            diagnostics.Add(new LspDiagnostic(
                range,
                1,
                "lisp",
                $"Unclosed expression; expected '{unclosed.Expected}'."));
        }
    }

    private static int SkipCharacterLiteral(string text, int offset)
    {
        if (offset >= text.Length)
            return offset;
        if (!char.IsLetter(text[offset]))
            return offset + 1;

        while (offset < text.Length && !IsTokenDelimiter(text[offset]))
            offset++;
        return offset;
    }

    private static bool IsCallable(object value) => value is Closure or Primitive;

    private static string DescribeValue(string name, object value)
    {
        if (value is Closure closure)
            return $"({name}{FormatParameterSuffix(closure)})";
        if (Prim.GetDocumentation(name) is { } documentation)
            return documentation;
        return value.GetType().Name;
    }

    private static string? GetValueDocumentation(object value) =>
        value is Closure { DocComment: { Length: > 0 } documentation }
            ? documentation
            : null;

    private static string FormatParameterSuffix(Closure closure)
    {
        if (closure.ids is null || Pair.IsNull(closure.ids))
            return string.Empty;

        string parameters = Util.Dump(closure.ids);
        return parameters.Length > 1 ? $" {parameters[1..^1]}" : string.Empty;
    }

    private static string? WordAt(string text, int offset)
    {
        if (text.Length == 0)
            return null;
        if (offset == text.Length || (offset < text.Length && IsTokenDelimiter(text[offset])))
        {
            if (offset == 0 || IsTokenDelimiter(text[offset - 1]))
                return null;
            offset--;
        }

        int start = offset;
        while (start > 0 && !IsTokenDelimiter(text[start - 1]))
            start--;
        int end = offset + 1;
        while (end < text.Length && !IsTokenDelimiter(text[end]))
            end++;
        return text[start..end];
    }

    private static bool IsTokenDelimiter(char value) =>
        char.IsWhiteSpace(value) || value is '(' or ')' or '[' or ']' or '{' or '}' or '"' or '\'' or '`' or ',' or ';' or '#';

    private static int FindIdentifier(string text, string name, int start)
    {
        int index = text.IndexOf(name, Math.Clamp(start, 0, text.Length), StringComparison.Ordinal);
        return index < 0 ? Math.Clamp(start, 0, text.Length) : index;
    }

    private static LspRange RangeFromSpan(SourceSpan span) =>
        new(new LspPosition(Math.Max(0, span.StartLine - 1), Math.Max(0, span.StartColumn - 1)),
            new LspPosition(Math.Max(0, span.EndLine - 1), Math.Max(0, span.EndColumn - 1)));

    private static LspRange RangeAtOffset(Util.SourceDocument source, int start, int end) =>
        RangeFromSpan(source.GetSpan(start, end));

    private static int OffsetAt(string text, int line, int character)
    {
        if (line < 0 || character < 0)
            return 0;

        int offset = 0;
        for (int currentLine = 0; currentLine < line && offset < text.Length; currentLine++)
        {
            int newline = text.IndexOf('\n', offset);
            offset = newline < 0 ? text.Length : newline + 1;
        }

        int lineEnd = text.IndexOf('\n', offset);
        if (lineEnd < 0)
            lineEnd = text.Length;
        if (lineEnd > offset && text[lineEnd - 1] == '\r')
            lineEnd--;
        return Math.Min(offset + character, lineEnd);
    }

    private static LspPosition PositionAt(string text, int offset)
    {
        offset = Math.Clamp(offset, 0, text.Length);
        int line = 0;
        int lineStart = 0;
        for (int index = 0; index < offset; index++)
        {
            if (text[index] == '\n')
            {
                line++;
                lineStart = index + 1;
            }
        }
        return new LspPosition(line, offset - lineStart);
    }

    private sealed record OpenDocument(
        string Text,
        int Version,
        IReadOnlyList<SourceDefinition> Definitions,
        IReadOnlyList<LspDiagnostic> Diagnostics);

    private sealed record SourceDefinition(
        string Name,
        string Uri,
        LspRange Range,
        string? Documentation,
        string Signature,
        bool IsProcedure,
        bool IsKeyword);

    private sealed record CompletionCandidate(string Label, int Kind, string? Detail, string? Documentation);
}

public sealed record LspPosition(int Line, int Character);
public sealed record LspRange(LspPosition Start, LspPosition End);
public sealed record LspTextEdit(LspRange Range, string NewText);
public sealed record LspCompletionItem(
    string Label,
    int Kind,
    string? Detail,
    string? Documentation,
    LspTextEdit TextEdit,
    string SortText);
public sealed record LspDiagnostic(LspRange Range, int Severity, string Source, string Message);
public sealed record LspMarkupContent(string Kind, string Value);
public sealed record LspHover(LspMarkupContent Contents, LspRange? Range = null);
public sealed record LspLocation(string Uri, LspRange Range);
