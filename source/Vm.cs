namespace Lisp;

internal struct CallFrame(Chunk chunk, Env env, int stackBase)
{
    public Chunk Chunk = chunk;
    public int Pc;
    public Env Env = env;
    public int StackBase = stackBase;
    public Expression? CallSite;
    public string? ProcedureName;
    public FunctionProfileInvocation? ProfileInvocation;
}

public enum DisassemblyMode
{
    Auto,
    Full,
    Compact,
}

public static class Vm
{
    private const int MaxFrames = 10_000;
    public static bool DisassemblyVerbose { get; set; }
    public static int CompactDisassemblyThreshold { get; set; } = 40;

    private static void Push(ref object?[] stack, ref int sp, object? value)
    {
        EnsureStack(ref stack, sp);
        stack[sp++] = value;
    }

    private static object ResolveTailCalls(object value)
    {
        var result = value;
        while (result is TailCall tc)
        {
            InterpreterContext.RecordTailCall();
            result = tc.Closure.Eval(tc.Args);
        }
        return result;
    }

    private static void ReturnToCaller(ref object?[] stack, ref int sp, ref int frameCount, in CallFrame frame)
    {
        var retVal = sp > frame.StackBase ? stack[--sp] : Pair.Empty;
        var interpreterContext = InterpreterContext.RequireCurrent();
        interpreterContext.EndFunctionProfile(frame.ProfileInvocation);
        if (TryGetTracedCallSymbol(frame.CallSite, out var tracedSymbol))
            TraceOutput.EmitReturn(tracedSymbol, retVal, frame.CallSite);
        sp = frame.StackBase;
        frameCount--;
        interpreterContext.PopDebugFrame();
        Push(ref stack, ref sp, retVal);
    }

    private static Pair? NormalizeArgList(object? rawArgs) => rawArgs switch
    {
        null => null,
        Pair pair when Pair.IsNull(pair) => null,
        Pair pair => pair,
        _ => new Pair(rawArgs),
    };

    private static void InvokeVmClosure(
        VmClosure vmClosure,
        Pair? args,
        bool tail,
        Expression? callSite,
        ref object?[] stack,
        ref int sp,
        ref CallFrame[] frames,
        ref int frameCount,
        ref CallFrame frame,
        ref List<Instruction> code,
        int procIdx)
    {
        var callEnv = vmClosure.env.Extend(vmClosure.Chunk.Params, args, vmClosure.Chunk.Arity);
        var interpreterContext = InterpreterContext.RequireCurrent();
        var procedureName = GetProcedureName(vmClosure, vmClosure.Chunk);
        var profileParent = tail ? frame.ProfileInvocation?.Parent : frame.ProfileInvocation?.Node;
        if (tail)
            interpreterContext.EndFunctionProfile(frame.ProfileInvocation);
        var profileInvocation = interpreterContext.BeginFunctionProfile(procedureName, profileParent);
        if (tail)
        {
            sp = procIdx;
            frame.Chunk = vmClosure.Chunk;
            frame.Pc = 0;
            frame.Env = callEnv;
            frame.StackBase = sp;
            frame.CallSite = callSite;
            frame.ProcedureName = procedureName;
            frame.ProfileInvocation = profileInvocation;
            code = frame.Chunk.Code;
            InterpreterContext.RecordTailCall();
        }
        else
        {
            sp = procIdx;
            if (frameCount >= MaxFrames)
                throw new LispException($"VM: call stack overflow (depth {MaxFrames})");
            frames[frameCount++] = new CallFrame(vmClosure.Chunk, callEnv, sp)
            {
                CallSite = callSite,
                ProcedureName = procedureName,
                ProfileInvocation = profileInvocation,
            };
            InterpreterContext.RequireCurrent().PushDebugFrame(frames[frameCount - 1].ProcedureName, callSite ?? vmClosure.Chunk.RootExpr ?? new Lit(Pair.Empty), callEnv);
        }
        InterpreterContext.RecordIteration();
    }

    // Returns true when a new VM frame was pushed (non-tail VmClosure call), signalling
    // the dispatch loop to break and let the outer loop rebind the frame ref.
    private static bool InvokeProcedure(
        object? proc,
        Pair? callArgs,
        bool tail,
        Expression? callSite,
        ref object?[] stack,
        ref int sp,
        ref CallFrame[] frames,
        ref int frameCount,
        ref CallFrame frame,
        ref List<Instruction> code,
        int procIdx)
    {
        TryEmitTraceCall(callSite, callArgs);

        switch (proc)
        {
            case VmClosure vmClosure:
                InvokeVmClosure(vmClosure, callArgs, tail, callSite, ref stack, ref sp, ref frames, ref frameCount, ref frame, ref code, procIdx);
                return !tail;
            case Closure treeWalkClosure:
                sp = procIdx;
                {
                    var context = InterpreterContext.RequireCurrent();
                    var profile = context.BeginFunctionProfile(
                        treeWalkClosure.DebugName ?? "<procedure>", frame.ProfileInvocation?.Node);
                    object result;
                    try
                    {
                        result = ResolveTailCalls(treeWalkClosure.Eval(callArgs));
                    }
                    finally
                    {
                        context.EndFunctionProfile(profile);
                    }
                    TryEmitTraceReturn(callSite, result);
                    Push(ref stack, ref sp, result);
                }
                return false;
            case Primitive prim:
                sp = procIdx;
                InterpreterContext.RecordPrimCall();
                {
                    var result = prim(callArgs ?? Pair.Empty);
                    TryEmitTraceReturn(callSite, result);
                    Push(ref stack, ref sp, result);
                }
                return false;
            default:
                throw new LispException($"VM: not a procedure: {Util.Dump(proc)}");
        }
    }

    private static bool TryGetTracedCallSymbol(Expression? callSite, out Symbol symbol)
    {
        symbol = null!;
        if (callSite is not App app || app.Rator is not Var ratorVar)
            return false;

        if (!Expression.IsTraceOn(ratorVar.id))
            return false;

        symbol = ratorVar.id;
        return true;
    }

