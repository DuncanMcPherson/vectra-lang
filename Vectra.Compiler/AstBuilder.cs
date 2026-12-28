using System.Globalization;
using System.Text;
using Antlr4.Runtime;
using Vectra.Compiler.Ast;

namespace Vectra.Compiler;

/// <summary>
/// Converts a syntactically valid ANTLR parse tree into the Vectra AST.
/// Only run this on a tree from a successful <see cref="TreeCompiler.Compile"/>.
/// Problems that are cheap to see from syntax alone (bad literals, duplicate modifiers,
/// invalid assignment targets) are added to the diagnostics list; everything that needs
/// names or types is left to the resolver.
/// </summary>
public sealed class AstBuilder : VectraParserBaseVisitor<Node>
{
    private readonly List<Diagnostic> _diagnostics;
    private readonly string _path;

    private AstBuilder(List<Diagnostic> diagnostics, string path)
    {
        _diagnostics = diagnostics;
        _path = path;
    }

    public static CompilationUnit Build(VectraParser.ProgramContext tree, List<Diagnostic> diagnostics, string path) =>
        (CompilationUnit)new AstBuilder(diagnostics, path).Visit(tree);

    public override Node VisitProgram(VectraParser.ProgramContext ctx) =>
        new CompilationUnit(
            SpanOf(ctx.Start),
            ctx.enterDecl().Select(e => (EnterDecl)Visit(e)).ToList(),
            (SpaceDecl)Visit(ctx.spaceDecl()), _path);

    public override Node VisitEnterDecl(VectraParser.EnterDeclContext ctx) =>
        new EnterDecl(SpanOf(ctx.Start), (QualifiedName)Visit(ctx.qualifiedName()));

    public override Node VisitSpaceDecl(VectraParser.SpaceDeclContext ctx) =>
        new SpaceDecl(
            SpanOf(ctx.Start),
            (QualifiedName)Visit(ctx.qualifiedName()),
            ctx.typeDecl().Select(t => (TypeDecl)Visit(t)).ToList());

    public override Node VisitQualifiedName(VectraParser.QualifiedNameContext ctx) =>
        new QualifiedName(SpanOf(ctx), ctx.IDENTIFIER().Select(i => i.GetText()).ToList());

    public override Node VisitTypeDecl(VectraParser.TypeDeclContext ctx) => Visit(ctx.classDecl());

    public override Node VisitClassDecl(VectraParser.ClassDeclContext ctx) =>
        new ClassDecl(SpanOf(ctx),
            ModifiersOf(ctx.modifier()),
            ctx.IDENTIFIER().GetText(),
            ctx.member().Select(m => (Member)Visit(m)).ToList());

    public override Node VisitMember(VectraParser.MemberContext ctx)
    {
        var span = SpanOf(ctx);
        var mods = ModifiersOf(ctx.modifier());
        var decl = ctx.memberDecl();

        if (decl.ctorDecl() is { } ctor)
            return new ConstructorDecl(span, mods, ctor.IDENTIFIER().GetText(), ParamsOf(ctor.paramList()),
                BuildBlock(ctor.block()));
        if (decl.methodDecl() is { } method)
            return new MethodDecl(span, mods, ReturnTypeOf(method.returnType()), method.IDENTIFIER().GetText(),
                ParamsOf(method.paramList()), BuildBlock(method.block()));
        if (decl.fieldDecl() is { } field)
            return new FieldDecl(span, mods, TypeOf(field.type()), field.IDENTIFIER().GetText(),
                field.expr() is { } initializer ? BuildExpr(initializer) : null);
        var property = decl.propertyDecl();
        return new PropertyDecl(span, mods, TypeOf(property.type()), property.IDENTIFIER().GetText(),
            property.accessor().Select(BuildAccessor).ToList());
    }

