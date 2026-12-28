namespace Vectra.Compiler.Ast;

// Source location carried by every node, for diagnostics from the resolver and interpreter.
public readonly record struct Span(int Line, int Column, int Length);

public abstract record Node(Span Span);

// ---------- Program structure ----------

public sealed record QualifiedName(Span Span, IReadOnlyList<string> Segments) : Node(Span)
{
    public string FullName => string.Join(".", Segments);
    public override string ToString() => FullName;
}

// One source file. Types never appear here directly: they always live inside the space.
public sealed record CompilationUnit(
    Span Span,
    IReadOnlyList<EnterDecl> Enters,
    SpaceDecl Space,
    string FileName) : Node(Span);

public sealed record EnterDecl(Span Span, QualifiedName Name) : Node(Span);

// A space owns the types declared in it. Today: exactly one per file, written `space A.B;`.
// Space hierarchy (A contains B) and merging the same space across files is a semantic-layer
// concern (symbol table), not stored here. If nested `space X { ... }` syntax is added later,
// this node gains a `Children` list at the same time as the grammar change.
public sealed record SpaceDecl(
    Span Span,
    QualifiedName Name,
    IReadOnlyList<TypeDecl> Types) : Node(Span);

public abstract record TypeDecl(Span Span, Modifiers Modifiers, string Name) : Node(Span);

[Flags]
public enum Modifiers
{
    None = 0, Static = 1, Public = 2, Private = 4, Protected = 8,
    Virtual = 16, Abstract = 32, Sealed = 64, Readonly = 128, Override = 256,
}

public sealed record TypeRef(Span Span, string Name) : Node(Span); // "int", "float", "string", "bool", or a class name

public sealed record Param(Span Span, TypeRef Type, string Name) : Node(Span);

public sealed record ClassDecl(
    Span Span, Modifiers Modifiers, string Name, IReadOnlyList<Member> Members)
    : TypeDecl(Span, Modifiers, Name); // interfaces, enums, structs will derive from TypeDecl too

// ---------- Members ----------

public abstract record Member(Span Span, Modifiers Modifiers) : Node(Span);

public sealed record FieldDecl(
    Span Span, Modifiers Modifiers, TypeRef Type, string Name, Expr? Initializer)
    : Member(Span, Modifiers);

public enum AccessorKind { Get, Set }

public sealed record Accessor(Span Span, Modifiers Modifiers, AccessorKind Kind, BlockStmt? Body) : Node(Span); // null Body => auto accessor

public sealed record PropertyDecl(
    Span Span, Modifiers Modifiers, TypeRef Type, string Name, IReadOnlyList<Accessor> Accessors)
    : Member(Span, Modifiers);

public sealed record MethodDecl(
    Span Span, Modifiers Modifiers, TypeRef? ReturnType, string Name, // null ReturnType => void
    IReadOnlyList<Param> Params, BlockStmt Body)
    : Member(Span, Modifiers);

public sealed record ConstructorDecl(
    Span Span, Modifiers Modifiers, string Name, IReadOnlyList<Param> Params, BlockStmt Body)
    : Member(Span, Modifiers);

// ---------- Statements ----------

public abstract record Stmt(Span Span) : Node(Span);

// `let x = e;` has Type == null; `T x;` / `T x = e;` has a Type.
public sealed record VarDeclStmt(Span Span, TypeRef? Type, string Name, Expr? Initializer) : Stmt(Span);
public sealed record ExprStmt(Span Span, Expr Expression) : Stmt(Span);
public sealed record BlockStmt(Span Span, IReadOnlyList<Stmt> Statements) : Stmt(Span);
public sealed record IfStmt(Span Span, Expr Condition, Stmt Then, Stmt? Else) : Stmt(Span);
public sealed record WhileStmt(Span Span, Expr Condition, Stmt Body) : Stmt(Span);
public sealed record ForStmt(Span Span, Stmt? Init, Expr? Condition, Expr? Step, Stmt Body) : Stmt(Span); // Init is VarDeclStmt or ExprStmt
public sealed record ReturnStmt(Span Span, Expr? Value) : Stmt(Span);
public sealed record BreakStmt(Span Span) : Stmt(Span);
public sealed record ContinueStmt(Span Span) : Stmt(Span);

// ---------- Expressions ----------

public abstract record Expr(Span Span) : Node(Span);

public enum LiteralKind { Int, Float, String, Bool, Null }

public sealed record LiteralExpr(Span Span, LiteralKind Kind, object? Value) : Expr(Span);
public sealed record VariableExpr(Span Span, string Name) : Expr(Span);
public sealed record ThisExpr(Span Span) : Expr(Span);

public enum UnaryOp { Negate, Not }
public sealed record UnaryExpr(Span Span, UnaryOp Op, Expr Operand) : Expr(Span);

public enum BinaryOp { Add, Subtract, Multiply, Divide, Modulo, Less, LessEqual, Greater, GreaterEqual, Equal, NotEqual }
public sealed record BinaryExpr(Span Span, Expr Left, BinaryOp Op, Expr Right) : Expr(Span);

public enum LogicalOp { And, Or }
public sealed record LogicalExpr(Span Span, Expr Left, LogicalOp Op, Expr Right) : Expr(Span); // short-circuits, so kept separate from BinaryExpr

// Plain assignment has Op == null; compound assignment (+=, -=, ...) carries the arithmetic op.
// Kept as one node (not lowered to `a = a op b`) so the target is evaluated exactly once.
public sealed record AssignExpr(Span Span, Expr Target, BinaryOp? Op, Expr Value) : Expr(Span);

public enum IncDecOp { Increment, Decrement }
public sealed record PostfixExpr(Span Span, Expr Target, IncDecOp Op) : Expr(Span);

public sealed record GetExpr(Span Span, Expr Object, string Name, bool IsOptional) : Expr(Span);
public sealed record CallExpr(Span Span, Expr Callee, IReadOnlyList<Expr> Arguments) : Expr(Span);
public sealed record NewExpr(Span Span, TypeRef Type, IReadOnlyList<Expr> Arguments) : Expr(Span);
public sealed record CastExpr(Span Span, Expr Operand, TypeRef Target) : Expr(Span); // `x as float`

// IndexExpr(Span, Expr Target, Expr Index) arrives with collections.
// GroupingExpr is intentionally absent: parentheses only matter to the parser.