    private static void TryEmitTraceCall(Expression? callSite, Pair? callArgs)
    {
        if (TryGetTracedCallSymbol(callSite, out var tracedSymbol))
            TraceOutput.EmitCall(tracedSymbol, callArgs, callSite);
    }

    private static void TryEmitTraceReturn(Expression? callSite, object? result)
    {
        if (TryGetTracedCallSymbol(callSite, out var tracedSymbol))
            TraceOutput.EmitReturn(tracedSymbol, result, callSite);
    }

    private static bool TryGetTracedPrimitiveSymbol(Primitive primitive, out Symbol symbol)
    {
        symbol = null!;
        if (!Expression.Trace)
            return false;

        foreach (var primitiveName in Prim.GetPrimitiveNamesForProfile())
        {
            if (!Prim.TryGetPrimitive(primitiveName, out var candidate))
                continue;
            if (candidate != primitive)
                continue;

            var candidateSymbol = Symbol.Create(primitiveName);
            if (!Expression.IsTraceOn(candidateSymbol))
                return false;

            symbol = candidateSymbol;
            return true;
        }

        return false;
    }

    private static void TryEmitTracePrimitiveCall(Primitive primitive, Pair? callArgs)
    {
        if (TryGetTracedPrimitiveSymbol(primitive, out var tracedSymbol))
            TraceOutput.EmitCall(tracedSymbol, callArgs, sourceExpr: null);
    }

    private static void TryEmitTracePrimitiveReturn(Primitive primitive, object? result)
    {
        if (TryGetTracedPrimitiveSymbol(primitive, out var tracedSymbol))
            TraceOutput.EmitReturn(tracedSymbol, result, sourceExpr: null);
    }

    public static object Execute(Chunk chunk, Env env)
    {
        TraceOutput.Reset();
        var stack = new object?[256];
        int sp = 0;
        var frames = new CallFrame[MaxFrames];
        var interpreterContext = InterpreterContext.RequireCurrent();
        interpreterContext.ResetDebugFrameStack();
        int frameCount = 0;
        frames[frameCount++] = new CallFrame(chunk, env, 0)
        {
            CallSite = chunk.RootExpr,
            ProcedureName = "<top-level>",
            ProfileInvocation = interpreterContext.BeginFunctionProfile("<top-level>", null),
        };
        interpreterContext.PushDebugFrame("<top-level>", chunk.RootExpr ?? new Lit(Pair.Empty), env);

        try
        {
            while (frameCount > 0)
            {
                ref var frame = ref frames[frameCount - 1];
                var code = frame.Chunk.Code;

                while (true)
                {
                    bool stayInCurrentFrame = true;

                    InterpreterContext.RequireCurrent().TryPause(GetCurrentSource(frame) ?? frame.CallSite ?? frame.Chunk.RootExpr ?? new Lit(Pair.Empty),
                        frame.ProcedureName, frame.Env, isProcedureEntry: frameCount > 1 && frame.Pc == 0);

                    if (frame.Pc >= code.Count)
                    {
                        ReturnToCaller(ref stack, ref sp, ref frameCount, in frame);
                        stayInCurrentFrame = false;
                        break;
                    }

                    int instructionIndex = frame.Pc;
                    var instructionChunk = frame.Chunk;
                    var instr = code[frame.Pc++];
                    using var instructionProfile = InterpreterContext.RequireCurrent()
                        .StartVmInstructionProfile(instructionChunk, instructionIndex);
                    switch (instr.Op)
                    {
                    case OpCode.LOAD_CONST:
                        Push(ref stack, ref sp, frame.Chunk.Constants[instr.Operand]);
                        break;
                    case OpCode.LOAD_VAR:
                    {
                        var sym = frame.Chunk.Symbols[instr.Operand];
                        Push(ref stack, ref sp, frame.Env.Apply(sym));
                        break;
                    }
                    case OpCode.STORE_VAR:
                    {
                        var sym = frame.Chunk.Symbols[instr.Operand];
                        frame.Env.Bind(sym, stack[--sp]!);
                        Push(ref stack, ref sp, sym);
                        break;
                    }
                    case OpCode.DEFINE_VAR:
                    {
                        var sym = frame.Chunk.Symbols[instr.Operand];
                        var value = stack[--sp]!;
                        Util.ApplyDocComment(value, sym.ToString());
                        frame.Env.table[sym] = value;
                        Push(ref stack, ref sp, sym);
                        break;
                    }
                    case OpCode.POP:
                        sp--;
                        break;
                    case OpCode.JUMP:
                        frame.Pc = instr.Operand;
                        break;
                    case OpCode.JUMP_IF_FALSE:
                    {
                        var v = stack[--sp];
                        if (v is bool b && !b)
                            frame.Pc = instr.Operand;
                        break;
                    }
                    case OpCode.RETURN:
                    {
                        ReturnToCaller(ref stack, ref sp, ref frameCount, in frame);
                        stayInCurrentFrame = false;
                        break;
                    }
                    case OpCode.MAKE_CLOSURE:
                    {
                        var proto = frame.Chunk.Prototypes[instr.Operand];
                        Push(ref stack, ref sp, new VmClosure(proto, frame.Env));
                        break;
                    }
                    case OpCode.CALL:
                    case OpCode.TAIL_CALL:
                    {
                        int argc = instr.Operand;
                        int procIdx = sp - argc - 1;
                        var proc = stack[procIdx];
                        var callArgs = BuildArgPair(stack, sp, argc);
                        if (InvokeProcedure(proc, callArgs, instr.Op == OpCode.TAIL_CALL, GetCurrentSource(frame), ref stack, ref sp, ref frames, ref frameCount, ref frame, ref code, procIdx))
                            stayInCurrentFrame = false;
                        break;
                    }
                    case OpCode.CALL_LIST:
                    case OpCode.TAIL_CALL_LIST:
                    {
                        var rawArgs = stack[--sp];
                        int procIdx = sp - 1;
                        var proc = stack[procIdx];
                        var callArgs = NormalizeArgList(rawArgs);
                        if (InvokeProcedure(proc, callArgs, instr.Op == OpCode.TAIL_CALL_LIST, GetCurrentSource(frame), ref stack, ref sp, ref frames, ref frameCount, ref frame, ref code, procIdx))
                            stayInCurrentFrame = false;
                        break;
                    }
                    case OpCode.PRIM:
                    {
                        var (primIdx, argc) = Instruction.UnpackPrimOperand(instr.Operand);
                        var prim = frame.Chunk.Primitives[primIdx];
                        var args = BuildArgPair(stack, sp, argc);
                        sp -= argc;
                        TryEmitTracePrimitiveCall(prim, args);
                        InterpreterContext.RecordPrimCall();
                        var result = prim(args!);
                        TryEmitTracePrimitiveReturn(prim, result);
                        Push(ref stack, ref sp, result);
                        break;
                    }
                    case OpCode.PRIM_LIST:
                    {
                        var prim = frame.Chunk.Primitives[instr.Operand];
                        var args = NormalizeArgList(stack[--sp]);
                        TryEmitTracePrimitiveCall(prim, args);
                        InterpreterContext.RecordPrimCall();
                        var result = prim(args ?? Pair.Empty);
                        TryEmitTracePrimitiveReturn(prim, result);
                        Push(ref stack, ref sp, result);
                        break;
                    }
                    case OpCode.DEFINE_LIBRARY:
                    {
                        var defineLibraryExpr = frame.Chunk.AstNodes[instr.Operand];
                        Push(ref stack, ref sp, defineLibraryExpr.Eval(frame.Env));
                        break;
                    }
                    case OpCode.EVAL:
                    {
                        var datumValue = stack[--sp];
                        Push(ref stack, ref sp, Evaluate.EvalDatumInEnv(datumValue, frame.Env));
                        break;
                    }
                    case OpCode.INTERP:
                    {
                        var astExpr = frame.Chunk.AstNodes[instr.Operand];
                        InterpreterContext.RecordInterpExec(astExpr);
                        Push(ref stack, ref sp, ResolveTailCalls(astExpr.Eval(frame.Env)));
                        break;
                    }
                    }
                    if (stayInCurrentFrame)
                        continue;

                    break;
                }
            }
        }
        catch (Exception ex)
        {
            TraceOutput.FlushPending();
            var currentSource = frameCount > 0 ? GetCurrentSource(frames[frameCount - 1]) : chunk.RootExpr;
            var source = currentSource?.Source
                ?? (frameCount > 0 ? frames[frameCount - 1].Chunk.RootExpr?.Source : null)
                ?? chunk.RootExpr?.Source;
            throw ExceptionDisplay.Attach(ex, source, BuildSchemeStack(frames, frameCount, currentSource));
        }

