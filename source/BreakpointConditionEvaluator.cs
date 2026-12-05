namespace Lisp;

internal static class BreakpointConditionEvaluator
{
    private static readonly HashSet<string> ComparisonOperators = ["=", "<", "<=", ">", ">="];

    public static Func<Env, bool> Compile(string source)
    {
        if (source.Length > 4096)
            throw new LispException("Breakpoint conditions cannot exceed 4,096 characters.");
        var expression = Util.Parse(source, out var after);
        if (expression == null || !string.IsNullOrWhiteSpace(after))
            throw new LispException("A breakpoint condition must be one complete Scheme expression.");
        Validate(expression, 0);
        return env => IsTruthy(Evaluate(expression, env, 0));
    }

    private static void Validate(object? expression, int depth)
    {
        if (depth > 32)
            throw new LispException("Breakpoint condition is too deeply nested.");
        if (expression is not Pair pair || Pair.IsNull(pair))
            return;

        var items = GetProperList(pair);
        var op = items[0] as Symbol
            ?? throw new LispException("Breakpoint conditions only support comparison and boolean operators.");
        var name = op.ToString() ?? "";
        var validArity = name switch
        {
            "not" => items.Length == 2,
            "and" or "or" => items.Length >= 1,
            "=" or "eq?" or "equal?" or "<" or "<=" or ">" or ">=" => items.Length >= 3,
            _ => false,
        };
        if (!validArity)
            throw new LispException($"Unsupported breakpoint condition operator or arity: {name}");

        foreach (var argument in items.Skip(1))
            Validate(argument, depth + 1);
    }

    private static object? Evaluate(object? expression, Env env, int depth)
    {
        if (depth > 32)
            throw new LispException("Breakpoint condition is too deeply nested.");
        if (expression is Symbol variable)
            return env.Apply(variable);
        if (expression is not Pair pair || Pair.IsNull(pair))
            return expression ?? Pair.Empty;

        var items = GetProperList(pair);
        var name = ((Symbol)items[0]!).ToString();
        if (name == "and")
        {
            foreach (var argument in items.Skip(1))
                if (!IsTruthy(Evaluate(argument, env, depth + 1)))
                    return false;
            return true;
        }
        if (name == "or")
        {
            foreach (var argument in items.Skip(1))
                if (IsTruthy(Evaluate(argument, env, depth + 1)))
                    return true;
            return false;
        }

        var values = items.Skip(1).Select(argument => Evaluate(argument, env, depth + 1)).ToArray();
        if (name == "not")
            return !IsTruthy(values[0]);
        if (name == "=")
        {
            if (values.Any(value => !IsNumber(value)))
                throw new LispException("Breakpoint equality comparisons require numeric values.");
            return values.Skip(1).All(value => Arithmetic.IsNumericEqual(values[0]!, value!));
        }
        if (ComparisonOperators.Contains(name))
        {
            for (var i = 1; i < values.Length; i++)
            {
                var comparison = Compare(values[i - 1], values[i]);
                if (name switch
                {
                    "=" => comparison != 0,
                    "<" => comparison >= 0,
                    "<=" => comparison > 0,
                    ">" => comparison <= 0,
                    ">=" => comparison < 0,
                    _ => true,
                })
                    return false;
            }
            return true;
        }

        for (var i = 1; i < values.Length; i++)
            if (!AreEqual(values[0], values[i]))
                return false;
        return true;
    }

    private static object?[] GetProperList(Pair pair)
    {
        var values = pair.ToArray();
        var tail = pair;
        while (tail.CdrPair is { } next)
            tail = next;
        if (tail.cdr != null && !Pair.IsNull(tail.cdr))
            throw new LispException("Breakpoint conditions must use proper lists.");
        if (values.Length == 0)
            throw new LispException("Breakpoint conditions cannot be empty lists.");
        return values;
    }

    private static bool AreEqual(object? left, object? right)
    {
        if (IsNumber(left) && IsNumber(right))
            return Arithmetic.IsNumericEqual(left!, right!);
        return Equals(left, right) || Pair.IsNull(left) && Pair.IsNull(right);
    }

    private static int Compare(object? left, object? right)
    {
        if (!IsNumber(left) || !IsNumber(right))
            throw new LispException("Breakpoint comparisons require numeric values.");
        if (left is Complex leftComplex && leftComplex.Imaginary != 0
            || right is Complex rightComplex && rightComplex.Imaginary != 0)
            throw new LispException("Breakpoint ordering comparisons require real numeric values.");

        if (IsExactNumber(left!) && IsExactNumber(right!))
            return ToRational(left!).CompareTo(ToRational(right!));

        var leftValue = Arithmetic.D(left!);
        var rightValue = Arithmetic.D(right!);
        if (double.IsNaN(leftValue) || double.IsNaN(rightValue))
            throw new LispException("Breakpoint comparisons do not support NaN.");
        return leftValue.CompareTo(rightValue);
    }

    private static bool IsNumber(object? value) => value is int or double or BigInteger or Rational or Complex;

    private static bool IsExactNumber(object value) => value is int or BigInteger or Rational;

    private static Rational ToRational(object value) => value switch
    {
        int integer => new Rational(integer, 1),
        BigInteger integer => new Rational(integer, 1),
        Rational rational => rational,
        _ => throw new LispException("Breakpoint comparisons require real numeric values."),
    };

    private static bool IsTruthy(object? value) => value is not false;
}
