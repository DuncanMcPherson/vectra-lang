using System.Globalization;
using System.Text;
using Spectre.Console;
using Vectra.Compiler.Ast;

namespace Vectra.Cli;

public sealed class AstPrinter
{
    private readonly IAnsiConsole _console;
    
    public AstPrinter(IAnsiConsole console)
    {
        _console = console;
    }

    public void Print(CompilationUnit program)
    {
        var tree = new Tree(new Markup(Format(program, null)));
        foreach (var (role, child) in ChildrenOf(program))
            Add(tree, child, role);
        _console.Write(tree);
    }

    private void Add(IHasTreeNodes parent, Node node, string? role)
    {
        var treeNode = parent.AddNode(Format(node, role));
        foreach (var (childRole, child) in ChildrenOf(node))
            Add(treeNode, child, childRole);
    }

    private string Format(Node node, string? role)
    {
        var sb = new StringBuilder();
        if (role is not null) sb.Append($"[grey]{role}:[/] ");
        sb.Append(Describe(node));
        return sb.ToString();
    }
    
    private static string Describe(Node node) => node switch
    {
        CompilationUnit => Kind("Program"),
        EnterDecl e => $"{Kind("Enter")} {Name(e.Name.FullName)}",
        SpaceDecl s => $"{Kind("Space")} {Name(s.Name.FullName)}",
        ClassDecl c => $"{Mods(c.Modifiers)} {Kind("Class")} {Name(c.Name)}",

        FieldDecl f => $"{Mods(f.Modifiers)} {Kind("Field")} {TypeName(f.Type)} {Name(f.Name)}",
        PropertyDecl p => $"{Mods(p.Modifiers)} {Kind("Property")} {TypeName(p.Type)} {Name(p.Name)}",
        Accessor a => $"{Mods(a.Modifiers)} {Kind(a.Kind == AccessorKind.Get ? "Get" : "Set")}{(a.Body is null ? " [grey](auto)[/]" : "")}",
        MethodDecl m => $"{Mods(m.Modifiers)} {Kind("Method")} {(m.ReturnType is null ? "[aqua]void[/]" : TypeName(m.ReturnType))} {Name(m.Name)}",
        ConstructorDecl k => $"{Mods(k.Modifiers)} {Kind("Constructor")} {Name(k.Name)}",
        Param p => $"{Kind("Param")} {TypeName(p.Type)} {Name(p.Name)}",

        BlockStmt => Kind("Block"),
        VarDeclStmt v => $"{Kind("VarDecl")} {(v.Type is null ? "[grey]let[/]" : TypeName(v.Type))} {Name(v.Name)}",
        ExprStmt => Kind("ExprStmt"),
        IfStmt => Kind("If"),
        WhileStmt => Kind("While"),
        ForStmt => Kind("For"),
        ReturnStmt => Kind("Return"),
        BreakStmt => Kind("Break"),
        ContinueStmt => Kind("Continue"),

        LiteralExpr l => $"{Kind("Literal")} {Value(LiteralText(l))}",
        VariableExpr v => $"{Kind("Variable")} {Name(v.Name)}",
        ThisExpr => Kind("This"),
        UnaryExpr u => $"{Kind("Unary")} {Op(u.Op == UnaryOp.Not ? "!" : "-")}",
        BinaryExpr b => $"{Kind("Binary")} {Op(Symbol(b.Op))}",
        LogicalExpr l => $"{Kind("Logical")} {Op(l.Op == LogicalOp.And ? "&&" : "||")}",
        AssignExpr a => $"{Kind("Assign")} {Op(a.Op is null ? "=" : Symbol(a.Op.Value) + "=")}",
        PostfixExpr p => $"{Kind("Postfix")} {Op(p.Op == IncDecOp.Increment ? "++" : "--")}",
        GetExpr g => $"{Kind(g.IsOptional ? "OptionalGet" : "Get")} {Name(g.Name)}",
        CallExpr => Kind("Call"),
        NewExpr n => $"{Kind("New")} {TypeName(n.Type)}",
        CastExpr c => $"{Kind("Cast")} {Op("as")} {TypeName(c.Target)}",

        _ => $"[red]{Markup.Escape(node.GetType().Name)} (printer missing)[/]",
    };