        TraceOutput.FlushPending();

        return sp > 0 ? stack[sp - 1]! : Pair.Empty;
    }

    private static string GetProcedureName(Closure closure, Chunk chunk)
    {
        if (!string.IsNullOrWhiteSpace(closure.DebugName))
            return closure.DebugName!;

        return chunk.RootExpr is Lambda lambda
            ? $"lambda {Util.Dump(lambda.Ids)}"
            : "<procedure>";
    }

    private static Expression? GetCurrentSource(CallFrame frame)
    {
        int sourceIndex = frame.Pc - 1;
        if (sourceIndex >= 0 && sourceIndex < frame.Chunk.SourceMap.Count)
            return frame.Chunk.SourceMap[sourceIndex] ?? frame.CallSite ?? frame.Chunk.RootExpr;

        return frame.CallSite ?? frame.Chunk.RootExpr;
    }

    private static IReadOnlyList<SchemeStackFrame> BuildSchemeStack(CallFrame[] frames, int frameCount, Expression? currentSource)
    {
        List<SchemeStackFrame> stack = [];
        for (int index = frameCount - 1; index >= 0; index--)
        {
            var frame = frames[index];
            var source = index == frameCount - 1
                ? currentSource ?? frame.CallSite ?? frame.Chunk.RootExpr
                : frame.CallSite ?? frame.Chunk.RootExpr;

            if (source == null && string.IsNullOrWhiteSpace(frame.ProcedureName))
                continue;

            stack.Add(new SchemeStackFrame(
                frame.ProcedureName ?? "<procedure>",
                source != null ? FormatSource(source) : string.Empty,
                source?.Source ?? frame.CallSite?.Source ?? frame.Chunk.RootExpr?.Source));
        }

        return stack;
    }

    private static Pair? BuildArgPair(object?[] stack, int sp, int argc)
    {
        if (argc == 0) return null;
        Pair? head = null;
        Pair? tail = null;
        for (int i = sp - argc; i < sp; i++)
            Pair.AppendTail(ref head, ref tail, stack[i]);
        return head;
    }

    private static void EnsureStack(ref object?[] stack, int sp)
    {
        if (sp >= stack.Length)
            Array.Resize(ref stack, stack.Length * 2);
    }

    private static string FormatSource(Expression expr)
    {
        static string JoinForms(IEnumerable<string> forms) => string.Join(" ", forms.Where(form => form.Length > 0));

        static IEnumerable<string> FormatExprList(Pair? exprs)
        {
            if (exprs == null) yield break;
            foreach (object expr in exprs)
                yield return expr is Expression e ? FormatSource(e) : Util.Dump(expr);
        }

        return expr switch
        {
            Lit lit => Util.Dump(lit.Datum),
            Var v => v.id.ToString() ?? "<?>",
            Define def => $"(define {def.NameSym} {FormatSource(def.ValExpr)})",
            Assignment asgn => $"(set! {asgn.Id} {FormatSource(asgn.ValExpr)})",
            Lambda lam => $"(lambda {Util.Dump(lam.Ids)}{(lam.RawBody != null || lam.Body != null ? " " : "")}{JoinForms(FormatExprList(lam.RawBody ?? lam.Body))})",
            If ifExpr => $"(if {FormatSource(ifExpr.Test)} {FormatSource(ifExpr.ThenExpr)} {FormatSource(ifExpr.ElseExpr)})",
            App app => $"({FormatSource(app.Rator)}{(app.Rands != null ? " " : "")}{JoinForms(FormatExprList(app.Rands))})",
            Prim prim => $"({FormatPrimitiveName(prim.PrimDelegate)}{(prim.Rands != null ? " " : "")}{JoinForms(FormatExprList(prim.Rands))})",
            _ => expr.ToString() ?? Util.Dump(expr),
        };
    }

