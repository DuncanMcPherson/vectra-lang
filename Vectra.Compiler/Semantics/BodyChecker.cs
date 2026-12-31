using Vectra.Compiler.Ast;

namespace Vectra.Compiler.Semantics;

/// <summary>
/// Pass 3: resolves names and type-checks one method, constructor, accessor or field initializer.
/// Records the type of every expression and the symbol every reference resolved to in the <see cref="SemanticModel"/>.
/// </summary>
internal sealed class BodyChecker
{
    private readonly SemanticModel _model;
    private readonly DiagnosticBag _diag;
    private readonly TypeResolver _types;
    private readonly ClassSymbol _class;
    private readonly UnitContext _ctx;
    private readonly bool _inConstructor;
    private readonly bool _isStatic;
    private int _loopDepth;

    private readonly List<Dictionary<string, TypedSymbol>> _scopes = new();
    private VType _returnType = VTypes.Void;
    private readonly string _path;

    public BodyChecker(SemanticModel model, DiagnosticBag diag, TypeResolver types, ClassSymbol cls,
        UnitContext ctx, string path, bool inConstructor, bool isStatic)
    {
        _model = model;
        _diag = diag;
        _types = types;
        _class = cls;
        _ctx = ctx;
        _inConstructor = inConstructor;
        _isStatic = isStatic;
        _path = path;
    }

    // ---------- Entry points ----------

    public void CheckInitializer(Expr initializer, VType target)
    {
        var type = CheckExpr(initializer);
        RequireAssignable(type, target, initializer.Span);
    }

    public void CheckCallable(IReadOnlyList<ParameterSymbol> parameters, BlockStmt body, VType returnType)
    {
        _returnType = returnType;
        PushScope();
        foreach (var parameter in parameters)
            _scopes[^1][parameter.Name] = parameter;

        // The body shares the parameters' scope, so a local cannot redeclare a parameter.
        foreach (var statement in body.Statements)
            CheckStmt(statement);
        
        if (!ReferenceEquals(returnType, VTypes.Void) && body.Statements.All(CanComplete))
            _diag.Error(SemanticDiagnosticCodes.MissingReturn, body.Span, "Not all code paths return a value", _path);

        PopScope();
    }

    // ---------- Scopes ----------

    private void PushScope() => _scopes.Add(new Dictionary<string, TypedSymbol>());
    private void PopScope() => _scopes.RemoveAt(_scopes.Count - 1);

    private TypedSymbol? FindLocal(string name)
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
        {
            if (_scopes[i].TryGetValue(name, out var symbol)) return symbol;
        }

