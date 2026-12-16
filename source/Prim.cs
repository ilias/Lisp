using System.Xml;
using System.Collections.Frozen;
using System.Net.Http;
using System.Text.Json;

namespace Lisp;

public class Prim(Primitive prim, Pair? args) : Expression
{
    public Primitive PrimDelegate => prim;
    public Pair? Rands => args;

    public override object Eval(Env env)
    {
        InterpreterContext.RecordPrimCall();
        return prim(Eval_Rands(args, env)!);
    }

    public override string ToString() => Util.Dump("prim", prim, args);

    public const string PrimitiveRegistryVersion = "2026.04";
    public const string DefaultPrimitiveProfile = "full";

    private static readonly FrozenDictionary<string, Primitive> _allPrimitives = new Dictionary<string, Primitive>(StringComparer.Ordinal)
    {
        ["LESSTHAN"] = LessThan_prim,
        ["new"] = New_Prim,
        ["get"] = Get_Prim,
        ["set"] = Set_Prim,
        ["call"] = Call_Prim,
        ["call-static"] = Call_Static_Prim,
        ["load-package"] = LoadPackage_Prim,
        ["env"] = Env_Prim,
        ["infix!"] = Infix_Prim,
        ["disasm"] = Disasm_Prim,
        ["disasm-threshold"] = DisasmThreshold_Prim,
        ["disasm-profile"] = DisasmProfile_Prim,
        ["doc"] = Doc_Prim,
        ["apropos"] = Apropos_Prim,
        ["car"] = Car_Prim,
        ["cdr"] = Cdr_Prim,
        ["null?"] = NullQ_Prim,
        ["pair?"] = PairQ_Prim,
        ["cons"] = Cons_Prim,
        ["not"] = Not_Prim,
        ["+"] = Add_Prim,
        ["-"] = Sub_Prim,
        ["*"] = Mul_Prim,
        ["/"] = Div_Prim,
        ["<"] = Lt_Prim,
        [">"] = Gt_Prim,
        ["<="] = Le_Prim,
        [">="] = Ge_Prim,
        ["zero?"] = ZeroQ_Prim,
        ["number?"] = NumberQ_Prim,
        ["eqv?"] = EqvQ_Prim,
        ["todouble"] = ToDouble_Prim,
        ["tointeger"] = ToInt_Prim,
        ["="] = Eq_Prim,
        ["equal?"] = EqualQ_Prim,
        ["escape-continuation"] = EscapeContinuation_Prim,
        ["escape-continuation/tag"] = EscapeContinuationTag_Prim,
        ["dynamic-wind-body"] = DynamicWindBody_Prim,
        ["call/cc-full"] = CallCCFull_Prim,
        ["%raise"] = Raise_Prim,
        ["%raise-continuable"] = RaiseContinuable_Prim,
        ["%try-handler"] = TryHandler_Prim,
        ["%make-error-object"] = MakeErrorObject_Prim,
        ["error-object?"] = ErrorObjectQ_Prim,
        ["error-object-message"] = ErrorObjectMessage_Prim,
        ["error-object-irritants"] = ErrorObjectIrritants_Prim,
        ["exact?"] = ExactQ_Prim,
        ["inexact?"] = InexactQ_Prim,
        ["rational?"] = RationalQ_Prim,
        ["integer?"] = IntegerQ_Prim,
        ["real?"] = RealQ_Prim,
        ["complex?"] = ComplexQ_Prim,
        ["isPrime"] = IsPrime_Prim,
        ["exact->inexact"] = ExactToInexact_Prim,
        ["inexact->exact"] = InexactToExact_Prim,
        ["p-adic"] = PAdic_Prim,
        ["numerator"] = Numerator_Prim,
        ["denominator"] = Denominator_Prim,
        ["real-part"] = RealPart_Prim,
        ["imag-part"] = ImagPart_Prim,
        ["make-rectangular"] = MakeRect_Prim,
        ["make-polar"] = MakePolar_Prim,
        ["magnitude"] = Magnitude_Prim,
        ["angle"] = Angle_Prim,
        ["floor"] = Floor_Prim,
        ["ceiling"] = Ceiling_Prim,
        ["round"] = Round_Prim,
        ["truncate"] = Truncate_Prim,
        ["load"] = Load_Prim,
        ["->string"] = ToStringEnhanced_Prim,
        ["->int"] = ToIntEnhanced_Prim,
        ["->double"] = ToDoubleEnhanced_Prim,
        ["->bool"] = ToBool_Prim,
        ["typeof"] = TypeOf_Prim,
        ["cast"] = Cast_Prim,
        ["define-library"] = DefineLibrary_Prim,
        ["import"] = Import_Prim,
        ["env-set!"] = EnvSet_Prim,
        ["env-ref"] = EnvRef_Prim,
        ["values"] = Values_Prim,
        ["%values"] = Values_Prim,
        ["call-with-values"] = CallWithValues_Prim,
        ["%call-with-values"] = CallWithValues_Prim,
        ["http-get"] = HttpGet_Prim,
        ["http-post"] = HttpPost_Prim,
        ["http-get-json"] = HttpGetJson_Prim,
        ["http-post-json"] = HttpPostJson_Prim,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static readonly IReadOnlyDictionary<string, Primitive> list = _allPrimitives;

    private static readonly FrozenDictionary<string, FrozenSet<string>> _primitiveProfiles =
        CreatePrimitiveProfiles();

    private static FrozenDictionary<string, FrozenSet<string>> CreatePrimitiveProfiles()
    {
        var core = new HashSet<string>(StringComparer.Ordinal)
        {
            "exact?", "inexact?", "number?", "rational?", "integer?", "real?", "complex?", "isPrime",
            "floor", "ceiling", "round", "truncate",
            "exact->inexact", "inexact->exact",
            "p-adic",
            "numerator", "denominator",
            "real-part", "imag-part", "make-rectangular", "make-polar", "magnitude", "angle",
            "error-object?", "error-object-message", "error-object-irritants",
            "%raise", "%raise-continuable", "%try-handler", "%make-error-object",
            "load", "new", "infix!",
            "load-package",
            "->string", "->int", "->double", "->bool", "typeof", "cast",
            "define-library", "import", "env-set!", "env-ref",
            "values", "call-with-values",
        };

        core.IntersectWith(_allPrimitives.Keys);

        return new Dictionary<string, FrozenSet<string>>(StringComparer.Ordinal)
        {
            ["full"] = _allPrimitives.Keys.ToFrozenSet(StringComparer.Ordinal),
            ["core"] = core.ToFrozenSet(StringComparer.Ordinal),
        }.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public static string ResolvePrimitiveProfile(string? profileName)
    {
        var normalized = string.IsNullOrWhiteSpace(profileName)
            ? DefaultPrimitiveProfile
            : profileName.Trim().ToLowerInvariant();
        return _primitiveProfiles.ContainsKey(normalized) ? normalized : DefaultPrimitiveProfile;
    }

    public static IEnumerable<string> GetPrimitiveNamesForProfile(string? profileName = null)
    {
        var normalized = ResolvePrimitiveProfile(profileName);
        return _primitiveProfiles[normalized];
    }

    public static IEnumerable<string> GetPrimitiveProfiles()
        => _primitiveProfiles.Keys;

    public static bool TryGetPrimitive(string name, out Primitive primitive)
        => _allPrimitives.TryGetValue(name, out primitive!);

    public static string? GetDocumentation(string name) =>
        _primDocs.TryGetValue(name, out var documentation) ? documentation : null;

    internal static string GetPrimitiveDisplayName(Primitive primitive)
    {
        string? fallback = null;
        foreach (var (name, candidate) in _allPrimitives)
        {
            if (candidate != primitive)
                continue;

            fallback ??= name;
            if (_primDocs.ContainsKey(name) && !name.StartsWith('%'))
                return name;
        }

        return fallback ?? primitive.Method.Name;
    }

    internal static string? GetShortDescription(Primitive primitive)
    {
        string displayName = GetPrimitiveDisplayName(primitive);
        if (_primDocs.TryGetValue(displayName, out var displayDocumentation))
        {
            int displayArrow = displayDocumentation.IndexOf('→');
            return (displayArrow >= 0 ? displayDocumentation[(displayArrow + 1)..] : displayDocumentation).Trim();
        }

        foreach (var (name, candidate) in _allPrimitives)
        {
            if (candidate != primitive || !_primDocs.TryGetValue(name, out var documentation))
                continue;

            int arrow = documentation.IndexOf('→');
            return (arrow >= 0 ? documentation[(arrow + 1)..] : documentation).Trim();
        }

        return null;
    }

    public static object New_Prim(Pair args)
    {
        var type = Util.GetType(args.car!.ToString()!) ?? throw new LispException($"Unknown type: {args.car}");
        try
        {
            if (Pair.IsNull(args.cdr))
                return Activator.CreateInstance(type)!;
            var ctorArgs = args.CdrPair!.ToArray();
            for (int ci = 0; ci < ctorArgs.Length; ci++)
                if (ctorArgs[ci] is Symbol) ctorArgs[ci] = ctorArgs[ci].ToString()!;
            return Activator.CreateInstance(type, ctorArgs)!;
        }
        catch (TargetInvocationException tie)
        {
            throw ExceptionDisplay.WrapHostException(tie.InnerException ?? tie, $"new {type.FullName}");
        }
        catch (Exception ex)
        {
            throw ExceptionDisplay.WrapHostException(ex, $"new {type.FullName}");
        }
    }

    public static object LessThan_prim(Pair args) => Arithmetic.LessThan(args.car!, args.CdrPair!.car!);

    public static object Values_Prim(Pair args)
    {
        var values = Pair.IsNull(args) ? [] : args.ToArray();
        return values.Length == 1 ? values[0]! : new MultipleValues(values);
    }

    public static object CallWithValues_Prim(Pair args)
    {
        var callArgs = Pair.IsNull(args) ? [] : args.ToArray();
        if (callArgs.Length != 2)
            throw new LispException($"call-with-values: expected 2 arguments, got {callArgs.Length}");

        var producer = callArgs[0]
            ?? throw new LispException("call-with-values: expected a producer procedure");
        var consumer = callArgs[1]
            ?? throw new LispException("call-with-values: expected a consumer procedure");

        var produced = CallProcedure(producer, null);
        var consumerArgs = produced is MultipleValues multiple
            ? ToPair(multiple.Values)
            : new Pair(produced);
        return CallProcedure(consumer, consumerArgs);
    }

    private static object CallProcedure(object procedure, Pair? args) => procedure switch
    {
        Closure closure => ResolveTailCalls(closure.Eval(args)),
        Primitive primitive => primitive(args ?? Pair.Empty),
        _ => throw new LispException("call-with-values: expected a procedure"),
    };

    private static object ResolveTailCalls(object result)
    {
        while (result is TailCall tailCall)
        {
            InterpreterContext.RecordTailCall();
            result = tailCall.Closure.Eval(tailCall.Args);
        }

        return result;
    }

    private static Pair ToPair(IReadOnlyList<object?> values)
    {
        Pair? head = null;
        Pair? tail = null;
        foreach (var value in values)
            Pair.AppendTail(ref head, ref tail, value);
        return head ?? Pair.Empty;
    }

    // Undo the internal syntax-rules normalization (merged "x..." symbols, "_" head, ?wcN wildcards).
    private static object? RestoreSyntaxForm(object? node, bool isHead = false)
    {
        if (node is Pair p)
        {
            var items = new List<object?>();
            bool first = true;
            foreach (object? item in p)
            {
                if (first && isHead) items.Add(item);
                else if (item is Pair) items.Add(RestoreSyntaxForm(item));
                else if (item != null && item.ToString() is { } s)
                {
                    if (s.StartsWith("?wc")) items.Add(Symbol.Create("_"));
                    else if (s.Length > 3 && s.EndsWith("...") && !s.StartsWith("..."))
                    { items.Add(Symbol.Create(s[..^3])); items.Add(Symbol.Create("...")); }
                    else items.Add(item);
                }
                else items.Add(item);
                first = false;
            }
            return ToPair(items);
        }
        return node;
    }

    private static void PrintMacroDefinition(string name, object? def)
    {
        if (def is not Pair rest)
        {
            ConsoleOutput.Writer.WriteLine($"(define-syntax {name} {Util.Dump(def)})");
            return;
        }

        var lits = rest.car is Pair lp ? Util.Dump(RestoreSyntaxForm(lp)) : "()";
        ConsoleOutput.Writer.WriteLine($"(define-syntax {name}");
        ConsoleOutput.Writer.WriteLine($"  (syntax-rules {lits}");
        if (rest.cdr is Pair clauses)
        {
            var clauseList = clauses.ToArray();
            for (int i = 0; i < clauseList.Length; i++)
            {
                if (clauseList[i] is not Pair clause)
                    continue;
                var pattern = RestoreSyntaxForm(clause.car, isHead: false);
                if (pattern is Pair pp && pp.car != null)
                    pattern = new Pair(Symbol.Create(name), pp.CdrPair);
                var tmpl = RestoreSyntaxForm(clause.CdrPair?.car);
                var text = $"({Util.Dump(pattern)} {Util.Dump(tmpl)})";
                ConsoleOutput.Writer.WriteLine($"    {text}{(i == clauseList.Length - 1 ? "))" : "")}");
            }
        }
        else
            ConsoleOutput.Writer.WriteLine("    ))");
    }