    private static string FormatPrimitiveName(Primitive primitive)
        => Prim.GetPrimitiveDisplayName(primitive);

    private static string IndentText(int indent) => new(' ', Math.Max(0, indent));

    private static void AppendClosingParen(List<string> lines)
    {
        if (lines.Count == 0)
        {
            lines.Add(")");
            return;
        }

        lines[^1] += ")";
    }

    private static void AppendIndentedLines(List<string> lines, IEnumerable<string> childLines)
    {
        foreach (string line in childLines)
            lines.Add(line);
    }

    private static IEnumerable<Expression> GetLambdaBodyForms(Lambda lam)
    {
        if (lam.Body != null)
        {
            foreach (object bodyExpr in lam.Body)
                if (bodyExpr is Expression expr)
                    yield return expr;
            yield break;
        }

        if (lam.RawBody != null)
            foreach (object bodyExpr in lam.RawBody)
                yield return bodyExpr is Expression expr ? expr : Expression.Parse(bodyExpr);
    }

    private static bool IsAtomicSourceExpression(Expression expr) => expr is Lit or Var;

    private static int CountExpressionItems(Pair? exprs)
    {
        int count = 0;
        if (exprs == null) return count;
        foreach (object _ in exprs)
            count++;
        return count;
    }

    private static bool AllAtomicSourceExpressions(Pair? exprs)
    {
        if (exprs == null) return true;
        foreach (object expr in exprs)
            if (expr is not Expression sourceExpr || !IsAtomicSourceExpression(sourceExpr))
                return false;
        return true;
    }

    private static bool HasCompactLambdaBody(Lambda lam)
    {
        int bodyCount = 0;
        foreach (Expression bodyExpr in GetLambdaBodyForms(lam))
        {
            bodyCount++;
            if (!IsAtomicSourceExpression(bodyExpr) || bodyCount > 1)
                return false;
        }

        return true;
    }

    private static bool IsCompactInlineSource(Expression expr)
        => expr switch
        {
            Lit or Var => true,
            Define def => IsAtomicSourceExpression(def.ValExpr),
            Assignment asgn => IsAtomicSourceExpression(asgn.ValExpr),
            Lambda lam => HasCompactLambdaBody(lam),
            If ifExpr => IsAtomicSourceExpression(ifExpr.Test)
                && IsAtomicSourceExpression(ifExpr.ThenExpr)
                && IsAtomicSourceExpression(ifExpr.ElseExpr),
            App app => app.Rator is Var && CountExpressionItems(app.Rands) <= 2 && AllAtomicSourceExpressions(app.Rands),
            Prim prim => CountExpressionItems(prim.Rands) <= 2 && AllAtomicSourceExpressions(prim.Rands),
            _ => false,
        };

    private static int GetSoftInlineWidth(Expression expr)
        => expr switch
        {
            Lit or Var => int.MaxValue,
            App or Prim => 44,
            If => 48,
            Lambda => 52,
            Define or Assignment => 56,
            _ => 60,
        };

    private static bool ShouldInlineSource(Expression expr, int width, int indent, string inline)
    {
        if (indent + inline.Length > width)
            return false;

        if (IsCompactInlineSource(expr))
            return true;

        return inline.Length <= GetSoftInlineWidth(expr);
    }

    private static List<string> PrettyFormatSource(Expression expr, int width, int indent = 0)
    {
        string inline = FormatSource(expr);
        if (ShouldInlineSource(expr, width, indent, inline))
            return [IndentText(indent) + inline];

        switch (expr)
        {
            case Lit or Var:
                return [IndentText(indent) + inline];

            case Define def:
            {
                List<string> lines = [IndentText(indent) + $"(define {def.NameSym}"];
                AppendIndentedLines(lines, PrettyFormatSource(def.ValExpr, width, indent + 2));
                AppendClosingParen(lines);
                return lines;
            }

            case Assignment asgn:
            {
                List<string> lines = [IndentText(indent) + $"(set! {asgn.Id}"];
                AppendIndentedLines(lines, PrettyFormatSource(asgn.ValExpr, width, indent + 2));
                AppendClosingParen(lines);
                return lines;
            }

            case Lambda lam:
            {
                List<string> lines = [IndentText(indent) + $"(lambda {Util.Dump(lam.Ids)}"];
                foreach (Expression bodyExpr in GetLambdaBodyForms(lam))
                    AppendIndentedLines(lines, PrettyFormatSource(bodyExpr, width, indent + 2));
                AppendClosingParen(lines);
                return lines;
            }

            case If ifExpr:
            {
                List<string> lines = [IndentText(indent) + "(if"];
                AppendIndentedLines(lines, PrettyFormatSource(ifExpr.Test, width, indent + 2));
                AppendIndentedLines(lines, PrettyFormatSource(ifExpr.ThenExpr, width, indent + 2));
                AppendIndentedLines(lines, PrettyFormatSource(ifExpr.ElseExpr, width, indent + 2));
                AppendClosingParen(lines);
                return lines;
            }

            case App app:
            {
                bool inlineRator = app.Rator is Var or Lit;
                List<string> lines;

                if (inlineRator)
                {
                    lines = [IndentText(indent) + $"({FormatSource(app.Rator)}"];
                }
                else
                {
                    lines = PrettyFormatSource(app.Rator, width, indent + 1);
                    if (lines.Count == 0)
                        lines = [IndentText(indent) + "("];
                    else
                        lines[0] = IndentText(indent) + "(" + lines[0].TrimStart();
                }

                if (app.Rands != null)
                    foreach (object arg in app.Rands)
                        if (arg is Expression argExpr)
                            AppendIndentedLines(lines, PrettyFormatSource(argExpr, width, indent + 2));
                        else
                            lines.Add(IndentText(indent + 2) + Util.Dump(arg));
                AppendClosingParen(lines);
                return lines;
            }

            case Prim prim:
            {
                List<string> lines = [IndentText(indent) + $"({FormatPrimitiveName(prim.PrimDelegate)}"];
                if (prim.Rands != null)
                    foreach (object arg in prim.Rands)
                        if (arg is Expression argExpr)
                            AppendIndentedLines(lines, PrettyFormatSource(argExpr, width, indent + 2));
                        else
                            lines.Add(IndentText(indent + 2) + Util.Dump(arg));
                AppendClosingParen(lines);
                return lines;
            }

            default:
                return [IndentText(indent) + inline];
        }
    }

