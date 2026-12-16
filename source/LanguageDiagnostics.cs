namespace Lisp;

// This deliberately analyzes only syntax whose evaluation rules are known.
internal static class LanguageDiagnostics
{
    private sealed record Node(string? Atom, int Start, int End, List<Node>? Items = null, bool Infix = false);
    private sealed record Binding(int? Min = null, int? Max = null);

    public static IReadOnlyList<LspDiagnostic> Analyze(
        string text, IEnumerable<string> documents, IEnumerable<(string Name, object Value)> bindings,
        IEnumerable<string> macros, IEnumerable<string> infixOperators)
    {
        var globals = new Dictionary<string, Binding>(StringComparer.Ordinal);
        foreach (var (name, value) in bindings)
            globals[name] = value is Closure closure && (value.GetType() == typeof(Closure) || value is VmClosure)
                ? Parameters(closure.ids) : new Binding();
        var macroNames = new HashSet<string>(macros, StringComparer.Ordinal);
        var operators = new HashSet<string>(infixOperators, StringComparer.Ordinal) { "+", "-", "*", "/" };
        var assignedNames = new HashSet<string>(StringComparer.Ordinal);
        var forms = new List<Node>();
        foreach (string document in documents)
        {
            var parsed = new Reader(document, operators).ReadAll();
            if (ReferenceEquals(document, text))
                forms = parsed;
            foreach (var form in parsed)
            {
                CollectDefinition(form, globals, macroNames);
                CollectAssignments(form, assignedNames);
            }
        }

        var analyzer = new Analyzer(text, macroNames, assignedNames);
        foreach (var form in forms)
            analyzer.Visit(form, globals);
        return analyzer.Diagnostics;
    }

    private static void CollectDefinition(Node form, Dictionary<string, Binding> scope, HashSet<string> macros)
    {
        if (form.Items is not { Count: >= 2 } items)
            return;
        string? kind = items[0].Atom;
        if (kind == "begin")
        {
            foreach (var child in items.Skip(1))
                CollectDefinition(child, scope, macros);
            return;
        }
        if (kind is "define-syntax" or "macro")
        {
            if (items[1].Atom is { } macro)
                macros.Add(macro);
            return;
        }
        if (kind != "define")
            return;

        string? name = items[1].Atom;
        Binding binding = new();
        if (items[1].Items is { Count: > 0 } signature)
        {
            name = signature[0].Atom;
            binding = Parameters(signature.Skip(1).ToList());
        }
        else if (items.Count >= 3 && items[2].Items is { Count: >= 2 } lambda &&
                 lambda[0].Atom == "lambda")
        {
            binding = Parameters(lambda[1]);
        }
        if (name is null)
            return;
        // Existing or repeated definitions may be rebound, so their arity is unknown.
        if (!scope.TryAdd(name, binding))
            scope[name] = new Binding();
    }

    private static void CollectAssignments(Node node, HashSet<string> assignedNames)
    {
        if (node.Items is not { } items)
            return;
        if (items.Count >= 2 && items[0].Atom == "set!" && items[1].Atom is { } name)
            assignedNames.Add(name);
        foreach (var child in items)
            CollectAssignments(child, assignedNames);
    }

    private static Binding Parameters(Node node) =>
        node.Atom is not null ? new Binding(0, null) :
        node.Items is { } items ? Parameters(items) : new Binding();

    private static Binding Parameters(Pair? parameters)
    {
        int count = 0;
        var visited = new HashSet<Pair>(ReferenceEqualityComparer.Instance);
        while (!Pair.IsNull(parameters))
        {
            if (!visited.Add(parameters!) || parameters!.car is not Symbol symbol)
                return new Binding();
            if (symbol.ToString() == ".")
                return parameters.CdrPair is { car: Symbol rest, cdr: null } && rest.ToString() != "."
                    ? new Binding(count, null) : new Binding();
            count++;
            if (parameters.cdr is Symbol tail)
                return tail.ToString() == "." ? new Binding() : new Binding(count, null);
            if (parameters.cdr is not null and not Pair)
                return new Binding();
            parameters = parameters.CdrPair;
        }
        return new Binding(count, count);
    }

    private static Binding Parameters(List<Node> items)
    {
        int dot = items.FindIndex(item => item.Atom == ".");
        if (dot >= 0)
            return dot == items.Count - 2 && items[^1].Atom is not null
                ? new Binding(dot, null) : new Binding();
        return items.All(item => item.Atom is not null)
            ? new Binding(items.Count, items.Count) : new Binding();
    }

    private sealed class Analyzer(string text, HashSet<string> macros, HashSet<string> assignedNames)
    {
        public List<LspDiagnostic> Diagnostics { get; } = [];
        private readonly Util.SourceDocument _source = new(text, null);