    private static void PrintClosureDefinition(Closure closure, string name)
    {
        bool pp = ConsoleOutput.PrettyPrint;

        if (!string.IsNullOrEmpty(closure.DocComment))
            ConsoleOutput.Writer.WriteLine(closure.DocComment);

        // Build the "(define (name args...)" head.
        var head = new StringBuilder("(define (");
        head.Append(name);
        if (closure.ids != null)
            foreach (object p in closure.ids)
            { head.Append(' '); head.Append(p); }
        head.Append(')');

        if (!pp || closure.rawBody == null)
        {
            // Flat output (original behaviour).
            if (closure.rawBody != null)
                foreach (object b in closure.rawBody)
                { head.Append(' '); head.Append(Util.Dump(b)); }
            head.Append(')');
            ConsoleOutput.Writer.WriteLine(head);
        }
        else
        {
            // Pretty-print each body form indented under the head.
            int bodyIndent = 2;
            string indent = new string(' ', bodyIndent);
            ConsoleOutput.Writer.WriteLine(head);
            var bodyItems = closure.rawBody.ToArray();
            for (int i = 0; i < bodyItems.Length; i++)
            {
                bool isLast = i == bodyItems.Length - 1;
                var ppBody = Util.PrettyPrint(bodyItems[i], bodyIndent);
                ConsoleOutput.Writer.Write(indent);
                ConsoleOutput.Writer.WriteLine(isLast ? ppBody + ")" : ppBody);
            }
            if (bodyItems.Length == 0) ConsoleOutput.Writer.WriteLine(")");
        }
    }

    private static string BuildSignature(Closure closure, string name)
    {
        var sb = new StringBuilder("(");
        sb.Append(name);
        if (closure.ids != null)
            foreach (object p in closure.ids)
            { sb.Append(' '); sb.Append(p); }
        sb.Append(')');
        return sb.ToString();
    }

    private static string FirstDocLine(string? doc)
    {
        if (string.IsNullOrEmpty(doc)) return "";
        foreach (var line in doc.Split('\n'))
        {
            var trimmed = line.TrimStart(';', ' ');
            if (trimmed.Length > 0) return trimmed;
        }
        return "";
    }