    private static IEnumerable<Expression> GetChildExpressions(Expression expr)
    {
        switch (expr)
        {
            case Define def:
                yield return def.ValExpr;
                yield break;
            case Assignment asgn:
                yield return asgn.ValExpr;
                yield break;
            case Lambda lam when lam.Body != null:
                foreach (object bodyExpr in lam.Body)
                    if (bodyExpr is Expression body)
                        yield return body;
                yield break;
            case If ifExpr:
                yield return ifExpr.Test;
                yield return ifExpr.ThenExpr;
                yield return ifExpr.ElseExpr;
                yield break;
            case App app:
                yield return app.Rator;
                if (app.Rands != null)
                    foreach (object arg in app.Rands)
                        if (arg is Expression argExpr)
                            yield return argExpr;
                yield break;
            case Prim prim when prim.Rands != null:
                foreach (object arg in prim.Rands)
                    if (arg is Expression argExpr)
                        yield return argExpr;
                yield break;
        }
    }

    private static bool TryGetSourceDepth(Expression current, Expression target, int depth, out int foundDepth)
    {
        if (ReferenceEquals(current, target))
        {
            foundDepth = depth;
            return true;
        }

        foreach (var child in GetChildExpressions(current))
            if (TryGetSourceDepth(child, target, depth + 1, out foundDepth))
                return true;

        foundDepth = 0;
        return false;
    }

    private static bool ContainsExpression(Expression current, Expression target)
    {
        if (ReferenceEquals(current, target)) return true;
        foreach (var child in GetChildExpressions(current))
            if (ContainsExpression(child, target))
                return true;
        return false;
    }

    private static bool IsAncestorSection(Expression candidateAncestor, Expression current)
        => !ReferenceEquals(candidateAncestor, current) && ContainsExpression(candidateAncestor, current);

    private static int GetSourceDepth(Chunk chunk, Expression source)
    {
        if (chunk.RootExpr == null) return 0;
        return TryGetSourceDepth(chunk.RootExpr, source, 0, out int depth) ? depth : 0;
    }

    private static bool ShouldDisplaySource(Expression source)
        => DisassemblyVerbose || !BytecodeCompiler.IsSimpleSectionExpr(source);

    private static string GetOpcodeDescription(OpCode op) => op switch
    {
        OpCode.LOAD_CONST => "load-const      ",
        OpCode.LOAD_VAR => "load-var        ",
        OpCode.STORE_VAR => "store-var       ",
        OpCode.DEFINE_VAR => "define-var      ",
        OpCode.POP => "pop             ",
        OpCode.JUMP => "jump            ",
        OpCode.JUMP_IF_FALSE => "jump-if-false   ",
        OpCode.RETURN => "return          ",
        OpCode.MAKE_CLOSURE => "make-closure    ",
        OpCode.CALL => "call            ",
        OpCode.CALL_LIST => "call-list       ",
        OpCode.TAIL_CALL => "tail-call       ",
        OpCode.TAIL_CALL_LIST => "tail-call-list  ",
        OpCode.PRIM => "prim            ",
        OpCode.PRIM_LIST => "prim-list       ",
        OpCode.DEFINE_LIBRARY => "define-library  ",
        OpCode.EVAL => "eval            ",
        OpCode.INTERP => "interp          ",
        _ => op.ToString().PadRight(16),
    };

    private static string GetOpcodeAlias(OpCode op) => op switch
    {
        OpCode.LOAD_CONST => "ldc      ",
        OpCode.LOAD_VAR => "ldv      ",
        OpCode.STORE_VAR => "stv      ",
        OpCode.DEFINE_VAR => "def      ",
        OpCode.POP => "pop      ",
        OpCode.JUMP => "jmp      ",
        OpCode.JUMP_IF_FALSE => "jif      ",
        OpCode.RETURN => "ret      ",
        OpCode.MAKE_CLOSURE => "clos     ",
        OpCode.CALL => "call     ",
        OpCode.CALL_LIST => "call*    ",
        OpCode.TAIL_CALL => "tcall    ",
        OpCode.TAIL_CALL_LIST => "tcall*   ",
        OpCode.PRIM => "prim     ",
        OpCode.PRIM_LIST => "prim*    ",
        OpCode.DEFINE_LIBRARY => "deflib   ",
        OpCode.EVAL => "eval     ",
        OpCode.INTERP => "interp   ",
        _ => op.ToString().ToLowerInvariant().PadRight(9),
    };

    private static string FormatArgumentCount(int count)
        => count == 1 ? "1 arg" : $"{count} args";

