using System.Globalization;
using Vectra.Compiler.Ast;
using Vectra.Compiler.Semantics;

namespace Vectra.Compiler.Execution;

public sealed class Interpreter
{
    private const int MaxCallDepth = 10_000;
    private const int StackSizeBytes = 256 * 1024 * 1024;
    private static readonly Span NoSpan = new(0, 0, 0);

    private readonly SemanticModel _model;
    private readonly IProgramIO _io;

    private readonly List<ClassSymbol> _classes = [];
    private readonly Dictionary<MethodSymbol, MethodDecl> _methods = new();
    private readonly Dictionary<ConstructorSymbol, ConstructorDecl> _constructors = new();
    private readonly Dictionary<PropertySymbol, PropertyDecl> _properties = new();
    private readonly Dictionary<DataMemberSymbol, object?> _statics = new();
    private int _depth;

    public Interpreter(SemanticModel model, IProgramIO io)
    {
        _model = model;
        _io = io;
        Index();
    }

    public RunResult Run()
    {
        RunResult? result = null;
        var thread = new Thread(() => result = RunCore(), StackSizeBytes);
        thread.Start();
        thread.Join();
        return result!;
    }

    private RunResult RunCore()
    {
        try
        {
            var entry = FindEntryPoint();
            InitializeStatics();

            ObjectInstance? self = null;
            if (!entry.IsStatic)
            {
                var ctor = entry.Owner.Constructors.FirstOrDefault(c => c.Parameters.Count == 0) ??
                           throw new RuntimeError(RuntimeDiagnosticCodes.InvalidEntryPoint, NoSpan,
                               $"'{entry.Owner.Name}' needs a parameterless constructor to run an instance 'Main'.");
                self = Construct(ctor, Array.Empty<object?>(), NoSpan);
            }

            var value = InvokeMethod(entry, self, Array.Empty<object?>(), NoSpan);
            return new RunResult(value is int code ? code : 0, null);
        }
        catch (RuntimeError error)
        {
            return new RunResult(1, new Diagnostic(error.Code, error.Span.Line, error.Span.Column, error.Span.Length,
                error.Message, string.Empty,
                DiagnosticSeverity.Error));
        }
        catch (Exception ex)
        {
            return new RunResult(1,
                new Diagnostic(RuntimeDiagnosticCodes.InternalError, 0, 0, 0,
                    $"Internal interpreter error: {ex.GetType().Name}: {ex.Message}", string.Empty, DiagnosticSeverity.Error));
        }
    }

    private void Index()
    {
        CollectClasses(_model.Table.Root);
        foreach (var cls in _classes)
        {
            foreach (var member in cls.Declaration!.Members)
            {
                switch (member)
                {
                    case MethodDecl method when _model.SymbolOf(method) is MethodSymbol methodSymbol:
                        _methods[methodSymbol] = method;
                        break;
                    case ConstructorDecl constructor when _model.SymbolOf(constructor) is ConstructorSymbol ctor:
                        _constructors[ctor] = constructor;
                        break;
                    case PropertyDecl prop when _model.SymbolOf(prop) is PropertySymbol propSymbol:
                        _properties[propSymbol] = prop;
                        break;
                }
            }
        }
    }

    private void CollectClasses(SpaceSymbol space)
    {
        foreach (var cls in space.Classes.Values)
        {
            if (cls.Declaration is not null) _classes.Add(cls);
        }

        foreach (var child in space.Children.Values)
            CollectClasses(child);
    }