    private static readonly Dictionary<string, string> _primDocs = new()
    {
        // Pairs and lists
        ["car"]                   = "(car pair) → Return the first element of a pair.",
        ["cdr"]                   = "(cdr pair) → Return the second element (tail) of a pair.",
        ["cons"]                  = "(cons a b) → Construct a new pair with car=a and cdr=b.",
        ["null?"]                 = "(null? x) → #t if x is the empty list.",
        ["pair?"]                 = "(pair? x) → #t if x is a non-null pair.",
        ["not"]                   = "(not x) → #t if x is #f, else #f.",

        // Arithmetic
        ["+"]                     = "(+ x ...) → Sum of all arguments. Returns 0 with no args.",
        ["-"]                     = "(- x y ...) → Subtract, or negate a single argument.",
        ["*"]                     = "(* x ...) → Product of all arguments. Returns 1 with no args.",
        ["/"]                     = "(/ x y ...) → Divide, or invert a single argument.",
        ["<"]                     = "(< x y ...) → #t if arguments are strictly increasing.",
        [">"]                     = "(> x y ...) → #t if arguments are strictly decreasing.",
        ["<="]                    = "(<= x y ...) → #t if arguments are non-decreasing.",
        [">="]                    = "(>= x y ...) → #t if arguments are non-increasing.",
        ["="]                     = "(= x y ...) → Numeric equality across all numeric types.",
        ["LESSTHAN"]              = "(LESSTHAN x y) → Low-level less-than predicate for the bytecode VM.",
        ["zero?"]                 = "(zero? x) → #t if x is numerically zero.",
        ["floor"]                 = "(floor x) → Round toward negative infinity.",
        ["ceiling"]               = "(ceiling x) → Round toward positive infinity.",
        ["round"]                 = "(round x) → Round to nearest integer, ties to even.",
        ["truncate"]              = "(truncate x) → Round toward zero.",
        ["numerator"]             = "(numerator x) → Numerator of a rational (or exact equivalent of inexact).",
        ["denominator"]           = "(denominator x) → Denominator of a rational.",
        ["exact->inexact"]        = "(exact->inexact x) → Convert exact number to inexact (floating-point).",
        ["inexact->exact"]        = "(inexact->exact x) → Convert inexact number to exact rational.",
        ["exact"]                 = "(exact x) → Convert an inexact number to exact; alias for inexact->exact.",
        ["inexact"]               = "(inexact x) → Convert an exact number to inexact; alias for exact->inexact.",
        ["magnitude"]             = "(magnitude z) → Absolute value for reals; modulus |z| for complex.",
        ["angle"]                 = "(angle z) → Phase angle in radians (-π, π].",
        ["real-part"]             = "(real-part z) → Real component of a complex or real number.",
        ["imag-part"]             = "(imag-part z) → Imaginary component of z.",
        ["make-rectangular"]      = "(make-rectangular re im) → Complex number from real and imaginary parts.",
        ["make-polar"]            = "(make-polar mag angle) → Complex number from polar coordinates.",
        ["isPrime"]               = "(isPrime n) → #t if n is a prime integer.",
        ["p-adic"]                = "(p-adic base [digits]) → Set numeric display to p-adic (base-b) notation.",

        // Type predicates
        ["number?"]               = "(number? x) → #t if x is any numeric type.",
        ["exact?"]                = "(exact? x) → #t if x is an exact number (integer or rational).",
        ["inexact?"]              = "(inexact? x) → #t if x is an inexact number (floating-point or complex).",
        ["rational?"]             = "(rational? x) → #t if x represents a finite rational number.",
        ["integer?"]              = "(integer? x) → #t if x is an exact or whole-number inexact integer.",
        ["real?"]                 = "(real? x) → #t if x is a real (non-complex) number.",
        ["complex?"]              = "(complex? x) → #t if x is any number (complex subsumes all).",
        ["eqv?"]                  = "(eqv? a b) → Object identity / value equality (R7RS eqv?).",
        ["equal?"]                = "(equal? a b) → Deep structural equality of pairs, vectors, and atoms.",

        // Conversions
        ["todouble"]              = "(todouble x) → Convert numeric x to a .NET double.",
        ["tointeger"]             = "(tointeger x) → Convert numeric x to a .NET int.",
        ["->string"]              = "(->string x) → Convert any value to its string representation.",
        ["->int"]                 = "(->int x) → Convert a number or string to an integer.",
        ["->double"]              = "(->double x) → Convert a number or string to a double.",
        ["->bool"]                = "(->bool x) → Convert a value to boolean using truthiness rules.",

        // .NET interop
        ["typeof"]                = "(typeof x) → Return the fully-qualified .NET type name of x.",
        ["cast"]                  = "(cast type-name x) → Convert x to the .NET type named by type-name.",
        ["new"]                   = "(new type-name arg ...) → Instantiate a .NET type by name.",
        ["get"]                   = "(get type-or-obj member [index ...]) → Get a .NET field or property.",
        ["set"]                   = "(set type-or-obj member val) → Set a .NET field or property.",
        ["call"]                  = "(call obj method arg ...) → Invoke an instance .NET method.",
        ["call-static"]           = "(call-static type method arg ...) → Invoke a static .NET method.",
        ["load-package"]          = "(load-package \"PackageId@Version\" [tfm]) → Download/load NuGet package assemblies at runtime.",

        // Environment / introspection
        ["env"]                   = "(env [filter]) → List global functions, macros and infix operators; filter accepts wildcards.",
        ["infix!"]                = "(infix! 'name precedence) → Register an infix operator in the current interpreter.",
        ["doc"]                   = "(doc name) → Show documentation for a procedure, macro, or built-in.",
        ["apropos"]               = "(apropos query) → List all definitions matching a substring.",
        ["disasm"]                = "(disasm proc [mode]) → Show disassembly; mode is 'auto (default), 'full, or 'compact.",
        ["disasm-threshold"]      = "(disasm-threshold [n]) → Get/set auto compact threshold (instruction count, default 40).",
        ["disasm-profile"]        = "(disasm-profile [#t|#f|'reset]) → Opt in to per-instruction execution counts and timings; 'reset clears collected data.",
        ["load"]                  = "(load filename [echo?]) → Evaluate a Scheme source file.",

        // Continuations and control
        ["escape-continuation"]   = "(escape-continuation val) → Throw an escape continuation with val.",
        ["escape-continuation/tag"] = "(escape-continuation/tag val tag) → Throw an escape continuation with val and tag.",
        ["dynamic-wind-body"]     = "(dynamic-wind-body thunk after) → Run thunk, always calling after on exit.",
        ["call/cc-full"]          = "(call/cc-full proc) → Full (reified) call-with-current-continuation.",

        // Error handling
        ["%raise"]                = "(%raise obj) → Raise obj as a Scheme condition (for error/with-exception-handler).",
        ["%try-handler"]          = "(%try-handler handler thunk) → Call thunk; invoke handler on any exception.",
        ["%make-error-object"]    = "(%make-error-object message irritants) → Construct an R7RS error object.",
        ["error-object?"]         = "(error-object? x) → #t if x is an error object.",
        ["error-object-message"]  = "(error-object-message e) → Extract the message string from an error object.",
        ["error-object-irritants"] = "(error-object-irritants e) → Extract the irritants list from an error object.",

        // Module system
        ["define-library"]        = "(define-library name sym ...) → Register a named module with exported symbols.",
        ["import"]                = "(import name [sym ...]) → Import all (or selected) bindings from a module.",
        ["env-set!"]              = "(env-set! sym val env) → Set a variable by name in an explicit environment object.",
        ["env-ref"]               = "(env-ref sym env) → Look up a variable by name in an explicit environment object.",

        // HTTP client
        ["http-get"]              = "(http-get url) → Fetch the contents of a URL as a string.",
        ["http-post"]             = "(http-post url body [content-type]) → POST data to a URL and return the response.",
        ["http-get-json"]         = "(http-get-json url) → Fetch JSON from a URL and parse it into Scheme data.",
        ["http-post-json"]        = "(http-post-json url data) → POST JSON data to a URL and parse the response.",
    };

    public static object Doc_Prim(Pair? args)
    {
        var sym = args?.car ?? throw new LispException("doc: expected a symbol name");
        var name = sym.ToString()!;
        var globalEnv = Program.RequireCurrent().InitEnv;
        var symObj = Symbol.Create(name);

        // Check user-defined closures
        if (globalEnv.table.TryGetValue(symObj, out var val) && val is Closure closure)
        {
            if (!string.IsNullOrEmpty(closure.DocComment))
                ConsoleOutput.Writer.WriteLine(closure.DocComment);
            ConsoleOutput.Writer.WriteLine(BuildSignature(closure, name));
            return Pair.Empty;
        }

        // Check macros
        var macroDoc = Macro.GetDocComment(symObj);
        if (Macro.CurrentDefinitions.ContainsKey(symObj))
        {
            if (!string.IsNullOrEmpty(macroDoc))
                ConsoleOutput.Writer.WriteLine(macroDoc);
            ConsoleOutput.Writer.WriteLine($"(macro {name})");
            return Pair.Empty;
        }

        if (val is Primitive primitive && !list.ContainsKey(name))
        {
            var description = GetShortDescription(primitive);
            ConsoleOutput.Writer.WriteLine(_primDocs.TryGetValue(name, out var aliasDoc) ? aliasDoc
                : description is null ? $"[built-in]  {name}" : $"({name}) → {description}");
            return Pair.Empty;
        }

        // Check built-in primitives
        if (list.ContainsKey(name))
        {
            if (_primDocs.TryGetValue(name, out var doc))
                ConsoleOutput.Writer.WriteLine(doc);
            else
                ConsoleOutput.Writer.WriteLine($"[built-in]  {name}");
            return Pair.Empty;
        }

        ConsoleOutput.Writer.WriteLine($"doc: '{name}' not defined");
        return Pair.Empty;
    }

    public static object Apropos_Prim(Pair? args)
    {
        var query = args?.car?.ToString() ?? throw new LispException("apropos: expected a string");
        var globalEnv = Program.RequireCurrent().InitEnv;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void AddResult(string n, string desc)
        {
            if (n.Contains(query, StringComparison.OrdinalIgnoreCase) && seen.Add(n))
                results[n] = desc;
        }

        // User-defined closures
        foreach (var kv in globalEnv.table)
        {
            if (kv.Value is not Closure cl) continue;
            var n = kv.Key.ToString()!;
            var sig = BuildSignature(cl, n);
            var first = FirstDocLine(cl.DocComment);
            AddResult(n, string.IsNullOrEmpty(first) ? sig : $"{sig}  -- {first}");
        }