    private Accessor BuildAccessor(VectraParser.AccessorContext ctx) =>
        new(
            SpanOf(ctx),
            ModifiersOf(ctx.modifier()),
            ctx.GET() is not null ? AccessorKind.Get : AccessorKind.Set,
            ctx.block() is { } body ? BuildBlock(body) : null);

    private static IReadOnlyList<Param> ParamsOf(VectraParser.ParamListContext? ctx) =>
        ctx is null
            ? new List<Param>()
            : ctx.param().Select(p => new Param(SpanOf(p), TypeOf(p.type()), p.IDENTIFIER().GetText())).ToList();

    private static TypeRef TypeOf(VectraParser.TypeContext ctx) => new(SpanOf(ctx), ctx.GetText());

    private static TypeRef? ReturnTypeOf(VectraParser.ReturnTypeContext ctx) =>
        ctx.VOID() is not null ? null : TypeOf(ctx.type());

    private Modifiers ModifiersOf(IEnumerable<VectraParser.ModifierContext> modifiers)
    {
        var result = Modifiers.None;
        foreach (var modifier in modifiers)
        {
            var flag = modifier.Start.Type switch
            {
                VectraParser.STATIC => Modifiers.Static,
                VectraParser.PUBLIC => Modifiers.Public,
                VectraParser.PRIVATE => Modifiers.Private,
                VectraParser.PROTECTED => Modifiers.Protected,
                VectraParser.VIRTUAL => Modifiers.Virtual,
                VectraParser.ABSTRACT => Modifiers.Abstract,
                VectraParser.SEALED => Modifiers.Sealed,
                VectraParser.READONLY => Modifiers.Readonly,
                VectraParser.OVERRIDE => Modifiers.Override,
                _ => throw new InvalidOperationException($"Unhandled modifier token '{modifier.GetText()}'."),
            };

            if ((result & flag) != 0)
                Report(DiagnosticCodes.DuplicateModifier, SpanOf(modifier),
                    $"Duplicate modifier '{modifier.GetText()}'.");
            result |= flag;
        }

        return result;
    }

    private BlockStmt BuildBlock(VectraParser.BlockContext ctx)
    {
        return (BlockStmt)Visit(ctx);
    }

    private Stmt BuildStmt(VectraParser.StatementContext ctx) => (Stmt)Visit(ctx);

    public override Node VisitBlock(VectraParser.BlockContext ctx) =>
        new BlockStmt(SpanOf(ctx), ctx.statement().Select(BuildStmt).ToList());

    public override Node VisitVarDeclStmt(VectraParser.VarDeclStmtContext ctx) => Visit(ctx.varDecl());
    public override Node VisitBlockStmt(VectraParser.BlockStmtContext ctx) => Visit(ctx.block());

    public override Node VisitLetDecl(VectraParser.LetDeclContext ctx) =>
        new VarDeclStmt(SpanOf(ctx), null, ctx.IDENTIFIER().GetText(), BuildExpr(ctx.expr()));

    public override Node VisitTypedDecl(VectraParser.TypedDeclContext ctx) =>
        new VarDeclStmt(
            SpanOf(ctx),
            TypeOf(ctx.type()),
            ctx.IDENTIFIER().GetText(),
            ctx.expr() is { } initializer ? BuildExpr(initializer) : null);

    public override Node VisitExprStmt(VectraParser.ExprStmtContext ctx) =>
        new ExprStmt(SpanOf(ctx), BuildExpr(ctx.expr()));

    public override Node VisitIfStmt(VectraParser.IfStmtContext ctx) =>
        new IfStmt(
            SpanOf(ctx),
            BuildExpr(ctx.expr()),
            BuildStmt(ctx.statement(0)),
            ctx.statement().Length > 1 ? BuildStmt(ctx.statement(1)) : null);

    public override Node VisitWhileStmt(VectraParser.WhileStmtContext ctx) =>
        new WhileStmt(SpanOf(ctx), BuildExpr(ctx.expr()), BuildStmt(ctx.statement()));