        return null;
    }

    // As in C#, a local may not reuse the name of another local or parameter that is still in scope.
    private void DeclareLocal(string name, VType type, Node declaration)
    {
        if (FindLocal(name) is not null)
        {
            _diag.Error(SemanticDiagnosticCodes.DuplicateLocal, declaration.Span,
                $"A local or parameter named '{name}' is already in scope.", _path);
            return;
        }

        var symbol = new LocalSymbol(name, type);
        _scopes[^1][name] = symbol;
        _model.SetSymbol(declaration, symbol);
    }

    private static DataMemberSymbol? FindData(ClassSymbol cls, string name) =>
        cls.DataMembers.GetValueOrDefault(name);

    // ---------- Statements ----------

    private void CheckStmt(Stmt statement)
    {
        switch (statement)
        {
            case VarDeclStmt decl:
                CheckVarDecl(decl);
                break;
            case ExprStmt expr:
                CheckExpr(expr.Expression);
                break;
            case BlockStmt block:
                PushScope();
                foreach (var inner in block.Statements)
                    CheckStmt(inner);
                PopScope();
                break;
            case IfStmt ifStmt:
                RequireBool(ifStmt.Condition);
                CheckEmbedded(ifStmt.Then);
                if (ifStmt.Else is not null) CheckEmbedded(ifStmt.Else);
                break;
            case WhileStmt whileStmt:
                RequireBool(whileStmt.Condition);
                CheckLoopBody(whileStmt.Body);
                break;
            case ForStmt forStmt:
                PushScope();
                if (forStmt.Init is not null) CheckStmt(forStmt.Init);
                if (forStmt.Condition is not null) RequireBool(forStmt.Condition);
                if (forStmt.Step is not null) CheckExpr(forStmt.Step);
                CheckLoopBody(forStmt.Body);
                PopScope();
                break;
            case ReturnStmt ret:
                CheckReturn(ret);
                break;
            case BreakStmt or ContinueStmt when _loopDepth == 0:
                _diag.Error(SemanticDiagnosticCodes.OutsideLoop, statement.Span,
                    $"'{(statement is BreakStmt ? "break" : "continue")}' can only be used inside a loop.", _path);
                break;
        }
    }

    private void CheckLoopBody(Stmt body)
    {
        _loopDepth++;
        CheckEmbedded(body);
        _loopDepth--;
    }

    // The body of an if/while/for gets its own scope even without braces.
    private void CheckEmbedded(Stmt statement)
    {
        PushScope();
        CheckStmt(statement);
        PopScope();
    }

    private void CheckVarDecl(VarDeclStmt decl)
    {
        VType type;
        if (decl.Type is null)
        {
            // `let x = e;` infers from the initializer, which is checked before x enters scope.
            type = decl.Initializer is null ? VTypes.Error : CheckExpr(decl.Initializer);
            if (ReferenceEquals(type, VTypes.Void) || type is NullType)
            {
                _diag.Error(SemanticDiagnosticCodes.CannotInfer, decl.Span,
                    $"Cannot infer the type of '{decl.Name}' from {(type is NullType ? "'null'" : "an expression with no value")}.", _path);
                type = VTypes.Error;
            }
        }
        else
        {
            type = _types.Resolve(decl.Type, _ctx, _path);
            if (decl.Initializer is not null)
                RequireAssignable(CheckExpr(decl.Initializer), type, decl.Initializer.Span);
        }

        DeclareLocal(decl.Name, type, decl);
    }

    private void CheckReturn(ReturnStmt ret)
    {
        var expectsValue = !ReferenceEquals(_returnType, VTypes.Void);

        if (ret.Value is null)
        {
            if (expectsValue && _returnType is not ErrorType)
                _diag.Error(SemanticDiagnosticCodes.InvalidReturn, ret.Span,
                    $"A value of type '{_returnType}' must be returned.", _path);
            return;
        }

        var type = CheckExpr(ret.Value);
        if (!expectsValue)
            _diag.Error(SemanticDiagnosticCodes.InvalidReturn, ret.Span, "A void method cannot return a value.", _path);
        else
            RequireAssignable(type, _returnType, ret.Value.Span);
    }

    private void RequireBool(Expr condition)
    {
        var type = CheckExpr(condition);
        if (type is not ErrorType && !ReferenceEquals(type, VTypes.Bool))
            _diag.Error(SemanticDiagnosticCodes.ConditionNotBool, condition.Span,
                $"Condition must be a 'bool', not '{type}'.", _path);
    }

    private void RequireAssignable(VType from, VType to, Span span)
    {
        if (VTypes.IsAssignable(from, to)) return;

        var hint = VTypes.IsNumeric(from) && VTypes.IsNumeric(to) ? $" Use 'as {to}' to convert explicitly." : "";
        _diag.Error(SemanticDiagnosticCodes.TypeMismatch, span, $"Cannot convert '{from}' to '{to}'.{hint}", _path);
    }

    // ---------- Expressions ----------

    private VType CheckExpr(Expr expr)
    {
        var type = Compute(expr);
        _model.SetType(expr, type);
        return type;
    }

    private VType Compute(Expr expr)
    {
        switch (expr)
        {
            case LiteralExpr literal:
                if (literal is { Kind: LiteralKind.Int, Value: long and (> int.MaxValue or < int.MinValue)})
                    _diag.Error(DiagnosticCodes.LiteralOutOfRange, literal.Span, "Integer literal is out of range for 'int'", _path);
                return literal.Kind switch
                {
                    LiteralKind.Int => VTypes.Int,
                    LiteralKind.Float => VTypes.Float,
                    LiteralKind.String => VTypes.String,
                    LiteralKind.Bool => VTypes.Bool,
                    _ => VTypes.Null
                };
            case VariableExpr variable:
                return CheckVariable(variable, read: true, write: false);
            case ThisExpr:
                if (!_isStatic) return _class.Type;
                _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, expr.Span,
                    "'this' cannot be used in a static context.", _path);
                return VTypes.Error;
            case UnaryExpr unary:
                return CheckUnary(unary);
            case BinaryExpr binary:
                return CheckBinary(binary);
            case LogicalExpr logical:
                return CheckLogical(logical);
            case AssignExpr assign:
                return CheckAssign(assign);
            case PostfixExpr postfix:
                return CheckPostfix(postfix);
            case GetExpr get:
                return CheckMember(get, read: true, write: false);
            case CallExpr call:
                return CheckCall(call);
            case NewExpr newExpr:
                return CheckNew(newExpr);
            case CastExpr cast:
                return CheckCast(cast);
            default:
                return VTypes.Error;
        }
    }

    private VType CheckUnary(UnaryExpr unary)
    {
        var operand = CheckExpr(unary.Operand);
        if (operand is ErrorType) return VTypes.Error;

        switch (unary.Op)
        {
            case UnaryOp.Negate when VTypes.IsNumeric(operand):
                return operand;
            case UnaryOp.Not when ReferenceEquals(operand, VTypes.Bool):
                return VTypes.Bool;
        }

        var op = unary.Op == UnaryOp.Negate ? "-" : "!";
        _diag.Error(SemanticDiagnosticCodes.InvalidOperands, unary.Span,
            $"Operator '{op}' cannot be applied to '{operand}'.", _path);
        return VTypes.Error;
    }

    private VType CheckBinary(BinaryExpr binary)
    {
        var left = CheckExpr(binary.Left);
        var right = CheckExpr(binary.Right);
        var yieldsBool = binary.Op is BinaryOp.Less or BinaryOp.LessEqual or BinaryOp.Greater
            or BinaryOp.GreaterEqual or BinaryOp.Equal or BinaryOp.NotEqual;

        if (left is ErrorType || right is ErrorType) return yieldsBool ? VTypes.Bool : VTypes.Error;

        var result = BinaryResultType(binary.Op, left, right);
        if (result is null)
        {
            ReportInvalidOperands(binary.Span, binary.Op, left, right);
            return yieldsBool ? VTypes.Bool : VTypes.Error;
        }

        return result;
    }

    private void ReportInvalidOperands(Span span, BinaryOp op, VType left, VType right)
    {
        var hint = VTypes.IsNumeric(left) && VTypes.IsNumeric(right) ? " Use 'as' to convert one side." : "";
        _diag.Error(SemanticDiagnosticCodes.InvalidOperands, span,
            $"Operator '{OperatorText(op)}' cannot be applied to '{left}' and '{right}'.{hint}", _path);
    }

    /// <summary>The result type of `left op right`, or null when the operands are not allowed.</summary>
    private static VType? BinaryResultType(BinaryOp op, VType left, VType right)
    {
        switch (op)
        {
            case BinaryOp.Add:
                if (VTypes.IsNumeric(left) && ReferenceEquals(left, right)) return left;
                if (ReferenceEquals(left, VTypes.String) && ReferenceEquals(right, VTypes.String)) return VTypes.String;
                return null;

            case BinaryOp.Subtract:
            case BinaryOp.Multiply:
            case BinaryOp.Divide:
            case BinaryOp.Modulo:
                return VTypes.IsNumeric(left) && ReferenceEquals(left, right) ? left : null;

            case BinaryOp.Less:
            case BinaryOp.LessEqual:
            case BinaryOp.Greater:
            case BinaryOp.GreaterEqual:
                return VTypes.IsNumeric(left) && ReferenceEquals(left, right) ? VTypes.Bool : null;

            case BinaryOp.Equal:
            case BinaryOp.NotEqual:
                if (ReferenceEquals(left, VTypes.Void) || ReferenceEquals(right, VTypes.Void)) return null;
                return VTypes.IsAssignable(left, right) || VTypes.IsAssignable(right, left) ? VTypes.Bool : null;

            default:
                return null;
        }
    }

    private static string OperatorText(BinaryOp op) => op switch
    {
        BinaryOp.Add => "+",
        BinaryOp.Subtract => "-",
        BinaryOp.Multiply => "*",
        BinaryOp.Divide => "/",
        BinaryOp.Modulo => "%",
        BinaryOp.Less => "<",
        BinaryOp.LessEqual => "<=",
        BinaryOp.Greater => ">",
        BinaryOp.GreaterEqual => ">=",
        BinaryOp.Equal => "==",
        BinaryOp.NotEqual => "!=",
        _ => op.ToString()
    };

    private VType CheckLogical(LogicalExpr logical)
    {
        var left = CheckExpr(logical.Left);
        var right = CheckExpr(logical.Right);
        if (left is ErrorType || right is ErrorType) return VTypes.Bool;

        if (!ReferenceEquals(left, VTypes.Bool) || !ReferenceEquals(right, VTypes.Bool))
            _diag.Error(SemanticDiagnosticCodes.InvalidOperands, logical.Span,
                $"Operator '{(logical.Op == LogicalOp.And ? "&&" : "||")}' cannot be applied to '{left}' and '{right}'.", _path);
        return VTypes.Bool;
    }

    private VType CheckAssign(AssignExpr assign)
    {
        // Plain `=` only writes the target. Compound assignment reads it too.
        var target = CheckTarget(assign.Target, read: assign.Op is not null);
        var value = CheckExpr(assign.Value);
        if (target is ErrorType) return VTypes.Error;

        if (assign.Op is null)
        {
            RequireAssignable(value, target, assign.Value.Span);
            return target;
        }

        if (value is ErrorType) return target;

        var result = BinaryResultType(assign.Op.Value, target, value);
        if (result is null || !ReferenceEquals(result, target))
            ReportInvalidOperands(assign.Span, assign.Op.Value, target, value);
        return target;
    }

    private VType CheckPostfix(PostfixExpr postfix)
    {
        var target = CheckTarget(postfix.Target, read: true);
        if (target is ErrorType) return VTypes.Error;

        if (!VTypes.IsNumeric(target))
        {
            _diag.Error(SemanticDiagnosticCodes.InvalidOperands, postfix.Span,
                $"Operator '{(postfix.Op == IncDecOp.Increment ? "++" : "--")}' cannot be applied to '{target}'.", _path);
            return VTypes.Error;
        }

        return target;
    }

    // The target of an assignment or ++/--. Only variables and member accesses can be assigned to.
    // (The AST builder already reports other targets as VEC1003.)
    private VType CheckTarget(Expr target, bool read)
    {
        VType type;
        switch (target)
        {
            case VariableExpr variable:
                type = CheckVariable(variable, read, write: true);
                break;
            case GetExpr get:
                type = CheckMember(get, read, write: true);
                break;
            default:
                CheckExpr(target);
                return VTypes.Error;
        }

        _model.SetType(target, type);
        return type;
    }

    private VType CheckCast(CastExpr cast)
    {
        var operand = CheckExpr(cast.Operand);
        var target = _types.Resolve(cast.Target, _ctx, _path);
        if (operand is ErrorType || target is ErrorType) return target;

        // int <-> float, plus int/float/bool `as string` so numbers can be printed until a real formatting story exists.
        var allowed = ReferenceEquals(operand, target)
                      || (VTypes.IsNumeric(operand) && VTypes.IsNumeric(target))
                      || (ReferenceEquals(target, VTypes.String)
                          && (VTypes.IsNumeric(operand) || ReferenceEquals(operand, VTypes.Bool)));
        if (!allowed)
            _diag.Error(SemanticDiagnosticCodes.InvalidCast, cast.Span,
                $"Cannot convert '{operand}' to '{target}' with 'as'.", _path);
        return target;
    }

    // ---------- Names and members ----------

    private VType CheckVariable(VariableExpr variable, bool read, bool write)
    {
        var local = FindLocal(variable.Name);
        if (local is not null)
        {
            _model.SetSymbol(variable, local);
            return local.Type;
        }

        var data = FindData(_class, variable.Name);
        if (data is not null)
        {
            if (_isStatic && !data.IsStatic)
                _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, variable.Span,
                    $"Cannot use instance member '{variable.Name}' from a static context.", _path);
            _model.SetSymbol(variable, data);
            CheckDataAccess(data, variable.Span, read, write, viaThis: true);
            return data.Type;
        }

        if (_class.Methods.Any(m => m.Name == variable.Name))
        {
            _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, variable.Span,
                $"Method '{variable.Name}' cannot be used as a value. Call it with '()'.", _path);
            return VTypes.Error;
        }

        if (TypeResolver.FindClasses(variable.Name, _ctx).Count > 0)
        {
            _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, variable.Span,
                $"'{variable.Name}' is a type and cannot be used as a value.", _path);
            return VTypes.Error;
        }

        _diag.Error(SemanticDiagnosticCodes.UnknownName, variable.Span,
            $"The name '{variable.Name}' does not exist in this scope.", _path);
        return VTypes.Error;
    }

    // `Name` is a type reference when no local, parameter or member of this class shadows it.
    // Returns true with a null class if the name is an ambiguous type (already reported).
    private bool IsTypeName(VariableExpr variable, out ClassSymbol? cls)
    {
        cls = null;
        if (FindLocal(variable.Name) is not null || FindData(_class, variable.Name) is not null) return false;
        if (_class.Methods.Any(m => m.Name == variable.Name)) return false;

        var found = TypeResolver.FindClasses(variable.Name, _ctx);
        if (found.Count == 0) return false;

        if (found.Count > 1)
            _diag.Error(SemanticDiagnosticCodes.AmbiguousType, variable.Span,
                TypeResolver.AmbiguityMessage(variable.Name, found), _path);
        else
            cls = found[0];
        return true;
    }

    private void CheckDataAccess(DataMemberSymbol data, Span span, bool read, bool write, bool viaThis)
    {
        switch (data)
        {
            case PropertySymbol property:
                if (read && !property.CanRead)
                    _diag.Error(SemanticDiagnosticCodes.MissingAccessor, span,
                        $"Property '{property.Name}' has no 'get' accessor.", _path);
                if (write && !property.CanWrite)
                    _diag.Error(SemanticDiagnosticCodes.MissingAccessor, span,
                        $"Property '{property.Name}' has no 'set' accessor.", _path);
                break;

            // A readonly field may only be assigned through `this` inside its own class's constructor.
            case FieldSymbol { IsReadonly: true } field when write && !(viaThis && _inConstructor && field.Owner == _class):
                _diag.Error(SemanticDiagnosticCodes.ReadonlyAssignment, span,
                    $"Readonly field '{field.Name}' can only be assigned in its class's constructor.", _path);
                break;
        }
    }

    private VType CheckMember(GetExpr get, bool read, bool write)
    {
        // `TypeName.member` is a static access.
        if (get.Object is VariableExpr typeRef && IsTypeName(typeRef, out var staticClass))
        {
            if (staticClass is null) return VTypes.Error;

            var staticData = FindData(staticClass, get.Name);
            if (staticData is null)
            {
                ReportUnknownMember(get, staticClass.Name);
                return VTypes.Error;
            }

            if (!staticData.IsStatic)
            {
                _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, get.Span,
                    $"'{staticClass.Name}.{get.Name}' is an instance member and needs an object, not a type name.", _path);
                return VTypes.Error;
            }

            _model.SetSymbol(get, staticData);
            CheckDataAccess(staticData, get.Span, read, write, viaThis: false);
            return staticData.Type;
        }

        var objectType = CheckExpr(get.Object);
        if (objectType is ErrorType) return VTypes.Error;

        if (objectType is not ClassType classType)
        {
            _diag.Error(SemanticDiagnosticCodes.UnknownMember, get.Span,
                $"Type '{objectType}' has no members.", _path);
            return VTypes.Error;
        }

        var data = FindData(classType.Symbol, get.Name);
        if (data is null)
        {
            if (classType.Symbol.Methods.Any(m => m.Name == get.Name))
                _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, get.Span,
                    $"Method '{get.Name}' cannot be used as a value. Call it with '()'.", _path);
            else
                ReportUnknownMember(get, classType.Symbol.Name);
            return VTypes.Error;
        }

        _model.SetSymbol(get, data);
        CheckDataAccess(data, get.Span, read, write, viaThis: get.Object is ThisExpr);
        return data.Type;
    }

    private void ReportUnknownMember(GetExpr get, string typeName) =>
        _diag.Error(SemanticDiagnosticCodes.UnknownMember, get.Span,
            $"Type '{typeName}' has no member named '{get.Name}'.", _path);

    // ---------- Calls and construction ----------

    private VType CheckCall(CallExpr call)
    {
        var args = call.Arguments.Select(a => CheckExpr(a)).ToList();

        List<MethodSymbol> candidates;
        string display;

        switch (call.Callee)
        {
            case VariableExpr variable:
                if (FindLocal(variable.Name) is not null || FindData(_class, variable.Name) is not null)
                {
                    _diag.Error(SemanticDiagnosticCodes.NotCallable, call.Span,
                        $"'{variable.Name}' is not a method and cannot be called.", _path);
                    return VTypes.Error;
                }

                candidates = _class.Methods.Where(m => m.Name == variable.Name).ToList();
                display = variable.Name;
                if (candidates.Count == 0)
                {
                    _diag.Error(SemanticDiagnosticCodes.UnknownName, variable.Span,
                        $"The method '{variable.Name}' does not exist in '{_class.Name}'.", _path);
                    return VTypes.Error;
                }

                break;

            case GetExpr get when get.Object is VariableExpr typeRef && IsTypeName(typeRef, out var staticClass):
            {
                if (staticClass is null) return VTypes.Error;

                var named = staticClass.Methods.Where(m => m.Name == get.Name).ToList();
                if (named.Count == 0)
                {
                    ReportUnknownMember(get, staticClass.Name);
                    return VTypes.Error;
                }

                candidates = named.Where(m => m.IsStatic).ToList();
                if (candidates.Count == 0)
                {
                    _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, get.Span,
                        $"'{staticClass.Name}.{get.Name}' is an instance method and needs an object, not a type name.", _path);
                    return VTypes.Error;
                }

                display = $"{staticClass.Name}.{get.Name}";
                break;
            }

            case GetExpr get:
            {
                var objectType = CheckExpr(get.Object);
                if (objectType is ErrorType) return VTypes.Error;
                var objectMethods = _model.Table.ObjectClass.Methods;
                candidates = objectType switch
                {
                    ClassType { Symbol.IsObject: true } => objectMethods,
                    ClassType c => [..c.Symbol.Methods.Concat(objectMethods)],
                    PrimitiveType when objectType != VTypes.Void => objectMethods,
                    _ => throw new ArgumentOutOfRangeException(nameof(objectType), objectType, null)
                };
                candidates = candidates.Where(m => m.Name == get.Name).ToList();
                if (candidates.Count == 0)
                {
                    ReportUnknownMember(get, objectType.Name);
                    return VTypes.Error;
                }

                display = $"{objectType.Name}.{get.Name}";
                break;
            }

            default:
                _diag.Error(SemanticDiagnosticCodes.NotCallable, call.Span, "This expression cannot be called.", _path);
                return VTypes.Error;
        }

        var chosen = PickOverload(candidates, args, call.Span, display);
        if (chosen is null) return VTypes.Error;
        if (_isStatic && call.Callee is VariableExpr && !chosen.IsStatic)
            _diag.Error(SemanticDiagnosticCodes.InvalidMemberAccess, call.Span,
                $"Cannot use instance method '{display}' from a static context.", _path);

        _model.SetSymbol(call, chosen);
        return chosen.ReturnType;
    }

    private VType CheckNew(NewExpr newExpr)
    {
        var args = newExpr.Arguments.Select(CheckExpr).ToList();
        var type = _types.Resolve(newExpr.Type, _ctx, _path);
        if (type is ErrorType) return VTypes.Error;

        if (type is not ClassType classType || classType.Symbol.Constructors.Count == 0)
        {
            _diag.Error(SemanticDiagnosticCodes.NotInstantiable, newExpr.Span,
                $"Type '{type}' cannot be instantiated with 'new'.", _path);
            return VTypes.Error;
        }

        var chosen = PickOverload(classType.Symbol.Constructors, args, newExpr.Span, classType.Symbol.Name);
        if (chosen is not null) _model.SetSymbol(newExpr, chosen);
        return type;
    }

    // Exact applicability only: argument types must be assignable to the parameter types (no int <-> float).
    // If several overloads apply, an exact match wins; otherwise the call is ambiguous.
    private T? PickOverload<T>(IReadOnlyList<T> candidates, IReadOnlyList<VType> args, Span span, string display)
        where T : class, ICallableSymbol
    {
        var sameArity = candidates.Where(c => c.Parameters.Count == args.Count).ToList();

        // Argument errors were already reported; don't pile an overload error on top.
        if (args.Any(a => a is ErrorType))
            return sameArity.Count == 1 ? sameArity[0] : null;

        var applicable = sameArity
            .Where(c => c.Parameters.Zip(args).All(p => VTypes.IsAssignable(p.Second, p.First.Type)))
            .ToList();

        if (applicable.Count == 1) return applicable[0];

        if (applicable.Count > 1)
        {
            var exact = applicable
                .Where(c => c.Parameters.Zip(args).All(p => ReferenceEquals(p.First.Type, p.Second)))
                .ToList();
            if (exact.Count == 1) return exact[0];

            _diag.Error(SemanticDiagnosticCodes.AmbiguousCall, span,
                $"The call to '{display}' is ambiguous between {applicable.Count} overloads.", _path);
            return null;
        }

        _diag.Error(SemanticDiagnosticCodes.NoMatchingOverload, span,
            $"No overload of '{display}' accepts ({string.Join(", ", args)}).", _path);
        return null;
    }

    private static bool CanComplete(Stmt stmt) => stmt switch
    {
        ReturnStmt or BreakStmt or ContinueStmt => false,
        BlockStmt block => block.Statements.All(CanComplete),
        IfStmt i => i.Else is null || CanComplete(i.Then) || CanComplete(i.Else),
        WhileStmt w => !IsAlwaysTrue(w.Condition) || HasBreak(w.Body),
        ForStmt f => (f.Condition is not null && !IsAlwaysTrue(f.Condition)) || HasBreak(f.Body),
        _ => true
    };

    private static bool IsAlwaysTrue(Expr condition) =>
        condition is LiteralExpr { Kind: LiteralKind.Bool, Value: true };

    private static bool HasBreak(Stmt stmt) => stmt switch
    {
        BreakStmt => true,
        BlockStmt block => block.Statements.Any(HasBreak),
        IfStmt i => HasBreak(i.Then) || (i.Else is not null && HasBreak(i.Else)),
        _ => false
    };
}