    private MethodSymbol FindEntryPoint()
    {
        var candidates = _classes
            .Where(c => c.Name == "Program")
            .SelectMany(c => c.Methods.Where(m => m is { Name: "Main", Parameters.Count: 0 }))
            .ToList();

        if (candidates.Count == 0)
            throw new RuntimeError(RuntimeDiagnosticCodes.NoEntryPoint, NoSpan,
                "No entry point found. Declare a class 'Program' with a parameterless 'Main' method.");
        if (candidates.Count > 1)
            throw new RuntimeError(RuntimeDiagnosticCodes.AmbiguousEntryPoint, NoSpan,
                "More than one 'Program.Main' was found.");

        var main = candidates[0];
        if (!ReferenceEquals(main.ReturnType, VTypes.Void) && !ReferenceEquals(main.ReturnType, VTypes.Int))
            throw new RuntimeError(RuntimeDiagnosticCodes.InvalidEntryPoint, NoSpan,
                "'Program.Main' must return void or int.");
        return main;
    }

    private void InitializeStatics()
    {
        foreach (var cls in _classes)
        {
            foreach (var member in cls.DataMembers.Values.Where(m => m.IsStatic))
                _statics[member] = DefaultOf(member.Type);
        }

        foreach (var cls in _classes)
        {
            var frame = new Frame(null);
            foreach (var field in cls.Declaration!.Members.OfType<FieldDecl>())
            {
                if (field.Initializer is null || (field.Modifiers & Modifiers.Static) == 0) continue;
                _statics[(DataMemberSymbol)_model.SymbolOf(field)!] = Eval(field.Initializer, frame);
            }
        }
    }

    private static object? DefaultOf(VType type)
    {
        if (ReferenceEquals(type, VTypes.Int)) return 0;
        if (ReferenceEquals(type, VTypes.Float)) return 0.0;
        if (ReferenceEquals(type, VTypes.Bool)) return false;
        return null;
    }

    private object? InvokeMethod(MethodSymbol method, object? self, object?[] args, Span span)
    {
        if (method.Owner.IsBuiltin) return InvokeBuiltin(method, self, args);
        return RunBody(_methods[method].Body, method.Parameters, args, self, method.ReturnType, method.Name, span);
    }

    private object? InvokeBuiltin(MethodSymbol method, object? self, object?[] args)
    {
        switch ($"{method.Owner.Name}.{method.Name}")
        {
            case "Console.Print":
                _io.Write((string?)args[0] ?? "");
                return null;
            case "Console.PrintLine":
                _io.Write(((string?)args[0] ?? "") + Environment.NewLine);
                return null;
            case "Console.ReadLine":
                return _io.ReadLine();
            case "object.ToString":
                return Stringify(self);
            case "object.GetTypeName":
                return TypeNameOf(self!);
            case "object.Equals":
                return self!.Equals(args[0]);
            case "object.GetHashCode":
                return self!.GetHashCode();
            default:
                throw new InvalidOperationException(
                    $"Built-in '{method.Owner.Name}.{method.Name}' has no implementation.");
        }
    }

    private ObjectInstance Construct(ConstructorSymbol ctor, object?[] args, Span span)
    {
        var cls = ctor.Owner;
        var instance = new ObjectInstance(cls);

        foreach (var member in cls.DataMembers.Values.Where(m => !m.IsStatic))
            instance.Members[member] = DefaultOf(member.Type);

        var initFrame = new Frame(instance);
        foreach (var field in cls.Declaration!.Members.OfType<FieldDecl>())
        {
            if (field.Initializer is null || (field.Modifiers & Modifiers.Static) != 0) continue;
            instance.Members[(DataMemberSymbol)_model.SymbolOf(field)!] = Eval(field.Initializer, initFrame);
        }

        if (_constructors.TryGetValue(ctor, out var decl))
            RunBody(decl.Body, ctor.Parameters, args, instance, VTypes.Void, cls.Name, span);

        return instance;
    }

    private object? RunBody(BlockStmt body, IReadOnlyList<ParameterSymbol> parameters, object?[] args,
        object? self, VType returnType, string name, Span span)
    {
        if (++_depth > MaxCallDepth)
        {
            _depth--;
            throw new RuntimeError(RuntimeDiagnosticCodes.CallDepthExceeded, span,
                $"Call depth exceeded {MaxCallDepth} (infinite recursion?).");
        }