        // Built-in primitives
        foreach (var n in list.Keys)
        {
            var desc = _primDocs.TryGetValue(n, out var d) ? d : $"[built-in]  {n}";
            AddResult(n, desc);
        }

        // Macros
        foreach (var kv in Macro.CurrentDefinitions)
        {
            var n = kv.Key.ToString()!;
            var first = FirstDocLine(Macro.GetDocComment(kv.Key));
            AddResult(n, string.IsNullOrEmpty(first) ? $"(macro {n})" : $"(macro {n})  -- {first}");
        }

        if (results.Count == 0)
        {
            ConsoleOutput.Writer.WriteLine($"apropos: no matches for \"{query}\"");
            return Pair.Empty;
        }
        foreach (var desc in results.Values)
            ConsoleOutput.Writer.WriteLine(desc);
        return Pair.Empty;
    }

    public static object Env_Prim(Pair? args)
    {
        var globalEnv = Program.RequireCurrent().InitEnv;
        string? filter = Pair.IsNull(args) ? null : args?.car?.ToString();

        // Parse wildcard patterns: prefix* or *contains* or exact match.
        bool isWildcard = filter?.Contains('*') == true;
        string? wcPrefix = (isWildcard && filter!.EndsWith('*') && !filter.StartsWith('*'))
            ? filter[..^1] : null;
        string? wcContains = (isWildcard && filter!.StartsWith('*') && filter.EndsWith('*') && filter.Length > 2)
            ? filter[1..^1] : null;

        bool Matches(string name)
        {
            if (filter == null) return true;
            if (filter == "*" || name == filter) return true;
            if (!isWildcard) return name == filter;
            if (wcPrefix != null) return name.StartsWith(wcPrefix, StringComparison.OrdinalIgnoreCase);
            if (wcContains != null) return name.Contains(wcContains, StringComparison.OrdinalIgnoreCase);
            return false;
        }

        // User-defined closures
        foreach (var kv in globalEnv.table.OrderBy(k => k.Key.ToString()))
        {
            var name = kv.Key.ToString()!;
            if (!Matches(name)) continue;
            if (kv.Value is Closure closure)
            {
                PrintClosureDefinition(closure, name);
                ConsoleOutput.Writer.WriteLine();
            }
        }

        // Macros are stored separately from variable bindings.
        foreach (var kv in Macro.CurrentDefinitions.OrderBy(k => k.Key.ToString()))
        {
            var name = kv.Key.ToString()!;
            if (!Matches(name)) continue;

            var docComment = Macro.GetDocComment(kv.Key);
            if (!string.IsNullOrEmpty(docComment))
                ConsoleOutput.Writer.WriteLine(docComment);
            PrintMacroDefinition(name, kv.Value);
            ConsoleOutput.Writer.WriteLine();
        }

        // Built-in primitives
        foreach (var name in list.Keys.Order())
        {
            if (!Matches(name)) continue;
            ConsoleOutput.Writer.WriteLine($"[built-in]  {name}");
        }

        foreach (var (name, precedence) in InterpreterContext.RequireCurrent().InfixOperators.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (Matches(name))
                ConsoleOutput.Writer.WriteLine($"[infix]     {name}  precedence {precedence}");
        }

        return Pair.Empty;
    }

    public static object Infix_Prim(Pair? args)
    {
        var values = Pair.IsNull(args) ? [] : args!.ToArray();
        if (values.Length != 2 || values[0] is not Symbol name || values[1] is not int precedence)
            throw new LispException("infix!: expected a symbol and an integer precedence");
        InterpreterContext.RequireCurrent().RegisterInfixOperator(name.ToString(), precedence);
        return Pair.Empty;
    }

    public static object Disasm_Prim(Pair? args)
    {
        var arg = args?.car;
        var modeArg = args?.CdrPair?.car;
        if (args?.CdrPair?.CdrPair is Pair rest && !Pair.IsNull(rest))
            throw new LispException("disasm: expected (disasm proc [mode])");

        static DisassemblyMode ParseMode(object? modeObj)
        {
            if (modeObj == null)
                return DisassemblyMode.Auto;

            string modeText = modeObj.ToString()?.Trim().ToLowerInvariant() ?? "auto";
            return modeText switch
            {
                "auto" => DisassemblyMode.Auto,
                "full" => DisassemblyMode.Full,
                "compact" => DisassemblyMode.Compact,
                _ => throw new LispException("disasm: mode must be 'auto, 'full, or 'compact"),
            };
        }

        var mode = ParseMode(modeArg);
        switch (arg)
        {
            case VmClosure vc:
            {
                string name = vc.DebugName ?? "lambda";
                PrintClosureDefinition(vc, name);
                ConsoleOutput.Writer.WriteLine();
                string paramStr = vc.Chunk.Params != null ? Util.Dump(vc.Chunk.Params) : "()";
                Vm.Disassemble(vc.Chunk, $"closure  {name}{paramStr}", mode: mode);
                break;
            }
            case Closure cl:
            {
                string name = cl.DebugName ?? "lambda";
                PrintClosureDefinition(cl, name);
                ConsoleOutput.Writer.WriteLine();
                ConsoleOutput.WriteDisassemblyHeader("(tree-walk closure - no bytecode available)");
                break;
            }
            case Primitive prim:
                ConsoleOutput.WriteDisassemblyHeader($"(built-in primitive: {GetPrimitiveDisplayName(prim)})");
                if (GetShortDescription(prim) is { } description)
                    ConsoleOutput.WriteDisassemblyLine($"  {description}");
                break;
            default:
                ConsoleOutput.WriteDisassemblyHeader($"(not a procedure: {Util.Dump(arg)})");
                break;
        }
        return Pair.Empty;
    }

    public static object DisasmThreshold_Prim(Pair? args)
    {
        if (Pair.IsNull(args))
            return Vm.CompactDisassemblyThreshold;

        if (args?.CdrPair is Pair tail && !Pair.IsNull(tail))
            throw new LispException("disasm-threshold: expected (disasm-threshold [n])");

        int threshold = args?.car switch
        {
            int i => i,
            BigInteger bi when bi >= int.MinValue && bi <= int.MaxValue => (int)bi,
            _ => throw new LispException("disasm-threshold: expected an exact integer"),
        };

        if (threshold < 1)
            throw new LispException("disasm-threshold: expected n >= 1");

        Vm.CompactDisassemblyThreshold = threshold;
        return threshold;
    }

    public static object DisasmProfile_Prim(Pair? args)
    {
        var context = InterpreterContext.RequireCurrent();
        if (Pair.IsNull(args))
            return context.VmInstructionProfilingEnabled;
        if (args?.CdrPair is Pair tail && !Pair.IsNull(tail))
            throw new LispException("disasm-profile: expected (disasm-profile [#t|#f|'reset])");

        if (args?.car is Symbol symbol && symbol.ToString() == "reset")
        {
            context.ResetVmInstructionProfile();
            return Pair.Empty;
        }

        if (args?.car is not bool enabled)
            throw new LispException("disasm-profile: expected #t, #f, or 'reset");

        context.VmInstructionProfilingEnabled = enabled;
        return enabled;
    }

    public static object Call_Prim(Pair args) => Util.CallMethod(args, false);
    public static object Call_Static_Prim(Pair args) => Util.CallMethod(args, true);

    public static object LoadPackage_Prim(Pair args)
    {
        var specObj = args.car ?? throw new LispException("load-package: expected package spec 'PackageId@Version'");
        var spec = specObj.ToString()!;
        string? preferredFramework = args.CdrPair?.car?.ToString();

        IReadOnlyList<Assembly> assemblies = NuGetPackageLoader.LoadPackage(spec, preferredFramework);

        Pair? head = null;
        Pair? tail = null;
        foreach (var asm in assemblies)
        {
            var display = asm.GetName().Name ?? asm.FullName ?? asm.ToString();
            Pair.AppendTail(ref head, ref tail, display);
        }

        return head ?? Pair.Empty;
    }

