using Vectra.Compiler.Ast;

namespace Vectra.Compiler.Semantics;

internal sealed record ClassEntry(ClassSymbol Symbol, ClassDecl Declaration, UnitContext Context, string FileName);

/// <summary>Passes 1 and 2: build the symbol table and give every member a resolved signature.</summary>
internal sealed class Declarer
{
    private readonly SemanticModel _model;
    private readonly DiagnosticBag _diag;
    private readonly TypeResolver _types;

    public Declarer(SemanticModel model, DiagnosticBag diag, TypeResolver types)
    {
        _model = model;
        _diag = diag;
        _types = types;
    }

    public List<ClassEntry> Entries { get; } = new();

    public void Run(IReadOnlyList<CompilationUnit> units)
    {
        var table = _model.Table;
        var stdlib = Stdlib.Register(table);

        // Create every space first so an `enter` may name a space declared in a file that comes later.
        var contexts = new List<(CompilationUnit Unit, UnitContext Context)>();
        foreach (var unit in units)
        {
            var space = table.GetOrCreateSpace(unit.Space.Name.Segments);
            contexts.Add((unit, new UnitContext(space)));
        }

        foreach (var (unit, ctx) in contexts)
        {
            ctx.Entered.Add(stdlib);
            foreach (var enter in unit.Enters)
            {
                var target = table.FindSpace(enter.Name.Segments);
                if (target is null)
                    _diag.Error(SemanticDiagnosticCodes.UnknownSpace, enter.Span,
                        $"Unknown space '{enter.Name.FullName}'.", unit.FileName);
                else if (!ctx.Entered.Contains(target))
                    ctx.Entered.Add(target);
            }

            foreach (var typeDecl in unit.Space.Types)
            {
                if (typeDecl is not ClassDecl classDecl) continue;

                InvalidModifiers(classDecl, unit.FileName, Modifiers.Virtual, Modifiers.Readonly, Modifiers.Override);
                var space = ctx.Space;
                if (space.Classes.ContainsKey(classDecl.Name))
                {
                    _diag.Error(SemanticDiagnosticCodes.DuplicateType, classDecl.Span,
                        $"Space '{space.FullName}' already declares a type named '{classDecl.Name}'.", unit.FileName);
                    continue;
                }

                var symbol = new ClassSymbol(classDecl.Name, space, classDecl, classDecl.Modifiers);
                space.Classes[classDecl.Name] = symbol;
                _model.SetSymbol(classDecl, symbol);
                Entries.Add(new ClassEntry(symbol, classDecl, ctx, unit.FileName));
            }
        }

        foreach (var entry in Entries)
            DeclareMembers(entry, entry.FileName);
    }

    private void DeclareMembers(ClassEntry entry, string path)
    {
        var cls = entry.Symbol;
        var ctx = entry.Context;

        foreach (var member in entry.Declaration.Members)
        {
            switch (member)
            {
                case FieldDecl field:
                {
                    RequireStatic(field, cls, path);
                    InvalidModifiers(field, path, Modifiers.Sealed, Modifiers.Abstract, Modifiers.Virtual, Modifiers.Override);
                    var type = _types.Resolve(field.Type, ctx, path);
                    var symbol = new FieldSymbol(field.Name, cls, type, field.Modifiers);
                    if (AddData(cls, symbol, field.Span, entry.FileName)) _model.SetSymbol(field, symbol);
                    break;
                }

                case PropertyDecl property:
                {
                    RequireStatic(property, cls, path);
                    InvalidModifiers(property, path, Modifiers.Sealed, Modifiers.Abstract, Modifiers.Virtual, Modifiers.Override);
                    var type = _types.Resolve(property.Type, ctx, path);
                    foreach (var kind in new[] { AccessorKind.Get, AccessorKind.Set })
                    {
                        if (property.Accessors.Count(a => a.Kind == kind) > 1)
                            _diag.Error(SemanticDiagnosticCodes.DuplicateMember, property.Span,
                                $"Property '{property.Name}' declares more than one '{kind.ToString().ToLowerInvariant()}' accessor.", path);
                    }

                    var symbol = new PropertySymbol(property.Name, cls, type, property.Modifiers,
                        property.Accessors.Any(a => a.Kind == AccessorKind.Get),
                        property.Accessors.Any(a => a.Kind == AccessorKind.Set));
                    if (AddData(cls, symbol, property.Span, entry.FileName)) _model.SetSymbol(property, symbol);
                    break;
                }

                case MethodDecl method:
                {
                    RequireStatic(method, cls, path);
                    InvalidModifiers(method, path, Modifiers.Readonly, Modifiers.Sealed, Modifiers.Override); // TODO: Remove override when we implement inheritance and overriding base methods
                    var returnType = method.ReturnType is null ? VTypes.Void : _types.Resolve(method.ReturnType, ctx, path);
                    var parameters = DeclareParams(method.Params, ctx, path);
                    var symbol = new MethodSymbol(method.Name, cls, returnType, parameters, method.Modifiers);

                    if (cls.DataMembers.ContainsKey(method.Name))
                        _diag.Error(SemanticDiagnosticCodes.DuplicateMember, method.Span,
                            $"'{cls.Name}' already declares a field or property named '{method.Name}'.", path);
                    else if (cls.Methods.Any(m => m.Name == method.Name && SameSignature(m, symbol)))
                        _diag.Error(SemanticDiagnosticCodes.DuplicateMember, method.Span,
                            $"'{cls.Name}' already declares method '{method.Name}' with the same parameter types.", path);
                    else
                    {
                        cls.Methods.Add(symbol);
                        _model.SetSymbol(method, symbol);
                    }

                    break;
                }

                case ConstructorDecl ctor:
                {
                    if (ctor.Name != cls.Name)
                        _diag.Error(SemanticDiagnosticCodes.InvalidConstructorName, ctor.Span,
                            $"Constructor name '{ctor.Name}' must match its class '{cls.Name}'.", path);
                    if ((cls.Modifiers & Modifiers.Static) != 0)
                        _diag.Error(SemanticDiagnosticCodes.InvalidModifier, ctor.Span,
                            $"Static class '{cls.Name}' cannot declare a constructor.", path);

                    InvalidModifiers(ctor, path, Modifiers.Readonly, Modifiers.Abstract, Modifiers.Sealed, Modifiers.Virtual, Modifiers.Override);
                    var parameters = DeclareParams(ctor.Params, ctx, path);
                    var symbol = new ConstructorSymbol(cls, parameters, ctor.Modifiers);
                    if (cls.Constructors.Any(c => SameSignature(c, symbol)))
                        _diag.Error(SemanticDiagnosticCodes.DuplicateMember, ctor.Span,
                            $"'{cls.Name}' already declares a constructor with the same parameter types.", path);
                    else
                    {
                        cls.Constructors.Add(symbol);
                        _model.SetSymbol(ctor, symbol);
                    }

                    break;
                }
            }
        }

        // A class that declares no constructor gets an implicit parameterless one.
        if (cls.Constructors.Count == 0 && (cls.Modifiers & Modifiers.Static) == 0)
            cls.Constructors.Add(new ConstructorSymbol(cls, [], Modifiers.Public));
    }