        ObjectInstance? instance = null;
        if (self is ObjectInstance objectInstance)
        {
            instance = objectInstance;
        } else if (self is not null)
        {
            throw new RuntimeError(RuntimeDiagnosticCodes.InvalidBodyThis, span,
                "Attempted to run a body with `this` set to a primitive.");
        }

        try
        {
            var frame = new Frame(instance);
            for (var i = 0; i < parameters.Count; i++)
                frame.Locals[parameters[i]] = args[i];

            if (ExecStatements(body.Statements, frame) == Flow.Return)
                return frame.ReturnValue;

            if (!ReferenceEquals(returnType, VTypes.Void))
                throw new RuntimeError(RuntimeDiagnosticCodes.MissingReturn, span,
                    $"'{name}' finished without returning a value.");
            return null;
        }
        finally
        {
            _depth--;
        }
    }

    private Flow ExecStatements(IReadOnlyList<Stmt> statements, Frame frame)
    {
        foreach (var stmt in statements)
        {
            var flow = Exec(stmt, frame);
            if (flow != Flow.Normal) return flow;
        }

        return Flow.Normal;
    }

    private Flow Exec(Stmt stmt, Frame frame)
    {
        switch (stmt)
        {
            case VarDeclStmt var:
            {
                var local = (LocalSymbol)_model.SymbolOf(var)!;
                frame.Locals[local] =
                    var.Initializer is null ? DefaultOf(local.Type) : Eval(var.Initializer, frame);
                return Flow.Normal;
            }
            case ExprStmt expr:
                Eval(expr.Expression, frame);
                return Flow.Normal;
            case BlockStmt block:
                return ExecStatements(block.Statements, frame);
            case IfStmt ifStmt:
                if (AsBool(Eval(ifStmt.Condition, frame))) return Exec(ifStmt.Then, frame);
                return ifStmt.Else is null ? Flow.Normal : Exec(ifStmt.Else, frame);
            case WhileStmt whileStmt:
                while (AsBool(Eval(whileStmt.Condition, frame)))
                {
                    var flow = Exec(whileStmt.Body, frame);
                    if (flow == Flow.Break) break;
                    if (flow == Flow.Return) return flow;
                }

                return Flow.Normal;
            case ForStmt forStmt:
                if (forStmt.Init is not null) Exec(forStmt.Init, frame);
                while (forStmt.Condition is null || AsBool(Eval(forStmt.Condition, frame)))
                {
                    var flow = Exec(forStmt.Body, frame);
                    if (flow == Flow.Break) break;
                    if (flow == Flow.Return) return flow;

                    if (forStmt.Step is not null) Eval(forStmt.Step, frame);
                }

                return Flow.Normal;
            case ReturnStmt ret:
                frame.ReturnValue = ret.Value is null ? null : Eval(ret.Value, frame);
                return Flow.Return;
            case BreakStmt:
                return Flow.Break;
            case ContinueStmt:
                return Flow.Continue;
            default:
                throw new InvalidOperationException($"Unhandled statement '{stmt.GetType().Name}'.");
        }
    }

    private static bool AsBool(object? value) => (bool)value!;

    private object? Eval(Expr expr, Frame frame)
    {
        switch (expr)
        {
            case LiteralExpr literal:
                return EvalLiteral(literal);
            case VariableExpr var:
                return EvalVariable(var, frame);
            case ThisExpr:
                return frame.This;
            case UnaryExpr unary:
                return EvalUnary(unary, frame);
            case BinaryExpr bin:
                return Binary(bin.Op, Eval(bin.Left, frame), Eval(bin.Right, frame), bin.Span);
            case LogicalExpr logical:
            {
                var left = AsBool(Eval(logical.Left, frame));
                if (logical.Op == LogicalOp.And ? !left : left) return left;
                return AsBool(Eval(logical.Right, frame));
            }
            case AssignExpr assign:
                return EvalAssign(assign, frame);
            case PostfixExpr postfix:
                return EvalPostfix(postfix, frame);
            case GetExpr get:
                return EvalMember(get, frame);
            case CallExpr call:
                return EvalCall(call, frame);
            case NewExpr n:
            {
                var ctor = (ConstructorSymbol)_model.SymbolOf(n)!;
                return Construct(ctor, EvalArgs(n.Arguments, frame), n.Span);
            }
            case CastExpr cast:
                return EvalCast(cast, frame);
            default:
                throw new InvalidOperationException($"Unhandled expression '{expr.GetType().Name}'.");
        }
    }