    public static object Load_Prim(Pair? args)
    {
        var rawPath = args?.car?.ToString() ?? throw new LispException("load: expected a filename");
        // optional 2nd arg: echo? (#t = print input lines in gray, default #f)
        var arg2 = args?.CdrPair?.car;
        bool echo = arg2 switch { null => false, bool bv => bv, _ => true };
        string path;
        if (Path.IsPathRooted(rawPath))
        {
            path = rawPath;
        }
        else
        {
            var runtimeContext = InterpreterContext.RequireCurrent();
            var sourceName = InterpreterContext.CurrentSourceName;
            bool hasConcreteSource = !string.IsNullOrWhiteSpace(sourceName)
                && !sourceName!.StartsWith("<", StringComparison.Ordinal)
                && !sourceName.EndsWith(">", StringComparison.Ordinal);
            if (hasConcreteSource)
            {
                try
                {
                    string sourceFullPath = Path.GetFullPath(sourceName!);
                    string? sourceDir = Path.GetDirectoryName(sourceFullPath);
                    if (!string.IsNullOrWhiteSpace(sourceDir))
                    {
                        var sourceRelative = Path.Combine(sourceDir, rawPath);
                        if (File.Exists(sourceRelative))
                        {
                            path = sourceRelative;
                            goto PathResolved;
                        }
                    }
                }
                catch
                {
                    // Ignore malformed source names and continue with fallback probes.
                }
            }

            foreach (var searchPath in runtimeContext.LibrarySearchPaths)
            {
                try
                {
                    var candidate = Path.Combine(searchPath, rawPath);
                    if (File.Exists(candidate))
                    {
                        path = candidate;
                        goto PathResolved;
                    }
                }
                catch
                {
                    // Ignore malformed search paths and continue probing.
                }
            }

            // Prefer application base directory (where init.ss and lib/ live),
            // fall back to the current working directory for user scripts.
            var basePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, rawPath);
            path = File.Exists(basePath) ? basePath : rawPath;
        }

