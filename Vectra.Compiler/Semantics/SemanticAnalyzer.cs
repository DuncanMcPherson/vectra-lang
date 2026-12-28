using Vectra.Compiler.Ast;

namespace Vectra.Compiler.Semantics;

public static class SemanticDiagnosticCodes
{
    public const string DuplicateType = "VEC2001";
    public const string DuplicateMember = "VEC2002";
    public const string UnknownSpace = "VEC2003";
    public const string UnknownType = "VEC2004";
    public const string AmbiguousType = "VEC2005";
    public const string UnknownName = "VEC2006";
    public const string UnknownMember = "VEC2007";
    public const string TypeMismatch = "VEC2008";
    public const string InvalidOperands = "VEC2009";
    public const string NoMatchingOverload = "VEC2010";
    public const string AmbiguousCall = "VEC2011";
    public const string NotInstantiable = "VEC2012";
    public const string DuplicateLocal = "VEC2013";
    public const string InvalidReturn = "VEC2014";
    public const string NotAssignable = "VEC2015";
    public const string ConditionNotBool = "VEC2016";
    public const string InvalidCast = "VEC2017";
    public const string CannotInfer = "VEC2018";
    public const string ReadonlyAssignment = "VEC2019";
    public const string MissingAccessor = "VEC2020";
    public const string InvalidConstructorName = "VEC2021";
    public const string NotCallable = "VEC2022";
    public const string InvalidMemberAccess = "VEC2023";
    public const string InvalidModifier = "VEC2024";
    public const string MemberMustBeStatic = "VEC2025";
    public const string OutsideLoop = "VEC2026";
    public const string MissingReturn = "VEC2027";
}

internal sealed class DiagnosticBag
{
    private readonly List<Diagnostic> _items = new();

    public IReadOnlyList<Diagnostic> Items => _items;

    public void Error(string code, Span span, string message, string path) =>
        _items.Add(new Diagnostic(code, span.Line, span.Column, span.Length, message, path, DiagnosticSeverity.Error));
}

/// <summary>
/// Side tables the later phases (interpreter, codegen) read instead of the AST carrying mutable slots:
/// the type of every checked expression, and the symbol every declaration/reference/call resolved to.
/// </summary>
public sealed class SemanticModel
{
    private readonly Dictionary<Expr, VType> _types = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Node, Symbol> _symbols = new(ReferenceEqualityComparer.Instance);

    public SymbolTable Table { get; } = new();

    public VType? TypeOf(Expr expr) => _types.GetValueOrDefault(expr);

    /// <summary>
    /// Declarations map to the symbol they declare; VariableExpr/GetExpr to the local, parameter, field or property
    /// they name; CallExpr to the chosen method; NewExpr to the chosen constructor.
    /// </summary>
    public Symbol? SymbolOf(Node node) => _symbols.GetValueOrDefault(node);

    internal void SetType(Expr expr, VType type) => _types[expr] = type;
    internal void SetSymbol(Node node, Symbol symbol) => _symbols[node] = symbol;
}

public sealed record SemanticResult(SemanticModel Model, IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool Success => Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);
}

public static class SemanticAnalyzer
{
    public static SemanticResult Analyze(CompilationUnit unit) => Analyze(new[] { unit });

    /// <summary>
    /// Pass 1 declares every space and type, so files can refer to each other in any order.
    /// Pass 2 resolves member signatures. Pass 3 checks bodies, initializers and accessors.
    /// Diagnostics carry no file name yet, so for now they are only meaningful for a single unit.
    /// </summary>
    public static SemanticResult Analyze(IReadOnlyList<CompilationUnit> units)
    {
        var diag = new DiagnosticBag();
        var model = new SemanticModel();
        var types = new TypeResolver(diag);

        var declarer = new Declarer(model, diag, types);
        declarer.Run(units);

        foreach (var entry in declarer.Entries)
            CheckClass(entry, model, diag, types);

        var ordered = diag.Items.OrderBy(d => d.Line).ThenBy(d => d.Column).ToList();
        return new SemanticResult(model, ordered);
    }

    private static void CheckClass(ClassEntry entry, SemanticModel model, DiagnosticBag diag, TypeResolver types)
    {
        BodyChecker NewChecker(bool inConstructor, bool isStatic) =>
            new(model, diag, types, entry.Symbol, entry.Context, entry.FileName, inConstructor, isStatic);

        foreach (var member in entry.Declaration.Members)
        {
            var symbol = model.SymbolOf(member);
            var isStatic = (member.Modifiers & Modifiers.Static) != 0;
            switch (member)
            {
                case FieldDecl { Initializer: not null } field when symbol is FieldSymbol fieldSymbol:
                    NewChecker(false, isStatic).CheckInitializer(field.Initializer, fieldSymbol.Type);
                    break;

                case PropertyDecl property when symbol is PropertySymbol propertySymbol:
                    foreach (var accessor in property.Accessors)
                    {
                        if (accessor.Body is null) continue; // auto accessor
                        if (accessor.Kind == AccessorKind.Get)
                            NewChecker(false, isStatic).CheckCallable(Array.Empty<ParameterSymbol>(), accessor.Body,
                                propertySymbol.Type);
                        else
                        {
                            var value = new ParameterSymbol("value", propertySymbol.Type);
                            model.SetSymbol(accessor, value);
                            NewChecker(false, isStatic).CheckCallable(
                                [value], accessor.Body,
                                VTypes.Void);
                        }
                    }

                    break;

                case MethodDecl method when symbol is MethodSymbol methodSymbol:
                    NewChecker(false, isStatic).CheckCallable(methodSymbol.Parameters, method.Body, methodSymbol.ReturnType);
                    break;

                case ConstructorDecl ctor when symbol is ConstructorSymbol ctorSymbol:
                    NewChecker(true, isStatic).CheckCallable(ctorSymbol.Parameters, ctor.Body, VTypes.Void);
                    break;
            }
        }
    }
}