    private object?[] EvalArgs(IReadOnlyList<Expr> args, Frame frame)
    {
        var values = new object?[args.Count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Eval(args[i], frame);
        }

        return values;
    }

    private static object? EvalLiteral(LiteralExpr literal)
    {
        switch (literal.Kind)
        {
            case LiteralKind.Int:
            {
                // The AST holds int literals as long. `int` is 32-bit for now.
                var wide = (long)literal.Value!;
                if (wide > int.MaxValue || wide < int.MinValue)
                    throw new RuntimeError(RuntimeDiagnosticCodes.IntegerOverflow, literal.Span,
                        "Integer literal does not fit in 'int'.");
                return (int)wide;
            }
            case LiteralKind.Float:
                return (double)literal.Value!;
            case LiteralKind.String:
                return (string)literal.Value!;
            case LiteralKind.Bool:
                return (bool)literal.Value!;
            default:
                return null;
        }
    }

    private object? EvalVariable(VariableExpr variable, Frame frame)
    {
        var symbol = _model.SymbolOf(variable);
        if (symbol is LocalSymbol or ParameterSymbol)
            return frame.Locals[(TypedSymbol)symbol];
        var member = (DataMemberSymbol)symbol!;
        return LoadMember(member, member.IsStatic ? null : RequireThis(frame, variable.Span), variable.Span);
    }

    private static ObjectInstance RequireThis(Frame frame, Span span) => frame.This ??
                                                                         throw new RuntimeError(
                                                                             RuntimeDiagnosticCodes
                                                                                 .InstanceMemberInStaticContext, span,
                                                                             "An instance member was used from a static context.");

    private object? EvalUnary(UnaryExpr unary, Frame frame)
    {
        var operand = Eval(unary.Operand, frame);
        if (unary.Op == UnaryOp.Not) return !AsBool(operand);
        if (operand is int number)
        {
            if (number == int.MinValue)
                throw new RuntimeError(RuntimeDiagnosticCodes.IntegerOverflow, unary.Span, "Integer overflow.");
            return -number;
        }

        return -(double)operand!;
    }

    private static object? Binary(BinaryOp op, object? left, object? right, Span span)
    {
        if (op == BinaryOp.Equal) return AreEqual(left, right);
        if (op == BinaryOp.NotEqual) return !AreEqual(left, right);
        if (op == BinaryOp.Add && (left is string || right is string))
            return ((string?)left ?? "") + ((string?)right ?? "");

        switch (left)
        {
            case int a when right is int b:
                return IntOp(op, a, b, span);
            case double x when right is double d:
                return FloatOp(op, x, d);
            case string s when right is string t:
                return s + t;
        }

        if (left is null || right is null)
            throw new RuntimeError(RuntimeDiagnosticCodes.NullReference, span, "An operand was null.");
        throw new InvalidOperationException($"Unsupported operands for '{op}'.");
    }

    private static bool AreEqual(object? left, object? right)
    {
        if (left is double x && right is double y) return x == y;
        return Equals(left, right);
    }

    private static object IntOp(BinaryOp op, int a, int b, Span span)
    {
        try
        {
            checked
            {
                switch (op)
                {
                    case BinaryOp.Add: return a + b;
                    case BinaryOp.Subtract: return a - b;
                    case BinaryOp.Multiply: return a * b;
                    case BinaryOp.Divide:
                        if (b == 0) throw DivisionByZero(span);
                        return a / b;
                    case BinaryOp.Modulo:
                        if (b == 0) throw DivisionByZero(span);
                        return a % b;
                    case BinaryOp.Less:
                        return a < b;
                    case BinaryOp.LessEqual: return a <= b;
                    case BinaryOp.Greater: return a > b;
                    case BinaryOp.GreaterEqual: return a >= b;
                }
            }
        }
        catch (OverflowException)
        {
            throw new RuntimeError(RuntimeDiagnosticCodes.IntegerOverflow, span, "Integer overflow.");
        }
        