    PathResolved:
        if (!File.Exists(path))
            throw new LispException($"load: file not found: {rawPath}");
        var ctx = InterpreterContext.RequireCurrent();
        bool prevShow = ctx.ShowInputLines;
        var prevColor = ctx.InputLineColor;
        if (echo)
        {
            ctx.ShowInputLines = true;
            ctx.InputLineColor = ConsoleColor.DarkGray;
        }
        try
        {
            Program.RequireCurrent().Eval(File.ReadAllText(path), path);
        }
        finally
        {
            ctx.ShowInputLines = prevShow;
            ctx.InputLineColor = prevColor;
        }
        return Pair.Empty;
    }

    public static object Get_Prim(Pair args) => SetGet(args, BindingFlags.GetField | BindingFlags.GetProperty);
    public static object Set_Prim(Pair args) => SetGet(args, BindingFlags.SetField | BindingFlags.SetProperty);

    public static object SetGet(Pair arg, BindingFlags flags)
    {
        object[] index = arg.CdrPair?.CdrPair != null ? arg.CdrPair.CdrPair.ToArray() : [];
        Type? t = arg.car is Symbol ? Util.GetType(arg.car!.ToString()!) : arg.car!.GetType();
        if (t == null)
            throw new LispException("Unknown type: " + arg.car);
        BindingFlags f = BindingFlags.Default | flags;
        string memberName = arg.CdrPair!.car!.ToString()!;
        try
        {
            return t.InvokeMember(memberName, f, null, arg.car, index)!;
        }
        catch (MissingMethodException)
        {
            object[] coerced = (object[])index.Clone();
            bool changed = false;
            for (int ci = 0; ci < coerced.Length; ci++)
            {
                if (coerced[ci] is double dv && dv == Math.Floor(dv)) { coerced[ci] = (int)dv; changed = true; }
            }
            if (changed)
                return t.InvokeMember(memberName, f, null, arg.car, coerced)!;
            throw;
        }
        catch (TargetInvocationException tie)
        {
            throw ExceptionDisplay.WrapHostException(tie.InnerException ?? tie, memberName);
        }
        catch (Exception ex)
        {
            throw ExceptionDisplay.WrapHostException(ex, memberName);
        }
    }

    public static object Car_Prim(Pair args) =>
        args?.car is Pair p && !Pair.IsNull(p) ? p.car! : throw new LispException($"car: not a pair: {Util.Dump(args?.car)}");

    public static object Cdr_Prim(Pair args)
    {
        if (args?.car is Pair p && !Pair.IsNull(p))
            // For dotted pairs (a . b), cdr returns b directly (not wrapped in a Pair).
            return p.cdr ?? Pair.Empty;
        throw new LispException($"cdr: not a pair: {Util.Dump(args?.car)}");
    }

    public static object NullQ_Prim(Pair args) => Pair.IsNull(args?.car);
    public static object PairQ_Prim(Pair args) => args?.car is Pair p2 && !Pair.IsNull(p2);
    public static object Cons_Prim(Pair args) => Pair.Cons(args!.car!, args.CdrPair!.car!);
    public static object Not_Prim(Pair args) => args?.car is bool b && !b;

    public static object Add_Prim(Pair args)
    {
        if (args == null || Pair.IsNull(args)) return 0;
        var acc = args.car!;
        for (var p = args.CdrPair; p != null; p = p.CdrPair)
            acc = Arithmetic.AddObj(acc, p.car!);
        return acc;
    }

    public static object Sub_Prim(Pair args)
    {
        if (args == null || Pair.IsNull(args)) return 0;
        if (args.cdr == null) return Arithmetic.NegObj(args.car!);
        var acc = args.car!;
        for (var p = args.CdrPair; p != null; p = p.CdrPair)
            acc = Arithmetic.SubObj(acc, p.car!);
        return acc;
    }

    public static object Mul_Prim(Pair args)
    {
        if (args == null || Pair.IsNull(args)) return 1;
        var acc = args.car!;
        for (var p = args.CdrPair; p != null; p = p.CdrPair)
            acc = Arithmetic.MulObj(acc, p.car!);
        return acc;
    }

    public static object Div_Prim(Pair args)
    {
        if (args == null || Pair.IsNull(args)) return 1;
        if (args.cdr == null) return Arithmetic.DivObj(1, args.car!);
        var acc = args.car!;
        for (var p = args.CdrPair; p != null; p = p.CdrPair)
            acc = Arithmetic.DivObj(acc, p.car!);
        return acc;
    }

    private static bool AllAdjacentPairsMatch(Pair? args, Func<object?, object?, bool> predicate)
    {
        if (args?.cdr == null) return true;
        for (var pair = args; pair?.CdrPair != null; pair = pair.CdrPair)
            if (!predicate(pair.car, pair.CdrPair!.car)) return false;
        return true;
    }

    public static object Lt_Prim(Pair args) =>
        AllAdjacentPairsMatch(args, (left, right) => Arithmetic.LessThan(left!, right!));

    public static object Gt_Prim(Pair args) =>
        AllAdjacentPairsMatch(args, (left, right) => Arithmetic.LessThan(right!, left!));

    public static object Le_Prim(Pair args) =>
        AllAdjacentPairsMatch(args, (left, right) => !Arithmetic.LessThan(right!, left!));

    public static object Ge_Prim(Pair args) =>
        AllAdjacentPairsMatch(args, (left, right) => !Arithmetic.LessThan(left!, right!));

    public static object ZeroQ_Prim(Pair args) => args?.car switch
    {
        int i => i == 0,
        double d => d == 0.0,
        BigInteger bi => bi.IsZero,
        Rational r => r.Numer.IsZero,
        Complex z => z == Complex.Zero,
        _ => false,
    };

    public static object NumberQ_Prim(Pair args) => args?.car is int or double or BigInteger or Rational or Complex;

    public static object EqvQ_Prim(Pair args)
    {
        var left = args?.car;
        var right = args?.CdrPair?.car;

        if (ReferenceEquals(left, right)) return true;
        if (Pair.IsNull(left) && Pair.IsNull(right)) return true;
        if (Pair.IsNull(left) || Pair.IsNull(right)) return false;

        return (left, right) switch
        {
            (bool lb, bool rb) => lb == rb,
            (char lc, char rc) => lc == rc,
            (int li, int ri) => li == ri,
            (double ld, double rd) => !double.IsNaN(ld) && !double.IsNaN(rd) && ld == rd,
            (int or BigInteger or Rational or Complex or double, int or BigInteger or Rational or Complex or double)
                => Arithmetic.IsNumericEqual(left!, right!),
            _ => false,
        };
    }

    public static object ToDouble_Prim(Pair args) => args?.car switch
    {
        BigInteger bi => (double)bi,
        Rational r => r.ToDouble(),
        Complex z => z.Real,
        var x => Convert.ToDouble(x ?? 0.0),
    };

    public static object ToInt_Prim(Pair args) => args?.car switch
    {
        BigInteger bi => (int)bi,
        Rational r => (int)(r.Numer / r.Denom),
        double d => (int)d,
        var x => Convert.ToInt32(x ?? 0),
    };

    public static object Eq_Prim(Pair? args) =>
        AllAdjacentPairsMatch(args, (left, right) => EqCS(left!, right!));

    public static object EqualQ_Prim(Pair? args) =>
        AllAdjacentPairsMatch(args, EqualCS);

    private static bool EqCS(object a, object b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is int ia && b is int ib) return ia == ib;
        if (a is Complex || b is Complex || a is Rational || b is Rational || a is BigInteger || b is BigInteger)
            return Arithmetic.IsNumericEqual(a, b);
        if (a is int or double && b is int or double)
            return Convert.ToDouble(a) == Convert.ToDouble(b);
        try { return Convert.ToDouble(a) == Convert.ToDouble(b); }
        catch { return object.Equals(a, b); }
    }

    private static bool EqualCS(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (Pair.IsNull(a) && Pair.IsNull(b)) return true;
        if (Pair.IsNull(a) || Pair.IsNull(b)) return false;
        if (a is BigInteger || b is BigInteger)
            return (a is int or double or BigInteger) && (b is int or double or BigInteger) && Arithmetic.IsNumericEqual(a!, b!);
        if (a is int or double)
            return b is int or double && Convert.ToDouble(a) == Convert.ToDouble(b);
        if (a is Pair pa && b is Pair pb)
            return EqualCS(pa.car, pb.car) && EqualCS(pa.cdr, pb.cdr);
        if (a is ArrayList al && b is ArrayList bl)
        {
            if (al.Count != bl.Count) return false;
            for (int i = 0; i < al.Count; i++)
                if (!EqualCS(al[i], bl[i])) return false;
            return true;
        }
        return object.Equals(a, b);
    }

    public static object CallCCFull_Prim(Pair args)
    {
        var f = args?.car as Closure ?? throw new LispException("call/cc: argument must be a procedure");
        var cont = new Continuation(f);
        return cont.Run();
    }

    private static readonly object _legacyTag = new();
    public static object EscapeContinuation_Prim(Pair args) => throw new ContinuationException(args?.car, _legacyTag);
    public static object EscapeContinuationTag_Prim(Pair args) => throw new ContinuationException(args?.car, args?.CdrPair?.car ?? _legacyTag);

    public static object DynamicWindBody_Prim(Pair args)
    {
        var thunk = args?.car as Closure ?? throw new LispException("dynamic-wind: thunk must be a closure");
        var after = args?.CdrPair?.car as Closure ?? throw new LispException("dynamic-wind: after must be a closure");
        Exception? exc = null;
        object result = Pair.Empty;
        try { result = CallClosure(thunk); }
        catch (Exception e) { exc = e; }
        CallClosure(after);
        if (exc != null) ExceptionDispatchInfo.Capture(exc).Throw();
        return result;
    }

    private static object CallClosure(Closure c, Pair? args = null)
    {
        object r = c.Eval(args);
        while (r is TailCall tc)
        {
            InterpreterContext.RecordTailCall();
            r = tc.Closure.Eval(tc.Args);
        }
        return r;
    }

    public static object Raise_Prim(Pair args) => throw new RaiseException(args?.car ?? Pair.Empty);

    // raise-continuable invokes the innermost installed handler directly (no unwind), so if the
    // handler returns normally, execution resumes right here with the handler's result — unlike
    // raise, whose exception unwinds the whole with-exception-handler thunk before the handler runs.
    public static object RaiseContinuable_Prim(Pair args)
    {
        var value = args?.car ?? Pair.Empty;
        var handlers = InterpreterContext.RequireCurrent().ExceptionHandlers;
        if (handlers.Count == 0)
            throw new RaiseException(value);

        var handler = handlers[^1];
        handlers.RemoveAt(handlers.Count - 1);
        try
        {
            return CallProcedure(handler, new Pair(value, Pair.Empty));
        }
        finally
        {
            handlers.Add(handler);
        }
    }

    public static object TryHandler_Prim(Pair args)
    {
        var handlerObj = args?.car ?? throw new LispException("%try-handler: handler must be a procedure");
        var thunk = args?.CdrPair?.car as Closure ?? throw new LispException("%try-handler: thunk must be a procedure");

        var handlers = InterpreterContext.RequireCurrent().ExceptionHandlers;

        object InvokeHandler(object value)
        {
            // Remove the handler for the duration of its own call, so a handler that raises
            // again is subject to the next-outer handler rather than re-entering itself.
            bool onStack = handlers.Count > 0 && ReferenceEquals(handlers[^1], handlerObj);
            if (onStack) handlers.RemoveAt(handlers.Count - 1);
            try
            {
                var argPair = new Pair(value, Pair.Empty);
                return handlerObj switch
                {
                    Closure c => CallClosure(c, argPair),
                    Primitive p => p(argPair),
                    _ => throw new LispException("%try-handler: handler must be a procedure"),
                };
            }
            finally
            {
                if (onStack) handlers.Add(handlerObj);
            }
        }

        handlers.Add(handlerObj);
        try
        {
            return CallClosure(thunk);
        }
        catch (ContinuationException) { throw; }
        catch (RaiseException re)
        {
            return InvokeHandler(re.Value);
        }
        catch (Exception e)
        {
            var eo = new ErrorObject(e.Message, Pair.Empty);
            return InvokeHandler(eo);
        }
        finally
        {
            handlers.RemoveAt(handlers.Count - 1);
        }
    }

    public static object MakeErrorObject_Prim(Pair args)
    {
        var msg = args?.car?.ToString() ?? "";
        var irritants = args?.CdrPair?.car ?? Pair.Empty;
        return new ErrorObject(msg, irritants);
    }

    public static object ErrorObjectQ_Prim(Pair args) => args?.car is ErrorObject;
    public static object ErrorObjectMessage_Prim(Pair args) =>
        (args?.car as ErrorObject ?? throw new LispException("error-object-message: not an error object")).Message;
    public static object ErrorObjectIrritants_Prim(Pair args) =>
        (args?.car as ErrorObject ?? throw new LispException("error-object-irritants: not an error object")).Irritants;

    public static object ExactQ_Prim(Pair args) => args?.car is int or BigInteger or Rational;
    public static object InexactQ_Prim(Pair args) => args?.car is double or Complex;
    public static object RationalQ_Prim(Pair args) =>
        args?.car is int or BigInteger or Rational ||
        (args?.car is double d1 && !double.IsNaN(d1) && !double.IsInfinity(d1));
    public static object IntegerQ_Prim(Pair args) =>
        args?.car is int or BigInteger ||
        (args?.car is Rational ri && ri.Denom.IsOne) ||
        (args?.car is double di && !double.IsNaN(di) && !double.IsInfinity(di) && di == Math.Floor(di));
    public static object ComplexQ_Prim(Pair args) => NumberQ_Prim(args);
    public static object RealQ_Prim(Pair args) =>
        args?.car is int or BigInteger or Rational or double ||
        (args?.car is Complex zr && zr.Imaginary == 0.0);

    public static object IsPrime_Prim(Pair args) => Util.IsPrimeInteger(args?.car);

    public static object ExactToInexact_Prim(Pair args) => args?.car switch
    {
        int i => (double)i,
        BigInteger bi => (double)bi,
        Rational r => r.ToDouble(),
        double d => d,
        Complex z => z,
        var x => Convert.ToDouble(x),
    };

    public static object InexactToExact_Prim(Pair args) => args?.car switch
    {
        int or BigInteger or Rational => args.car!,
        double d => Arithmetic.DoubleToExact(d),
        Complex z => z.Imaginary == 0.0 ? Arithmetic.DoubleToExact(z.Real) : throw new LispException("inexact->exact: cannot convert complex with nonzero imaginary"),
        var x => throw new LispException($"inexact->exact: not a number: {Util.Dump(x)}"),
    };

    public static object PAdic_Prim(Pair? args)
    {
        int radix = args?.car switch
        {
            int i => i,
            BigInteger bi when bi >= int.MinValue && bi <= int.MaxValue => (int)bi,
            _ => throw new LispException("p-adic: expected an exact integer base"),
        };

        int? precision = args?.CdrPair?.car switch
        {
            null => null,
            int i => i,
            BigInteger bi when bi >= int.MinValue && bi <= int.MaxValue => (int)bi,
            _ => throw new LispException("p-adic: precision must be a positive exact integer"),
        };

        if (args?.CdrPair?.CdrPair != null)
            throw new LispException("p-adic: expected (p-adic base [digits])");

        Util.SetNumericDisplay(radix, precision);
        return Pair.Empty;
    }

    public static object Numerator_Prim(Pair args)
    {
        var x = args?.car;
        if (x is double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return x!;
            var (n, _) = Arithmetic.GetNumerDenom(Arithmetic.DoubleToExact(d));
            return (double)n;
        }
        var (num, _) = Arithmetic.GetNumerDenom(x ?? throw new LispException("numerator: missing argument"));
        return Arithmetic.Normalize(num);
    }

    public static object Denominator_Prim(Pair args)
    {
        var x = args?.car;
        if (x is double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return 1.0;
            var (_, den) = Arithmetic.GetNumerDenom(Arithmetic.DoubleToExact(d));
            return (double)den;
        }
        var (_, denom) = Arithmetic.GetNumerDenom(x ?? throw new LispException("denominator: missing argument"));
        return Arithmetic.Normalize(denom);
    }

    public static object RealPart_Prim(Pair args) => args?.car switch
    {
        Complex z => z.Real,
        int i => (double)i,
        BigInteger bi => (double)bi,
        Rational r => r.ToDouble(),
        double d => d,
        var x => throw new LispException($"real-part: not a number: {Util.Dump(x)}"),
    };

    public static object ImagPart_Prim(Pair args) => args?.car switch
    {
        Complex z => z.Imaginary,
        int or BigInteger or Rational or double => 0.0,
        var x => throw new LispException($"imag-part: not a number: {Util.Dump(x)}"),
    };

    public static object MakeRect_Prim(Pair args)
    {
        var re = args?.car ?? throw new LispException("make-rectangular: missing real part");
        var im = args?.CdrPair?.car ?? throw new LispException("make-rectangular: missing imag part");
        if (im is int ii && ii == 0) return re;
        if (im is BigInteger bii && bii.IsZero) return re;
        if (im is Rational ri && ri.Numer.IsZero) return re;
        return new Complex(Arithmetic.D(re), Arithmetic.D(im));
    }

    public static object MakePolar_Prim(Pair args)
    {
        var mag = Arithmetic.D(args?.car ?? throw new LispException("make-polar: missing magnitude"));
        var angle = Arithmetic.D(args?.CdrPair?.car ?? throw new LispException("make-polar: missing angle"));
        return Complex.FromPolarCoordinates(mag, angle);
    }

    public static object Magnitude_Prim(Pair args) => args?.car switch
    {
        Complex z => Complex.Abs(z),
        int i => i < 0 ? (i == int.MinValue ? (object)(-(BigInteger)i) : -i) : i,
        BigInteger bi => BigInteger.Abs(bi),
        Rational r => r.Numer < 0 ? new Rational(-r.Numer, r.Denom) : r,
        double d => Math.Abs(d),
        var x => throw new LispException($"magnitude: not a number: {Util.Dump(x)}"),
    };

    public static object Angle_Prim(Pair args) => args?.car switch
    {
        Complex z => z.Phase,
        double d => d >= 0.0 ? 0.0 : Math.PI,
        int i => i >= 0 ? 0.0 : Math.PI,
        BigInteger bi => bi >= 0 ? 0.0 : Math.PI,
        Rational r => r.Numer >= 0 ? 0.0 : Math.PI,
        var x => throw new LispException($"angle: not a number: {Util.Dump(x)}"),
    };

    public static object Floor_Prim(Pair args) => Arithmetic.FloorObj(args?.car!);
    public static object Ceiling_Prim(Pair args) => Arithmetic.CeilingObj(args?.car!);
    public static object Round_Prim(Pair args) => Arithmetic.RoundObj(args?.car!);
    public static object Truncate_Prim(Pair args) => Arithmetic.TruncateObj(args?.car!);

    // Enhanced .NET interop primitives
    public static object ToStringEnhanced_Prim(Pair args) => Convert.ToString(args?.car) ?? "";

    public static object ToIntEnhanced_Prim(Pair args)
    {
        var value = args?.car;
        return value switch
        {
            int i => i,
            double d => (int)d,
            BigInteger bi => (int)bi,
            Rational r => (int)r.ToDouble(),
            string s => int.Parse(s),
            _ => Convert.ToInt32(value ?? 0),
        };
    }

    public static object ToDoubleEnhanced_Prim(Pair args)
    {
        var value = args?.car;
        return value switch
        {
            double d => d,
            int i => (double)i,
            BigInteger bi => (double)bi,
            Rational r => r.ToDouble(),
            string s => double.Parse(s),
            _ => Convert.ToDouble(value ?? 0.0),
        };
    }

    public static object ToBool_Prim(Pair args)
    {
        var value = args?.car;
        return value switch
        {
            bool b => b,
            int i => i != 0,
            double d => d != 0.0,
            BigInteger bi => !bi.IsZero,
            Rational r => !r.Numer.IsZero,
            string s => !string.IsNullOrEmpty(s),
            _ => Convert.ToBoolean(value ?? false),
        };
    }

    public static object TypeOf_Prim(Pair args) => args?.car?.GetType().FullName ?? "null";

    public static object Cast_Prim(Pair args)
    {
        var typeName = args?.car?.ToString() ?? throw new LispException("cast: missing type name");
        var obj = args?.CdrPair?.car;
        var type = Util.GetType(typeName) ?? throw new LispException($"cast: unknown type {typeName}");
        return Convert.ChangeType(obj, type) ?? obj!;
    }

    // Module system primitives
    private static readonly Symbol _exportsSym = Symbol.Create("*exports*");

    private static bool IsSimpleLibraryToken(object? token) => token is Symbol or string;

    private static Symbol RequireIdentifier(object? token, string owner) =>
        token as Symbol ?? throw new LispException($"{owner}: expected identifier symbol, got {Util.Dump(token)}");

    private static string ParseLibraryName(object? token, string owner)
    {
        if (token is Symbol or string)
            return token.ToString()!;

        if (token is Pair parts && !Pair.IsNull(parts))
        {
            List<string> components = [];
            foreach (object? item in parts)
            {
                if (item is not Symbol and not string)
                    throw new LispException($"{owner}: library name parts must be symbols/strings");
                components.Add(item.ToString()!);
            }
            if (components.Count == 0)
                throw new LispException($"{owner}: library name cannot be empty");
            return string.Join('.', components);
        }

        throw new LispException($"{owner}: invalid library name: {Util.Dump(token)}");
    }

    private static Dictionary<Symbol, object> ResolveVisibleBindings(string libName)
    {
        var moduleEnv = Program.RequireCurrent().TryGetModuleLocal(libName) ?? throw new LispException($"import: module '{libName}' not found");

        HashSet<Symbol> exported = new(ReferenceEqualityComparer.Instance);
        if (moduleEnv.table.TryGetValue(_exportsSym, out var exportsObj))
        {
            if (exportsObj is not Pair exports)
                throw new LispException($"import: module '{libName}' has invalid export list");

            foreach (object? raw in exports)
            {
                var sym = RequireIdentifier(raw, "import");
                exported.Add(sym);
            }
        }
        else
        {
            foreach (var kv in moduleEnv.table)
                if (!ReferenceEquals(kv.Key, _exportsSym))
                    exported.Add(kv.Key);
        }

        Dictionary<Symbol, object> visible = new(ReferenceEqualityComparer.Instance);
        foreach (var sym in exported)
        {
            if (!moduleEnv.table.TryGetValue(sym, out var val))
                throw new LispException($"import: symbol '{sym}' declared for export in '{libName}' but not defined");
            visible[sym] = val;
        }

        return visible;
    }

    private static Dictionary<Symbol, object> ResolveImportSpec(object? spec)
    {
        if (IsSimpleLibraryToken(spec) || spec is Pair)
        {
            if (spec is Pair specPair && !Pair.IsNull(specPair) && specPair.car is Symbol op)
            {
                string opName = op.ToString()!;
                switch (opName)
                {
                    case "only":
                    {
                        var rest = specPair.CdrPair ?? throw new LispException("import: only requires a base import set");
                        var baseSpec = rest.car;
                        var include = rest.CdrPair;
                        if (include == null)
                            throw new LispException("import: only requires at least one identifier");
                        var baseBindings = ResolveImportSpec(baseSpec);
                        Dictionary<Symbol, object> filtered = new(ReferenceEqualityComparer.Instance);
                        for (var cur = include; cur != null; cur = cur.CdrPair)
                        {
                            var sym = RequireIdentifier(cur.car, "import");
                            if (!baseBindings.TryGetValue(sym, out var val))
                                throw new LispException($"import: symbol '{sym}' is not exported by base import set");
                            filtered[sym] = val;
                        }
                        return filtered;
                    }
                    case "except":
                    {
                        var rest = specPair.CdrPair ?? throw new LispException("import: except requires a base import set");
                        var baseSpec = rest.car;
                        var exclude = rest.CdrPair;
                        var baseBindings = ResolveImportSpec(baseSpec);
                        for (var cur = exclude; cur != null; cur = cur.CdrPair)
                        {
                            var sym = RequireIdentifier(cur.car, "import");
                            baseBindings.Remove(sym);
                        }
                        return baseBindings;
                    }
                    case "rename":
                    {
                        var rest = specPair.CdrPair ?? throw new LispException("import: rename requires a base import set");
                        var baseSpec = rest.car;
                        var renames = rest.CdrPair;
                        var baseBindings = ResolveImportSpec(baseSpec);
                        Dictionary<Symbol, object> renamed = new(ReferenceEqualityComparer.Instance);

                        foreach (var kv in baseBindings)
                            AddImportedBinding(renamed, kv.Key, kv.Value, "import");

                        for (var cur = renames; cur != null; cur = cur.CdrPair)
                        {
                            if (cur.car is not Pair clause || clause.Count != 2)
                                throw new LispException("import: rename clauses must be (old new)");

                            var oldSym = RequireIdentifier(clause.car, "import");
                            var newSym = RequireIdentifier(clause.CdrPair?.car, "import");

                            if (!baseBindings.TryGetValue(oldSym, out var val))
                                throw new LispException($"import: cannot rename missing symbol '{oldSym}'");

                            renamed.Remove(oldSym);
                            AddImportedBinding(renamed, newSym, val, "import");
                        }

                        return renamed;
                    }
                    case "prefix":
                    {
                        var rest = specPair.CdrPair ?? throw new LispException("import: prefix requires a base import set");
                        var baseSpec = rest.car;
                        var prefixObj = rest.CdrPair?.car ?? throw new LispException("import: prefix requires a prefix identifier");
                        string prefix = prefixObj switch
                        {
                            Symbol or string => prefixObj.ToString()!,
                            _ => throw new LispException("import: prefix identifier must be a symbol/string"),
                        };

                        var baseBindings = ResolveImportSpec(baseSpec);
                        Dictionary<Symbol, object> prefixed = new(ReferenceEqualityComparer.Instance);
                        foreach (var kv in baseBindings)
                            AddImportedBinding(prefixed, Symbol.Create(prefix + kv.Key), kv.Value, "import");
                        return prefixed;
                    }
                }
            }

            var libName = ParseLibraryName(spec, "import");
            return ResolveVisibleBindings(libName);
        }

        throw new LispException($"import: invalid import set {Util.Dump(spec)}");
    }

    private static bool IsLegacySelectiveImport(Pair args)
    {
        if (!IsSimpleLibraryToken(args.car) || args.CdrPair == null)
            return false;

        for (var cur = args.CdrPair; cur != null; cur = cur.CdrPair)
            if (cur.car is not Symbol)
                return false;

        return true;
    }

    private static void AddImportedBinding(Dictionary<Symbol, object> map, Symbol key, object value, string owner)
    {
        if (map.TryGetValue(key, out var existing) && !ReferenceEquals(existing, value) && !Equals(existing, value))
            throw new LispException($"{owner}: duplicate imported identifier '{key}' with conflicting values");
        map[key] = value;
    }

    private static void ImportIntoTarget(Dictionary<Symbol, object> bindings)
    {
        var target = InterpreterContext.ImportTargetEnv ?? Program.RequireCurrent().InitEnv;
        foreach (var kv in bindings)
        {
            if (target.table.TryGetValue(kv.Key, out var existing) && !ReferenceEquals(existing, kv.Value) && !Equals(existing, kv.Value))
                throw new LispException($"import: identifier '{kv.Key}' already bound in target environment");
            target.table[kv.Key] = kv.Value;
        }
    }

    public static object DefineLibrary_Prim(Pair args)
    {
        var libName = ParseLibraryName(args?.car, "define-library");

        var libEnv = new LocalEnvironment(null, null, new Env());
        var exports = args?.CdrPair;

        if (exports != null)
        {
            for (var cur = exports; cur != null; cur = cur.CdrPair)
                _ = RequireIdentifier(cur.car, "define-library");

            // Store explicit export list in module env.
            libEnv.table[_exportsSym] = exports;
        }

        Program.RequireCurrent().RegisterModuleLocal(libName, libEnv);

        return libName;
    }

    public static object Import_Prim(Pair args)
    {
        if (args == null)
            throw new LispException("import: missing import set");

        if (IsLegacySelectiveImport(args))
        {
            var libName = ParseLibraryName(args.car, "import");
            var visible = ResolveVisibleBindings(libName);
            for (var cur = args.CdrPair; cur != null; cur = cur.CdrPair)
            {
                var sym = RequireIdentifier(cur.car, "import");
                if (!visible.TryGetValue(sym, out var val))
                    throw new LispException($"import: symbol '{sym}' not found in module '{libName}'");
                ImportIntoTarget(new Dictionary<Symbol, object>(ReferenceEqualityComparer.Instance) { [sym] = val });
            }

            return libName;
        }

        object result = Pair.Empty;
        for (var cur = args; cur != null; cur = cur.CdrPair)
        {
            var bindings = ResolveImportSpec(cur.car);
            ImportIntoTarget(bindings);
            result = cur.car ?? Pair.Empty;
        }

        return result;
    }

    // Environment manipulation for modules
    public static object EnvSet_Prim(Pair args)
    {
        var symName = args?.car?.ToString() ?? throw new LispException("env-set!: missing symbol name");
        var val = args?.CdrPair?.car;
        var env = args?.CdrPair?.CdrPair?.car as Env ?? throw new LispException("env-set!: missing environment");
        
        var sym = Symbol.Create(symName);
        env.table[sym] = val!;
        return val!;
    }

    public static object EnvRef_Prim(Pair args)
    {
        var symName = args?.car?.ToString() ?? throw new LispException("env-ref: missing symbol name");
        var env = args?.CdrPair?.car as Env ?? throw new LispException("env-ref: missing environment");
        
        var sym = Symbol.Create(symName);
        return env.table.TryGetValue(sym, out var val) ? val : throw new LispException($"env-ref: unbound variable {sym}");
    }

    // HTTP Client Primitives
    private static readonly HttpClient _httpClient = new();

    public static object HttpGet_Prim(Pair? args)
    {
        var url = args?.car?.ToString() ?? throw new LispException("http-get: missing URL");
        
        try
        {
            var response = _httpClient.GetAsync(url).Result;
            response.EnsureSuccessStatusCode();
            var content = response.Content.ReadAsStringAsync().Result;
            return content;
        }
        catch (Exception ex)
        {
            throw new LispException($"http-get: {ex.Message}");
        }
    }

    public static object HttpPost_Prim(Pair? args)
    {
        var url = args?.car?.ToString() ?? throw new LispException("http-post: missing URL");
        var body = args?.CdrPair?.car?.ToString() ?? throw new LispException("http-post: missing body");
        var contentType = args?.CdrPair?.CdrPair?.car?.ToString() ?? "application/octet-stream";
        
        try
        {
            var content = new StringContent(body, System.Text.Encoding.UTF8, contentType);
            var response = _httpClient.PostAsync(url, content).Result;
            response.EnsureSuccessStatusCode();
            var result = response.Content.ReadAsStringAsync().Result;
            return result;
        }
        catch (Exception ex)
        {
            throw new LispException($"http-post: {ex.Message}");
        }
    }

    public static object HttpGetJson_Prim(Pair? args)
    {
        var url = args?.car?.ToString() ?? throw new LispException("http-get-json: missing URL");
        
        try
        {
            var json = HttpGet_Prim(args);
            var doc = JsonDocument.Parse(json.ToString() ?? "{}");
            return JsonElementToScheme(doc.RootElement);
        }
        catch (Exception ex)
        {
            throw new LispException($"http-get-json: {ex.Message}");
        }
    }

    public static object HttpPostJson_Prim(Pair? args)
    {
        var url = args?.car?.ToString() ?? throw new LispException("http-post-json: missing URL");
        var data = args?.CdrPair?.car ?? throw new LispException("http-post-json: missing data");
        
        try
        {
            var json = Util.Dump(data);
            var postArgs = new Pair(url, new Pair(json, new Pair("application/json", null)));
            var result = HttpPost_Prim(postArgs).ToString();
            var doc = JsonDocument.Parse(result ?? "{}");
            return JsonElementToScheme(doc.RootElement);
        }
        catch (Exception ex)
        {
            throw new LispException($"http-post-json: {ex.Message}");
        }
    }

    private static object JsonElementToScheme(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Object => PairFromJsonObject(element),
            JsonValueKind.Array => PairFromJsonArray(element),
            JsonValueKind.String => element.GetString() ?? "",
            JsonValueKind.Number => element.TryGetInt64(out var i) ? (object)i : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null!,
            _ => ""
        };
    }

    private static object PairFromJsonObject(JsonElement obj)
    {
        Pair? result = null;
        foreach (var prop in obj.EnumerateObject())
        {
            var key = Symbol.Create(prop.Name);
            var value = JsonElementToScheme(prop.Value);
            // Create (key . value) pair
            result = new Pair(new Pair(key), result);
            (result.car as Pair)!.cdr = value;  // Set cdr directly to value
        }
        return result ?? Pair.Empty;
    }

    private static object PairFromJsonArray(JsonElement arr)
    {
        Pair? result = null;
        foreach (var elem in arr.EnumerateArray())
        {
            result = new Pair(JsonElementToScheme(elem), result);
        }
        
        // Reverse to maintain order
        Pair? reversed = null;
        while (result != null && !Pair.IsNull(result))
        {
            reversed = new Pair(result.car, reversed);
            result = result.CdrPair;
        }
        return reversed ?? Pair.Empty;
    }
}