    private static IEnumerable<(string? Role, Node Child)> ChildrenOf(Node node)
    {
        switch (node)
        {
            case CompilationUnit p:
                foreach (var e in p.Enters)
                {
                    yield return (null, e);
                }

                yield return ("space", p.Space);
                break;
            case SpaceDecl s:
                foreach (var t in s.Types) yield return (null, t);
                break;
            case ClassDecl c:
                foreach (var m in c.Members) yield return (null, m);
                break;
            case FieldDecl f:
                if (f.Initializer is not null) yield return ("init", f.Initializer);
                break;
            case PropertyDecl p:
                foreach (var a in p.Accessors) yield return (null, a);
                break;
            case Accessor a:
                if (a.Body is not null) yield return ("body", a.Body);
                break;
            case MethodDecl m:
                foreach (var p in m.Params) yield return (null, p);
                yield return ("body", m.Body);
                break;
            case ConstructorDecl k:
                foreach (var p in k.Params) yield return (null, p);
                yield return ("body", k.Body);
                break;
            case BlockStmt b:
                foreach (var s in b.Statements) yield return (null, s);
                break;
            case VarDeclStmt v:
                if (v.Initializer is not null) yield return ("init", v.Initializer);
                break;
            case ExprStmt e:
                yield return (null, e.Expression);
                break;
            case IfStmt i:
                yield return ("cond", i.Condition);
                yield return ("then", i.Then);
                if (i.Else is not null) yield return ("else", i.Else);
                break;
            case WhileStmt w:
                yield return ("cond", w.Condition);
                yield return ("body", w.Body);
                break;
            case ForStmt f:
                if (f.Init is not null) yield return ("init", f.Init);
                if (f.Condition is not null) yield return ("cond", f.Condition);
                if (f.Step is not null) yield return ("step", f.Step);
                yield return ("body", f.Body);
                break;
            case ReturnStmt r:
                if (r.Value is not null) yield return (null, r.Value);
                break;
            case UnaryExpr u:
                yield return (null, u.Operand);
                break;
            case BinaryExpr b:
                yield return ("left", b.Left);
                yield return ("right", b.Right);
                break;
            case LogicalExpr l:
                yield return ("left", l.Left);
                yield return ("right", l.Right);
                break;

            case AssignExpr a:
                yield return ("target", a.Target);
                yield return ("value", a.Value);
                break;

            case PostfixExpr p:
                yield return (null, p.Target);
                break;

            case GetExpr g:
                yield return ("object", g.Object);
                break;

            case CallExpr c:
                yield return ("callee", c.Callee);
                foreach (var arg in c.Arguments) yield return ("arg", arg);
                break;

            case NewExpr n:
                foreach (var arg in n.Arguments) yield return ("arg", arg);
                break;

            case CastExpr c:
                yield return (null, c.Operand);
                break;
        }
    }

    private static string Kind(string text) => $"[bold blue]{text}[/]";
    private static string Name(string name) => $"[green]{Markup.Escape(name)}[/]";
    private static string Value(string text) => $"[yellow]{Markup.Escape(text)}[/]";
    private static string Op(string text) => $"[magenta]{Markup.Escape(text)}[/]";
    private static string TypeName(TypeRef type) => $"[aqua]{Markup.Escape(type.Name)}[/]";

    private static string Mods(Modifiers modifiers)
    {
        if (modifiers == Modifiers.None) return "";
        var words = Enum.GetValues<Modifiers>()
            .Where(m => m != Modifiers.None && modifiers.HasFlag(m))
            .Select(m => m.ToString().ToLowerInvariant())
            .ToList();
        return $"[grey]{string.Join(' ', words)}[/]";
    }
    
    private static string Symbol(BinaryOp op) => op switch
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
        _ => op.ToString(),
    };

    private static string LiteralText(LiteralExpr literal)
    {
        var kind = literal.Kind.ToString().ToLowerInvariant();
        var text = literal.Kind switch
        {
            LiteralKind.String => "\"" + Escaped((string)literal.Value!) + "\"",
            LiteralKind.Bool => (bool)literal.Value! ? "true" : "false",
            LiteralKind.Null => "null",
            LiteralKind.Float => FloatText((double)literal.Value!),
            _ => Convert.ToString(literal.Value, CultureInfo.InvariantCulture) ?? "",
        };
        return literal.Kind == LiteralKind.Null ? "null" : $"{kind} {text}";
    }

    private static string FloatText(double value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        return text.Contains('.') || text.Contains('E') ? text : text + ".0";
    }

    private static string Escaped(string value) => value
        .Replace("\\", "\\\\")
        .Replace("\n", "\\n")
        .Replace("\r", "\\r")
        .Replace("\t", "\\t")
        .Replace("\"", "\\\"");
}