    private static string GetOpcodeShortDescription(Instruction instruction, Chunk chunk)
        => instruction.Op switch
        {
            OpCode.LOAD_CONST => "Push constant.",
            OpCode.LOAD_VAR => "Load binding; push value.",
            OpCode.STORE_VAR => "Update existing binding.",
            OpCode.DEFINE_VAR => "Define binding in current environment.",
            OpCode.POP => "Discard top stack value.",
            OpCode.JUMP => "Jump to target.",
            OpCode.JUMP_IF_FALSE => "Pop condition; jump if false.",
            OpCode.RETURN => "Return result to caller.",
            OpCode.MAKE_CLOSURE => "Create closure in current environment.",
            OpCode.CALL => $"Consume callee + {FormatArgumentCount(instruction.Operand)}; push result.",
            OpCode.CALL_LIST => "Consume callee + argument list; push result.",
            OpCode.TAIL_CALL => $"Consume callee + {FormatArgumentCount(instruction.Operand)}; tail-call reuses frame; result returns to caller.",
            OpCode.TAIL_CALL_LIST => "Consume callee + argument list; tail-call reuses frame; result returns to caller.",
            OpCode.PRIM => Prim.GetShortDescription(
                chunk.Primitives[Instruction.UnpackPrimOperand(instruction.Operand).PrimIdx])
                ?? $"Call a built-in primitive with {Instruction.UnpackPrimOperand(instruction.Operand).Argc} arguments.",
            OpCode.PRIM_LIST => Prim.GetShortDescription(chunk.Primitives[instruction.Operand])
                ?? "Call a built-in primitive with an argument list from the stack.",
            OpCode.DEFINE_LIBRARY => "Evaluate define-library form.",
            OpCode.EVAL => "Evaluate datum in current environment.",
            OpCode.INTERP => "Execute AST via interpreter fallback.",
            _ => instruction.Op.ToString(),
        };

    private static bool UseCompactDisassembly(Chunk chunk, DisassemblyMode mode)
        => mode switch
        {
            DisassemblyMode.Compact => true,
            DisassemblyMode.Full => false,
            _ => chunk.Code.Count >= Math.Max(1, CompactDisassemblyThreshold),
        };

    private static bool IsJumpInstruction(OpCode op)
        => op is OpCode.JUMP or OpCode.JUMP_IF_FALSE;

    private static HashSet<int> CollectBasicBlockStarts(Chunk chunk)
    {
        HashSet<int> starts = [];
        if (chunk.Code.Count > 0)
            starts.Add(0);

        for (int i = 0; i < chunk.Code.Count; i++)
        {
            var instr = chunk.Code[i];
            if (IsJumpInstruction(instr.Op))
            {
                if (instr.Operand >= 0 && instr.Operand < chunk.Code.Count)
                    starts.Add(instr.Operand);
                if (i + 1 < chunk.Code.Count)
                    starts.Add(i + 1);
            }
            else if (instr.Op is (OpCode.RETURN or OpCode.TAIL_CALL or OpCode.TAIL_CALL_LIST)
                && i + 1 < chunk.Code.Count)
            {
                starts.Add(i + 1);
            }
        }
        return starts;
    }

    private static string FormatBlockTarget(int target, int instructionCount)
        => target >= 0 && target < instructionCount ? $"B{target:D4}" : "exit";

    private static string FormatJumpDirection(int fromPc, int targetPc)
    {
        int delta = targetPc - fromPc;
        if (delta == 0)
            return "self";

        string dir = delta > 0 ? "forward" : "backward";
        string signed = delta > 0 ? $"+{delta}" : delta.ToString();
        return $"{dir} {signed}";
    }

    private static int? GetStackDelta(Instruction instruction)
    {
        return instruction.Op switch
        {
            OpCode.LOAD_CONST or OpCode.LOAD_VAR or OpCode.MAKE_CLOSURE
                or OpCode.DEFINE_LIBRARY or OpCode.INTERP => 1,
            OpCode.STORE_VAR or OpCode.DEFINE_VAR or OpCode.JUMP or OpCode.RETURN
                or OpCode.EVAL or OpCode.PRIM_LIST => 0,
            OpCode.POP or OpCode.JUMP_IF_FALSE => -1,
            OpCode.CALL or OpCode.TAIL_CALL => -instruction.Operand,
            OpCode.CALL_LIST or OpCode.TAIL_CALL_LIST => -1,
            OpCode.PRIM => 1 - Instruction.UnpackPrimOperand(instruction.Operand).Argc,
            _ => null,
        };
    }

    private static string GetStackEffect(Instruction instruction)
    {
        int? effect = GetStackDelta(instruction);
        return effect switch
        {
            > 0 => $"+{effect}",
            0 => "0",
            < 0 => effect!.Value.ToString(),
            _ => "  ",
        };
    }

    private const int UnreachableStackDepth = int.MinValue;
    private const int InconsistentStackDepth = int.MinValue + 1;

    private static int[] CollectStackDepths(Chunk chunk)
    {
        int[] depths = Enumerable.Repeat(UnreachableStackDepth, chunk.Code.Count).ToArray();
        if (depths.Length == 0)
            return depths;

        Queue<int> pending = new();
        depths[0] = 0;
        pending.Enqueue(0);

        void MergeDepth(int target, int depth)
        {
            if (target < 0 || target >= depths.Length)
                return;

            int current = depths[target];
            if (current == UnreachableStackDepth)
            {
                depths[target] = depth;
                pending.Enqueue(target);
            }
            else if (current != InconsistentStackDepth
                && (depth == InconsistentStackDepth || current != depth))
            {
                depths[target] = InconsistentStackDepth;
                pending.Enqueue(target);
            }
        }

        while (pending.TryDequeue(out int pc))
        {
            var instruction = chunk.Code[pc];
            int depth = depths[pc];
            int? delta = GetStackDelta(instruction);
            int nextDepth = depth == InconsistentStackDepth || delta == null
                ? InconsistentStackDepth
                : depth + delta.Value;

            if (instruction.Op == OpCode.JUMP)
            {
                MergeDepth(instruction.Operand, nextDepth);
            }
            else if (instruction.Op == OpCode.JUMP_IF_FALSE)
            {
                MergeDepth(instruction.Operand, nextDepth);
                MergeDepth(pc + 1, nextDepth);
            }
            else if (instruction.Op is not (OpCode.RETURN or OpCode.TAIL_CALL or OpCode.TAIL_CALL_LIST))
            {
                MergeDepth(pc + 1, nextDepth);
            }
        }

        return depths;
    }

    private static string FormatStackDepth(int depth) => depth switch
    {
        UnreachableStackDepth => "--",
        InconsistentStackDepth => "?",
        _ => depth.ToString(),
    };