    public override Node VisitForStmt(VectraParser.ForStmtContext ctx)
    {
        var control = ctx.forControl();
        return new ForStmt(
            SpanOf(ctx),
            control.initializer is { } initializer ? (Stmt)Visit(initializer) : null,
            control.condition is { } condition ? BuildExpr(condition) : null,
            control.step is { } step ? BuildExpr(step) : null,
            BuildStmt(ctx.statement()));
    }

    public override Node VisitForLetInit(VectraParser.ForLetInitContext ctx) =>
        new VarDeclStmt(SpanOf(ctx), null, ctx.IDENTIFIER().GetText(), BuildExpr(ctx.expr()));

    public override Node VisitForTypedInit(VectraParser.ForTypedInitContext ctx) =>
        new VarDeclStmt(SpanOf(ctx), TypeOf(ctx.type()), ctx.IDENTIFIER().GetText(), BuildExpr(ctx.expr()));

    public override Node VisitForExprInit(VectraParser.ForExprInitContext ctx) =>
        new ExprStmt(SpanOf(ctx), BuildExpr(ctx.expr()));

    public override Node VisitReturnStmt(VectraParser.ReturnStmtContext ctx) =>
        new ReturnStmt(SpanOf(ctx), ctx.expr() is { } value ? BuildExpr(value) : null);

    public override Node VisitBreakStmt(VectraParser.BreakStmtContext ctx) => new BreakStmt(SpanOf(ctx));
    public override Node VisitContinueStmt(VectraParser.ContinueStmtContext ctx) => new ContinueStmt(SpanOf(ctx));

    private Expr BuildExpr(VectraParser.ExprContext ctx) => (Expr)Visit(ctx);

    private IReadOnlyList<Expr> ArgsOf(VectraParser.ArgListContext? args)
    {
        if (args is null) return [];
        return args.expr().Select(BuildExpr).ToList();
    }

    public override Node VisitGetExpr(VectraParser.GetExprContext ctx) =>
        new GetExpr(SpanOf(ctx), BuildExpr(ctx.obj), ctx.name.Text, false);

    public override Node VisitOptionalGetExpr(VectraParser.OptionalGetExprContext ctx)
    {
        return new GetExpr(SpanOf(ctx), BuildExpr(ctx.obj), ctx.name.Text, true);
    }

    public override Node VisitCallExpr(VectraParser.CallExprContext ctx) =>
        new CallExpr(SpanOf(ctx), BuildExpr(ctx.callee), ArgsOf(ctx.argList()));

    public override Node VisitPostfixExpr(VectraParser.PostfixExprContext ctx)
    {
        var target = BuildExpr(ctx.target);
        RequireAssignable(target);
        var op = ctx.op.Type == VectraParser.PLUS_PLUS ? IncDecOp.Increment : IncDecOp.Decrement;
        return new PostfixExpr(SpanOf(ctx), target, op);
    }

    public override Node VisitUnaryExpr(VectraParser.UnaryExprContext ctx)
    {
        var operand = BuildExpr(ctx.right);
        if (ctx.op.Type == VectraParser.MINUS && operand is LiteralExpr { Kind: LiteralKind.Int, Value: long value })
            return new LiteralExpr(SpanOf(ctx), LiteralKind.Int, -value);
        return new UnaryExpr(SpanOf(ctx), ctx.op.Type == VectraParser.BANG ? UnaryOp.Not : UnaryOp.Negate, operand);
    }

    public override Node VisitCastExpr(VectraParser.CastExprContext ctx) =>
        new CastExpr(SpanOf(ctx), BuildExpr(ctx.operand), TypeOf(ctx.targetType));
    public override Node VisitFactorExpr(VectraParser.FactorExprContext ctx) => Binary(ctx, ctx.left, ctx.op, ctx.right);
    public override Node VisitTermExpr(VectraParser.TermExprContext ctx) => Binary(ctx, ctx.left, ctx.op, ctx.right);
    public override Node VisitComparisonExpr(VectraParser.ComparisonExprContext ctx) => Binary(ctx, ctx.left, ctx.op, ctx.right);
    public override Node VisitEqualityExpr(VectraParser.EqualityExprContext ctx) => Binary(ctx, ctx.left, ctx.op, ctx.right);