        private void Report(Node node, string message)
        {
            var span = _source.GetSpan(node.Start, node.End);
            Diagnostics.Add(new LspDiagnostic(
                new LspRange(new LspPosition(span.StartLine - 1, span.StartColumn - 1),
                    new LspPosition(span.EndLine - 1, span.EndColumn - 1)), 2, "lisp", message));
        }

        public void Visit(Node node, Dictionary<string, Binding> scope)
        {
            if (node.Infix)
            {
                foreach (var child in node.Items ?? [])
                    Visit(child, scope);
                return;
            }
            if (node.Atom is { } atom)
            {
                if (!scope.ContainsKey(atom) && !macros.Contains(atom))
                    Report(node, $"Possibly unbound name '{atom}'; check its spelling or define it before use.");
                return;
            }
            if (node.Items is not { Count: > 0 } items)
                return;
            string? head = items[0].Atom;
            int count = items.Count - 1;
            if (head is "quote" or "quasiquote" or "define-syntax" or "macro" or "syntax-rules"
                or "let-syntax" or "letrec-syntax" or "define-library" or "import"
                or "case" or "cond" or "do")
                return;
            if (head == "define")
            {
                if (items.Count < 3) return;
                if (items[1].Items is { Count: > 0 } signature)
                {
                    var inner = Copy(scope);
                    AddParameters(signature.Skip(1), inner);
                    VisitBody(items.Skip(2), inner);
                }
                else
                    foreach (var value in items.Skip(2)) Visit(value, scope);
                return;
            }
            if (head == "lambda")
            {
                if (items.Count < 3)
                {
                    Report(items[0], "lambda expects parameters and at least one body expression.");
                    return;
                }
                var inner = Copy(scope);
                AddParameters(items[1].Items ?? [items[1]], inner);
                VisitBody(items.Skip(2), inner);
                return;
            }
            if (head is "let" or "let*" or "letrec" or "letrec*")
            {
                VisitLet(items, scope, head);
                return;
            }
            if (head == "if")
            {
                if (count is < 2 or > 3)
                    Report(items[0], $"if expects 2 or 3 arguments; got {count}.");
                foreach (var child in items.Skip(1)) Visit(child, scope);
                return;
            }
            if (head == "set!")
            {
                if (count != 2)
                    Report(items[0], $"set! expects 2 arguments; got {count}.");
                if (items.Count > 1)
                {
                    if (items[1].Atom is null)
                        Report(items[1], "set! expects a name as its first argument.");
                    else
                        Visit(items[1], scope);
                }
                foreach (var child in items.Skip(2)) Visit(child, scope);
                return;
            }
            if (head is "begin" or "and" or "or")
            {
                VisitBody(items.Skip(1), Copy(scope));
                return;
            }
            // Macro operands are syntax, not necessarily expressions. Unknown calls
            // may also be macros loaded later, so don't interpret their operands.
            if (head is not null && macros.Contains(head))
                return;
            if (head is not null && !scope.ContainsKey(head))
            {
                Visit(items[0], scope);
                return;
            }
            if (head is not null && scope.TryGetValue(head, out var binding) &&
                !assignedNames.Contains(head) &&
                binding.Min is int min && (count < min || binding.Max is int max && count > max) &&
                !items.Any(item => item.Atom == "."))
            {
                string expected = binding.Max == min ? $"exactly {min}" : $"at least {min}";
                Report(items[0], $"'{head}' expects {expected} argument(s); got {count}. Check the call or definition.");
            }
            foreach (var child in items) Visit(child, scope);
        }

        private void VisitBody(IEnumerable<Node> body, Dictionary<string, Binding> scope)
        {
            var forms = body.ToList();
            foreach (var form in forms)
                CollectDefinition(form, scope, macros);
            foreach (var form in forms)
                Visit(form, scope);
        }

        private void VisitLet(List<Node> items, Dictionary<string, Binding> scope, string kind)
        {
            int bindingIndex = items.Count > 1 && items[1].Atom is not null ? 2 : 1;
            if (items.Count <= bindingIndex || items[bindingIndex].Items is not { } bindings)
                return;
            var inner = Copy(scope);
            if (bindingIndex == 2 && items[1].Atom is { } name)
                inner[name] = new Binding();
            if (kind is "letrec" or "letrec*")
                foreach (var binding in bindings) AddBinding(binding, inner);
            foreach (var binding in bindings)
            {
                if (binding.Items is not { Count: 2 } pair || pair[0].Atom is null)
                    continue;
                Visit(pair[1], kind == "let" ? scope : inner);
                if (kind == "let*") AddBinding(binding, inner);
            }
            foreach (var binding in bindings) AddBinding(binding, inner);
            VisitBody(items.Skip(bindingIndex + 1), inner);
        }

        private static Dictionary<string, Binding> Copy(Dictionary<string, Binding> scope) =>
            new(scope, StringComparer.Ordinal);