    private static string FormatConstantValue(object? value)
    {
        if (value == null) return "nil";
        if (value is bool b) return b ? "#t" : "#f";
        if (value is Symbol s) return $"'{s}";
        if (value is string str) return $"\"{str}\"";
        if (value is Pair p)
        {
            if (Pair.IsNull(p)) return "'()";
            return Util.Dump(value).Length > 40 ? Util.Dump(value)[..37] + "..." : Util.Dump(value);
        }
        var dumped = Util.Dump(value);
        return dumped.Length > 50 ? dumped[..47] + "..." : dumped;
    }

    private static string FormatParameterList(Pair? paramSpec)
    {
        if (paramSpec == null) return "()";
        if (Pair.IsNull(paramSpec)) return "()";
        
        var parts = new List<string>();
        var current = paramSpec;
        
        while (current != null && !Pair.IsNull(current))
        {
            if (current.car is Symbol sym)
                parts.Add(sym.ToString()!);
            else
                break;
            
            if (current.cdr is Pair p)
                current = p;
            else if (current.cdr is Symbol restSym)
            {
                parts.Add(".");
                parts.Add(restSym.ToString()!);
                break;
            }
            else
                break;
        }
        
        return "(" + string.Join(" ", parts) + ")";
    }

    public static void Disassemble(Chunk chunk, string name = "top-level", string indent = "", DisassemblyMode mode = DisassemblyMode.Auto)
    {
        ConsoleOutput.WriteDisassemblyHeader(indent, name, chunk.Code.Count);
        var basicBlockStarts = CollectBasicBlockStarts(chunk);
        bool compact = UseCompactDisassembly(chunk, mode);

        if (indent == "")
        {
            ConsoleOutput.WriteLineSegments(
            [
                new(indent + "  Columns: PC  OPCODE  FX  SP  DETAILS", ConsoleColor.DarkGray),
            ]);
            ConsoleOutput.WriteLineSegments(
            [
                new(indent + "  Mode: ", ConsoleColor.DarkGray),
                new(compact ? "compact" : "full", compact ? ConsoleColor.DarkYellow : ConsoleColor.Gray),
                new(" (set by (disasm proc 'compact|'full|'auto))", ConsoleColor.DarkGray),
            ]);
            ConsoleOutput.WriteLineSegments(
            [
                new(indent + "  Net stack effect", ConsoleColor.DarkYellow),
                new(": +N = net push N values, -N = net pop N values, 0 = no change", ConsoleColor.DarkGray),
            ]);
            ConsoleOutput.WriteLineSegments(
            [
                new(indent + "  SP", ConsoleColor.DarkYellow),
                new(": operand-stack depth on entry to the instruction; ? = inconsistent paths, -- = unreachable", ConsoleColor.DarkGray),
            ]);
            if (compact)
            {
                ConsoleOutput.WriteLineSegments(
                [
                    new(indent + "  Compact aliases", ConsoleColor.DarkGray),
                    new(": ldc/ldv/stv/def/jmp/jif/ret/clos/call/call*/tcall/prim", ConsoleColor.DarkGray),
                ]);
            }
        }

        ConsoleOutput.WriteLineSegments(
        [
            new(indent + "  PC    OP               FX   SP   DETAILS", ConsoleColor.DarkGray),
        ]);
        ConsoleOutput.WriteLineSegments(
        [
            new(indent + "  ----  ----------------  ---  ---  -------", ConsoleColor.DarkGray),
        ]);

        Expression? currentSource = null;
        int[] stackDepths = CollectStackDepths(chunk);

        for (int i = 0; i < chunk.Code.Count; i++)
        {
            var instr = chunk.Code[i];
            if (basicBlockStarts.Contains(i))
            {
                ConsoleOutput.WriteLineSegments(
                [
                    new(indent + "  B", ConsoleColor.DarkCyan),
                    new(i.ToString("D4"), ConsoleColor.Cyan),
                    new(":", ConsoleColor.DarkCyan),
                ]);
            }

            var source = i < chunk.SourceMap.Count ? chunk.SourceMap[i] : null;
            if (source != null && !ReferenceEquals(source, currentSource))
            {
                if (ShouldDisplaySource(source) && (currentSource == null || !IsAncestorSection(source, currentSource)))
                {
                    int sourceDepth = GetSourceDepth(chunk, source);
                    int width = ConsoleOutput.GetDisassemblySourceWidth(indent, sourceDepth);
                    List<string> sourceLines = PrettyFormatSource(source, width);
                    if (sourceLines.Count > 0) // Indent the first line to align with the instruction lines "source"
                        sourceLines[0] = " " + sourceLines[0].TrimStart();
                    ConsoleOutput.WriteDisassemblySource(indent, sourceDepth, sourceLines);
                }
                currentSource = source;
            }
            List<ConsoleOutput.Segment> segments =
            [
                new(indent + "  "),
                new(i.ToString("D4"), ConsoleColor.DarkGray),
                new("  ", ConsoleColor.DarkGray),
                new(compact ? GetOpcodeAlias(instr.Op) : GetOpcodeDescription(instr.Op), ConsoleColor.Cyan),
                new("  ", ConsoleColor.DarkGray),
                new(GetStackEffect(instr).PadLeft(3), ConsoleColor.DarkYellow),
                new("  ", ConsoleColor.DarkGray),
                new(FormatStackDepth(stackDepths[i]).PadLeft(3), ConsoleColor.DarkYellow),
                new("  ", ConsoleColor.DarkGray),
            ];
            switch (instr.Op)
            {
                case OpCode.LOAD_CONST:
                    segments.Add(new(compact ? "c[" : "const[", ConsoleColor.DarkGray));
                    segments.Add(new(instr.Operand.ToString(), ConsoleColor.Yellow));
                    segments.Add(new("] = ", ConsoleColor.DarkGray));
                    segments.Add(new(FormatConstantValue(chunk.Constants[instr.Operand]), ConsoleColor.Gray));
                    break;
                case OpCode.LOAD_VAR:
                case OpCode.STORE_VAR:
                case OpCode.DEFINE_VAR:
                    segments.Add(new(compact ? "s[" : "sym[", ConsoleColor.DarkGray));
                    segments.Add(new(instr.Operand.ToString(), ConsoleColor.Yellow));
                    segments.Add(new("] = ", ConsoleColor.DarkGray));
                    segments.Add(new(chunk.Symbols[instr.Operand].ToString()!, ConsoleColor.Magenta));
                    break;
                case OpCode.JUMP:
                    segments.Add(new("target=", ConsoleColor.DarkGray));
                    segments.Add(new(FormatBlockTarget(instr.Operand, chunk.Code.Count), ConsoleColor.Yellow));
                    segments.Add(new("  (", ConsoleColor.DarkGray));
                    segments.Add(new(FormatJumpDirection(i, instr.Operand), ConsoleColor.DarkYellow));
                    segments.Add(new(")", ConsoleColor.DarkGray));
                    break;
                case OpCode.JUMP_IF_FALSE:
                    segments.Add(new("false->", ConsoleColor.DarkGray));
                    segments.Add(new(FormatBlockTarget(instr.Operand, chunk.Code.Count), ConsoleColor.Yellow));
                    segments.Add(new(", fallthrough->", ConsoleColor.DarkGray));
                    segments.Add(new(FormatBlockTarget(i + 1, chunk.Code.Count), ConsoleColor.Yellow));
                    segments.Add(new("  (", ConsoleColor.DarkGray));
                    segments.Add(new(FormatJumpDirection(i, instr.Operand), ConsoleColor.DarkYellow));
                    segments.Add(new(")", ConsoleColor.DarkGray));
                    break;
                case OpCode.MAKE_CLOSURE:
                {
                    var proto = chunk.Prototypes[instr.Operand];
                    string paramStr = FormatParameterList(proto.Params);
                    segments.Add(new(compact ? "p[" : "proto[", ConsoleColor.DarkGray));
                    segments.Add(new(instr.Operand.ToString(), ConsoleColor.Yellow));
                    segments.Add(new(compact ? "]  λ" : "]  lambda", ConsoleColor.DarkGray));
                    segments.Add(new(paramStr, ConsoleColor.Gray));
                    break;
                }
                case OpCode.CALL:
                    segments.Add(new(compact ? "a=" : "argc=", ConsoleColor.DarkGray));
                    segments.Add(new(instr.Operand.ToString(), ConsoleColor.Yellow));
                    segments.Add(new(compact ? "  [fx: " : "  [effect: ", ConsoleColor.DarkGray));
                    segments.Add(new($"-{instr.Operand}", ConsoleColor.Yellow));
                    segments.Add(new("]", ConsoleColor.DarkGray));
                    break;
                case OpCode.CALL_LIST:
                    segments.Add(new(compact ? "(*call)" : "(list-call)", ConsoleColor.DarkGray));
                    break;
                case OpCode.TAIL_CALL:
                    segments.Add(new(compact ? "a=" : "argc=", ConsoleColor.DarkGray));
                    segments.Add(new(instr.Operand.ToString(), ConsoleColor.Yellow));
                    segments.Add(new("  ", ConsoleColor.DarkGray));
                    segments.Add(new("(tail)", ConsoleColor.DarkYellow));
                    break;
                case OpCode.TAIL_CALL_LIST:
                    segments.Add(new(compact ? "(*call tail)" : "(list-call-tail)", ConsoleColor.DarkGray));
                    break;
                case OpCode.PRIM:
                {
                    var (primIdx, argc) = Instruction.UnpackPrimOperand(instr.Operand);
                    var primitive = chunk.Primitives[primIdx];
                    string mname = Prim.GetPrimitiveDisplayName(primitive);
                    segments.Add(new(compact ? "p=" : "prim=", ConsoleColor.DarkGray));
                    segments.Add(new(mname, ConsoleColor.Green));
                    segments.Add(new("/", ConsoleColor.DarkGray));
                    segments.Add(new(argc.ToString(), ConsoleColor.Yellow));
                    break;
                }
                case OpCode.PRIM_LIST:
                {
                    var primitive = chunk.Primitives[instr.Operand];
                    string mname = Prim.GetPrimitiveDisplayName(primitive);
                    segments.Add(new(compact ? "p=" : "prim=", ConsoleColor.DarkGray));
                    segments.Add(new(mname, ConsoleColor.Green));
                    segments.Add(new("/list", ConsoleColor.DarkGray));
                    break;
                }
                case OpCode.DEFINE_LIBRARY:
                    segments.Add(new("(define-library)", ConsoleColor.DarkCyan));
                    break;
                case OpCode.EVAL:
                    segments.Add(new("(eval)", ConsoleColor.DarkCyan));
                    break;
                case OpCode.INTERP:
                {
                    var astNode = chunk.AstNodes[instr.Operand];
                    var astStr = astNode.ToString()!;
                    if (astStr.Length > 40)
                        astStr = astStr[..37] + "...";
                    segments.Add(new(compact ? "a=" : "ast=", ConsoleColor.DarkGray));
                    segments.Add(new(astStr, ConsoleColor.Gray));
                    break;
                }
                default:
                    if (instr.Operand != 0)
                    {
                        segments.Add(new("op=", ConsoleColor.DarkGray));
                        segments.Add(new(instr.Operand.ToString(), ConsoleColor.Yellow));
                    }
                    break;
            }
            segments.Add(new("  ; ", ConsoleColor.DarkGray));
            segments.Add(new(GetOpcodeShortDescription(instr, chunk), ConsoleColor.DarkGray));
            if (InterpreterContext.Current is { } context
                && context.TryGetVmInstructionProfile(chunk, i, out var profile))
            {
                double elapsedMs = profile.ElapsedTicks * 1000d / Stopwatch.Frequency;
                segments.Add(new("  profile: ", ConsoleColor.DarkGray));
                segments.Add(new($"exec={profile.Executions} total={elapsedMs:F3}ms", ConsoleColor.DarkYellow));
            }
            ConsoleOutput.WriteLineSegments(segments);
        }
        for (int p = 0; p < chunk.Prototypes.Count; p++)
        {
            var proto = chunk.Prototypes[p];
            string paramStr = FormatParameterList(proto.Params);
            Disassemble(proto, $"proto[{p}]  lambda{paramStr}", indent + "  ", mode);
        }
    }
}