    private Node Binary(ParserRuleContext ctx, VectraParser.ExprContext left, IToken op, VectraParser.ExprContext right) =>
        new BinaryExpr(SpanOf(ctx), BuildExpr(left), BinaryOpOf(op), BuildExpr(right));

    public override Node VisitLogicalAndExpr(VectraParser.LogicalAndExprContext ctx) =>
        new LogicalExpr(SpanOf(ctx), BuildExpr(ctx.left), LogicalOp.And, BuildExpr(ctx.right));

    public override Node VisitLogicalOrExpr(VectraParser.LogicalOrExprContext ctx) =>
        new LogicalExpr(SpanOf(ctx), BuildExpr(ctx.left), LogicalOp.Or, BuildExpr(ctx.right));

    public override Node VisitAssignExpr(VectraParser.AssignExprContext ctx)
    {
        var target = BuildExpr(ctx.target);
        RequireAssignable(target);
        return new AssignExpr(SpanOf(ctx), target, CompoundOpOf(ctx.op), BuildExpr(ctx.value));
    }

    public override Node VisitNewExpr(VectraParser.NewExprContext ctx) =>
        new NewExpr(
            SpanOf(ctx),
            new TypeRef(SpanOf(ctx.typeName), ctx.typeName.Text),
            ArgsOf(ctx.argList()));
    
    public override Node VisitGroupingExpr(VectraParser.GroupingExprContext ctx) => BuildExpr(ctx.inner);

    public override Node VisitVariableExpr(VectraParser.VariableExprContext ctx) =>
        new VariableExpr(SpanOf(ctx), ctx.name.Text);

    public override Node VisitThisExpr(VectraParser.ThisExprContext ctx) => new ThisExpr(SpanOf(ctx));

    public override Node VisitLiteralExpr(VectraParser.LiteralExprContext ctx)
    {
        var token = ctx.literal;
        var span = SpanOf(token);
        return token.Type switch
        {
            VectraParser.INT_LITERAL => IntLiteral(token, span),
            VectraParser.FLOAT_LITERAL => FloatLiteral(token, span),
            VectraParser.STRING_LITERAL => new LiteralExpr(span, LiteralKind.String, Unescape(token)),
            VectraParser.TRUE => new LiteralExpr(span, LiteralKind.Bool, true),
            VectraParser.FALSE => new LiteralExpr(span, LiteralKind.Bool, false),
            _ => new LiteralExpr(span, LiteralKind.Null, null),
        };
    }

    private static BinaryOp BinaryOpOf(IToken op) => op.Type switch
    {
        VectraParser.PLUS => BinaryOp.Add,
        VectraParser.MINUS => BinaryOp.Subtract,
        VectraParser.STAR => BinaryOp.Multiply,
        VectraParser.SLASH => BinaryOp.Divide,
        VectraParser.PERCENT => BinaryOp.Modulo,
        VectraParser.LESS => BinaryOp.Less,
        VectraParser.LESS_EQUAL => BinaryOp.LessEqual,
        VectraParser.GREATER => BinaryOp.Greater,
        VectraParser.GREATER_EQUAL => BinaryOp.GreaterEqual,
        VectraParser.EQUAL_EQUAL => BinaryOp.Equal,
        VectraParser.BANG_EQUAL => BinaryOp.NotEqual,
        _ => throw new InvalidOperationException($"Unhandled binary operator '{op.Text}'."),
    };