    private void RequireStatic(Member member, ClassSymbol cls, string path)
    {
        if ((cls.Modifiers & Modifiers.Static) != 0 && (member.Modifiers & Modifiers.Static) == 0)
        {
            _diag.Error(SemanticDiagnosticCodes.MemberMustBeStatic, member.Span, $"Members of static class '{cls.Name}' must be static.", path);
        }
    }

    private void InvalidModifiers(Member member, string path, params Modifiers[] modifiers)
    {
        var bad = modifiers
            .Where(m => (member.Modifiers & m) != 0)
            .Select(m => $"'{m.ToString().ToLowerInvariant()}'")
            .ToList();

        if (bad.Count <= 0) return;
        var (role, name) = GetMemberNameAndRole(member);
        _diag.Error(SemanticDiagnosticCodes.InvalidModifier, member.Span,
            $"{role} '{name}' cannot be declared as {string.Join(" or ", bad)}", path);
    }

    private void InvalidModifiers(TypeDecl type, string path, params Modifiers[] modifiers)
    {
        var bad = modifiers
            .Where(m => (type.Modifiers & m) != 0)
            .Select(m => $"'{m.ToString().ToLowerInvariant()}'")
            .ToList();

        if (bad.Count <= 0) return;
        _diag.Error(SemanticDiagnosticCodes.InvalidModifier, type.Span, $"Type '{type.Name}' cannot be declared as {string.Join(" or ", bad)}", path);
    }

    private (string Role, string Name) GetMemberNameAndRole(Member member) => member switch
    {
        FieldDecl field => ("Field", field.Name),
        PropertyDecl prop => ("Property", prop.Name),
        MethodDecl method => ("Method", method.Name),
        ConstructorDecl ctor => ("Constructor", ctor.Name),
        _ => throw new ArgumentOutOfRangeException(nameof(member), member, null)
    };

    private bool AddData(ClassSymbol cls, DataMemberSymbol symbol, Span span, string path)
    {
        if (cls.DataMembers.ContainsKey(symbol.Name) || cls.Methods.Any(m => m.Name == symbol.Name))
        {
            _diag.Error(SemanticDiagnosticCodes.DuplicateMember, span,
                $"'{cls.Name}' already declares a member named '{symbol.Name}'.", path);
            return false;
        }

        cls.DataMembers[symbol.Name] = symbol;
        return true;
    }

    private List<ParameterSymbol> DeclareParams(IReadOnlyList<Param> parameters, UnitContext ctx, string path)
    {
        var result = new List<ParameterSymbol>();
        foreach (var param in parameters)
        {
            var type = _types.Resolve(param.Type, ctx, path);
            if (result.Any(p => p.Name == param.Name))
                _diag.Error(SemanticDiagnosticCodes.DuplicateLocal, param.Span, $"Duplicate parameter '{param.Name}'.", path);

            var symbol = new ParameterSymbol(param.Name, type);
            result.Add(symbol);
            _model.SetSymbol(param, symbol);
        }

        return result;
    }

    private static bool SameSignature(ICallableSymbol a, ICallableSymbol b) =>
        a.Parameters.Count == b.Parameters.Count &&
        a.Parameters.Zip(b.Parameters).All(p => ReferenceEquals(p.First.Type, p.Second.Type));
}