        throw new InvalidOperationException($"Unsupported int operator '{op}'.");
    }

    private static object FloatOp(BinaryOp op, double a, double b)
    {
        return op switch
        {
            BinaryOp.Add => a + b,
            BinaryOp.Subtract => a - b,
            BinaryOp.Multiply => a * b,
            BinaryOp.Divide => a / b,
            BinaryOp.Modulo => a % b,
            BinaryOp.Less => a < b,
            BinaryOp.LessEqual => a <= b,
            BinaryOp.Greater => a > b,
            BinaryOp.GreaterEqual => a >= b,
            _ => throw new InvalidOperationException($"Unsupported float operator '{op}'.")
        };
    }
    
    private static RuntimeError DivisionByZero(Span span) => new(RuntimeDiagnosticCodes.DivisionByZero, span, "Division by zero.");

    private (TypedSymbol Symbol, ObjectInstance? Instance) ResolveTarget(Expr target, Frame frame)
    {
        switch (target)
        {
            case VariableExpr variable:
                var symbol = (TypedSymbol)_model.SymbolOf(variable)!;
                var needsThis = symbol is DataMemberSymbol { IsStatic: false };
                return (symbol, needsThis ? RequireThis(frame, variable.Span) : null);
            case GetExpr get:
                var member = (DataMemberSymbol)_model.SymbolOf(get)!;
                if (member.IsStatic) return (member, null);
                if (Eval(get.Object, frame) is not ObjectInstance instance)
                    throw new RuntimeError(RuntimeDiagnosticCodes.NullReference, get.Span,
                        $"Cannot access '{get.Name}' on null.");
                return (member, instance);
        }

        throw new InvalidOperationException("Unresolved assignment target.");
    }

    private object? Load(TypedSymbol symbol, ObjectInstance? instance, Frame frame, Span span) =>
        symbol is DataMemberSymbol member ? LoadMember(member, instance, span) : frame.Locals[symbol];

    private void Store(TypedSymbol symbol, ObjectInstance? instance, object? value, Frame frame, Span span)
    {
        if (symbol is DataMemberSymbol member)
            StoreMember(member, instance, value, span);
        else
            frame.Locals[symbol] = value;
    }

    private object? EvalAssign(AssignExpr assign, Frame frame)
    {
        var (symbol, instance) = ResolveTarget(assign.Target, frame);

        object? value;
        if (assign.Op is null)
        {
            value = Eval(assign.Value, frame);
        }
        else
        {
            var current = Load(symbol, instance, frame, assign.Span);
            value = Binary(assign.Op.Value, current, Eval(assign.Value, frame), assign.Span);
        }
        
        Store(symbol, instance, value, frame, assign.Span);
        return value;
    }

    private object? EvalPostfix(PostfixExpr postfix, Frame frame)
    {
        var (symbol, instance) = ResolveTarget(postfix.Target, frame);
        var old = Load(symbol, instance, frame, postfix.Span);
        var one = (old is int) ? (object)1 : 1.0;
        var op = postfix.Op == IncDecOp.Increment ? BinaryOp.Add : BinaryOp.Subtract;
        Store(symbol, instance, Binary(op, old, one, postfix.Span), frame, postfix.Span);
        return old;
    }

    private object? EvalMember(GetExpr get, Frame frame)
    {
        var member = (DataMemberSymbol)_model.SymbolOf(get)!;
        if (member.IsStatic) return LoadMember(member, null, get.Span);