        private static void AddBinding(Node node, Dictionary<string, Binding> scope)
        {
            if (node.Items is { Count: > 0 } items && items[0].Atom is { } name)
                scope[name] = new Binding();
        }

        private static void AddParameters(IEnumerable<Node> nodes, Dictionary<string, Binding> scope)
        {
            foreach (var node in nodes)
                if (node.Atom is { } name && name != ".")
                    scope[name] = new Binding();
        }
    }

    private sealed class Reader(string text, HashSet<string> infixOperators)
    {
        private int _pos;
        public List<Node> ReadAll()
        {
            var nodes = new List<Node>();
            while (true)
            {
                SkipTrivia();
                if (_pos >= text.Length) return nodes;
                int before = _pos;
                nodes.Add(Read());
                if (_pos <= before) return nodes;
            }
        }

        private void SkipTrivia()
        {
            while (_pos < text.Length)
            {
                if (char.IsWhiteSpace(text[_pos])) { _pos++; continue; }
                if (text[_pos] == ';')
                {
                    while (_pos < text.Length && text[_pos] is not '\n' and not '\r') _pos++;
                    continue;
                }
                if (_pos + 1 < text.Length && text.AsSpan(_pos).StartsWith("#|"))
                {
                    _pos += 2;
                    int depth = 1;
                    while (_pos < text.Length && depth > 0)
                    {
                        if (text.AsSpan(_pos).StartsWith("#|")) { depth++; _pos += 2; }
                        else if (text.AsSpan(_pos).StartsWith("|#")) { depth--; _pos += 2; }
                        else _pos++;
                    }
                    continue;
                }
                break;
            }
        }

        private Node Read()
        {
            SkipTrivia();
            int start = _pos;
            if (_pos >= text.Length) return new Node(null, start, start);
            char ch = text[_pos++];
            if (ch == '(')
            {
                var items = new List<Node>();
                while (true)
                {
                    SkipTrivia();
                    if (_pos >= text.Length) break;
                    if (text[_pos] == ')') { _pos++; break; }
                    items.Add(Read());
                }
                return new Node(null, start, _pos, items);
            }
            if (ch is '\'' or '`' or ',')
            {
                if (ch == ',' && _pos < text.Length && text[_pos] == '@') _pos++;
                Read();
                return new Node(null, start, _pos);
            }
            if (ch == '"')
            {
                while (_pos < text.Length)
                {
                    char c = text[_pos++];
                    if (c == '\\' && _pos < text.Length) _pos++;
                    else if (c == '"') break;
                }
                return new Node(null, start, _pos);
            }
            if (ch == '[')
            {
                while (_pos < text.Length && text[_pos++] != ']') { }
                return new Node(null, start, _pos);
            }
            if (ch == '{')
            {
                var items = new List<Node>();
                while (true)
                {
                    SkipTrivia();
                    if (_pos >= text.Length) break;
                    if (text[_pos] == '}') { _pos++; break; }
                    items.Add(InfixGroup(Read()));
                }
                return new Node(null, start, _pos, items, Infix: true);
            }
            if (ch == '\\')
            {
                while (_pos < text.Length && text[_pos] != '.') _pos++;
                if (_pos < text.Length) { _pos++; Read(); }
                return new Node(null, start, _pos);
            }
            if (ch == '#' && _pos < text.Length && text[_pos] == '(')
            {
                Read();
                return new Node(null, start, _pos);
            }
            if (ch == '#' && _pos < text.Length && text[_pos] == '\\')
            {
                _pos++;
                if (_pos < text.Length && !char.IsLetter(text[_pos])) _pos++;
                else while (_pos < text.Length && char.IsLetter(text[_pos])) _pos++;
                return new Node(null, start, _pos);
            }
            if (ch is ')' or ']' or '}') return new Node(null, start, _pos);
            while (_pos < text.Length && !char.IsWhiteSpace(text[_pos]) &&
                   text[_pos] is not '(' and not ')' and not '[' and not ']' and not '{' and not '}' and not '"' and not '\'' and not '`' and not ',' and not ';')
                _pos++;
            string token = text[start.._pos];
            bool literal = ch == '#' || char.IsDigit(ch) ||
                ch == '-' && token.Length > 1 && char.IsDigit(token[1]) ||
                token is "+inf.0" or "-inf.0" or "+nan.0" or "-nan.0" ||
                ch is '+' or '-' && token.EndsWith('i') && Util.Parse(token, out _) is not Symbol;
            return new Node(literal ? null : token, start, _pos);
        }

        private Node InfixGroup(Node node)
        {
            if (node.Items is not { Count: > 0 } items || node.Infix ||
                (items.Count > 1 && (items[1].Atom is not { } op || !infixOperators.Contains(op))))
                return node;
            return node with { Items = items.Select(InfixGroup).ToList(), Infix = true };
        }
    }
}