    private static BinaryOp? CompoundOpOf(IToken op) => op.Type switch
    {
        VectraParser.EQUAL => null,
        VectraParser.PLUS_EQUAL => BinaryOp.Add,
        VectraParser.MINUS_EQUAL => BinaryOp.Subtract,
        VectraParser.STAR_EQUAL => BinaryOp.Multiply,
        VectraParser.SLASH_EQUAL => BinaryOp.Divide,
        VectraParser.PERCENT_EQUAL => BinaryOp.Modulo,
        _ => throw new InvalidOperationException($"Unhandled assignment operator '{op.Text}'."),
    };

    private void RequireAssignable(Expr target)
    {
        if (target is not (VariableExpr or GetExpr { IsOptional: false }))
            Report(DiagnosticCodes.InvalidAssignmentTarget, target.Span,
                "The left-hand side of an assignment must be a variable or a member.");
    }

    private LiteralExpr IntLiteral(IToken token, Span span)
    {
        var text = token.Text.Replace("_", "");
        var trimmed = text.TrimEnd('u', 'U', 'l', 'L');
        if (trimmed.Length != text.Length)
            Report(DiagnosticCodes.UnsupportedLiteralSuffix, span,
                $"Integer literal suffix '{text[trimmed.Length..]}' is not supported.");
        var radix = 10;
        var digits = trimmed;
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            radix = 16;
            digits = trimmed[2..];
        }
        else if (trimmed.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
        {
            radix = 2;
            digits = trimmed[2..];
        }

        if (!TryParseInteger(digits, radix, out var value))
        {
            Report(DiagnosticCodes.LiteralOutOfRange, span, "Integer literal is too large.");
            value = 0;
        }

        return new LiteralExpr(span, LiteralKind.Int, value);
    }

    private static bool TryParseInteger(string digits, int radix, out long value)
    {
        value = 0;
        foreach (var digit in digits.Select(c => c <= '9' ? c - '0' : char.ToLowerInvariant(c) - 'a' + 10))
        {
            try
            {
                value = checked(value * radix + digit);
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        return true;
    }

    private LiteralExpr FloatLiteral(IToken token, Span span)
    {
        var text = token.Text.Replace("_", "");
        var last = text[^1];
        if (last is 'm' or 'M')
        {
            Report(DiagnosticCodes.UnsupportedLiteralSuffix, span, "Literal suffix 'm' is not supported.");
            text = text[..^1];
        }
        else if (last is 'f' or 'F' or 'd' or 'D')
        {
            text = text[..^1];
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || double.IsInfinity(value))
        {
            Report(DiagnosticCodes.LiteralOutOfRange, span, "Float literal is out of range.");
            value = 0;
        }

        return new LiteralExpr(span, LiteralKind.Float, value);
    }

    private string Unescape(IToken token)
    {
        var raw = token.Text;
        var sb = new StringBuilder(raw.Length);
        for (var i = 1; i < raw.Length - 1; i++)
        {
            var c = raw[i];
            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            var next = raw[++i];
            switch (next)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case '0': sb.Append('\0'); break;
                case '\\':
                case '"':
                case '\'':
                    sb.Append(next);
                    break;
                default:
                    Report(DiagnosticCodes.InvalidEscapeSequence,
                        new Span(token.Line, token.Column + i - 1, 2),
                        $"Unknown escape sequence '\\{next}'.");
                    break;
            }
        }
        
        return sb.ToString();
    }

    private static Span SpanOf(IToken token) => new(token.Line, token.Column, TreeCompiler.LengthOf(token));

    private static Span SpanOf(ParserRuleContext ctx)
    {
        var start = ctx.Start;
        var stop = ctx.Stop;
        if (stop is null || stop.Line != start.Line || stop.StopIndex < start.StartIndex)
            return SpanOf(start);
        return new Span(start.Line, start.Column, stop.StopIndex - start.StartIndex + 1);
    }

    private void Report(string code, Span span, string message) => _diagnostics.Add(new(code, span.Line, span.Column,
        span.Length, message, _path, DiagnosticSeverity.Error));
}