        var target = Eval(get.Object, frame);
        if (target is null)
        {
            if (get.IsOptional) return null;
            throw new RuntimeError(RuntimeDiagnosticCodes.NullReference, get.Span,
                $"Cannot access '{get.Name}' on null.");
        }

        return LoadMember(member, (ObjectInstance)target, get.Span);
    }

    private object? LoadMember(DataMemberSymbol member, ObjectInstance? instance, Span span)
    {
        if (member is PropertySymbol property && _properties.TryGetValue(property, out var decl))
        {
            var getter = decl.Accessors.FirstOrDefault(a => a is { Kind: AccessorKind.Get, Body: not null });
            if (getter is not null)
                return RunBody(getter.Body!, [], [], instance,
                    property.Type, property.Name, span);
        }

        return member.IsStatic ? _statics[member] : (instance ?? throw StaticContext(span)).Members[member];
    }

    private void StoreMember(DataMemberSymbol member, ObjectInstance? instance, object? value, Span span)
    {
        if (member is PropertySymbol property && _properties.TryGetValue(property, out var decl))
        {
            var setter = decl.Accessors.FirstOrDefault(a => a is { Kind: AccessorKind.Set, Body: not null });
            if (setter is not null)
            {
                var valueParameter = (ParameterSymbol)_model.SymbolOf(setter)!;
                RunBody(setter.Body!, [valueParameter], [value], instance, VTypes.Void, property.Name,
                    span);
                return;
            }
        }

        if (member.IsStatic)
            _statics[member] = value;
        else
            (instance ?? throw StaticContext(span)).Members[member] = value;
    }

    private static RuntimeError StaticContext(Span span) => new(RuntimeDiagnosticCodes.InstanceMemberInStaticContext,
        span, "An instance member was used from a static context");

    private object? EvalCall(CallExpr call, Frame frame)
    {
        var method = (MethodSymbol)_model.SymbolOf(call)!;
        object? self = null;

        switch (call.Callee)
        {
            case VariableExpr:
                if (!method.IsStatic) self = RequireThis(frame, call.Span);
                break;
            case GetExpr get when !method.IsStatic:
                var receiver = Eval(get.Object, frame);
                if (receiver is null)
                {
                    if (get.IsOptional) return null;
                    throw new RuntimeError(RuntimeDiagnosticCodes.NullReference, call.Span,
                        $"Cannot call '{get.Name}' on null.");
                }

                self = receiver;
                break;
        }

        return InvokeMethod(method, self, EvalArgs(call.Arguments, frame), call.Span);
    }

    private object? EvalCast(CastExpr cast, Frame frame)
    {
        var value = Eval(cast.Operand, frame);
        return cast.Target.Name switch
        {
            "float" => value is int whole ? (double)whole : value,
            "int" => value is double fraction ? ToInt(fraction, cast.Span) : value,
            "string" => Stringify(value),
            _ => value
        };
    }

    private static object ToInt(double value, Span span)
    {
        if (double.IsNaN(value) || value >= 2147483648.0 || value <= -2147483649.0)
            throw new RuntimeError(RuntimeDiagnosticCodes.ConversionOutOfRange, span,
                $"Cannot convert {FormatFloat(value)} to 'int'.");
        return (int)value;
    }

    private static string Stringify(object? value) => value switch
    {
        int number => number.ToString(CultureInfo.InvariantCulture),
        double number => FormatFloat(number),
        bool flag => flag ? "true" : "false",
        string text => text,
        ObjectInstance instance => instance.Class.FullName,
        _ => ""
    };

    private static string FormatFloat(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsPositiveInfinity(value)) return "Infinity";
        if (double.IsNegativeInfinity(value)) return "-Infinity";
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        return text.Contains('.') || text.Contains('E') ? text : text + ".0";
    }

    private static string TypeNameOf(object value) => value switch
    {
        int => "int",
        double => "float",
        bool => "bool",
        string => "string",
        ObjectInstance instance => instance.Class.FullName,
        _ => throw new InvalidOperationException($"Unknown runtime type '{value.GetType().Name}'.")
    };
}