using Vectra.Compiler.Ast;

namespace Vectra.Compiler.Semantics;

/// <summary>The tree of spaces. Nesting comes from dotted names: `space A.B;` makes B a child of A.</summary>
public sealed class SymbolTable
{
    public SpaceSymbol Root { get; } = new("", null);
    public ClassSymbol ObjectClass { get; set; } = null!;

    public SpaceSymbol GetOrCreateSpace(IReadOnlyList<string> segments)
    {
        var current = Root;
        foreach (var segment in segments)
        {
            if (!current.Children.TryGetValue(segment, out var next))
            {
                next = new SpaceSymbol(segment, current);
                current.Children[segment] = next;
            }

            current = next;
        }

        return current;
    }

    public SpaceSymbol? FindSpace(IReadOnlyList<string> segments)
    {
        var current = Root;
        foreach (var segment in segments)
        {
            if (!current.Children.TryGetValue(segment, out var next)) return null;
            current = next;
        }

        return current;
    }
}

/// <summary>What one source file can see: the space it declares plus the spaces it `enter`s.</summary>
internal sealed class UnitContext
{
    public UnitContext(SpaceSymbol space) => Space = space;
    public SpaceSymbol Space { get; }
    public List<SpaceSymbol> Entered { get; } = new();
}

internal sealed class TypeResolver
{
    private readonly DiagnosticBag _diag;

    public TypeResolver(DiagnosticBag diag) => _diag = diag;

    /// <summary>
    /// Name lookup goes upward: the current space, then each parent (so `A.B` sees the types of `A`).
    /// The first space that has the name wins. Only if none do are the entered spaces searched, and
    /// a name found in more than one of those is ambiguous. A parent cannot see a child without `enter`.
    /// </summary>
    public static List<ClassSymbol> FindClasses(string name, UnitContext ctx)
    {
        for (var space = ctx.Space; space is not null; space = space.Parent)
        {
            if (space.Classes.TryGetValue(name, out var local))
                return new List<ClassSymbol> { local };
        }

        var result = new List<ClassSymbol>();
        foreach (var entered in ctx.Entered)
        {
            if (entered.Classes.TryGetValue(name, out var found) && !result.Contains(found))
                result.Add(found);
        }

        return result;
    }

    public static string AmbiguityMessage(string name, List<ClassSymbol> candidates) =>
        $"Type '{name}' is ambiguous between {string.Join(" and ", candidates.Select(c => c.FullName))}.";

    public VType Resolve(TypeRef type, UnitContext ctx, string path)
    {
        var primitive = VTypes.Primitive(type.Name);
        if (primitive is not null) return primitive;

        var found = FindClasses(type.Name, ctx);
        switch (found.Count)
        {
            case 1:
                return found[0].Type;
            case 0:
                _diag.Error(SemanticDiagnosticCodes.UnknownType, type.Span, $"Unknown type '{type.Name}'.", path);
                return VTypes.Error;
            default:
                _diag.Error(SemanticDiagnosticCodes.AmbiguousType, type.Span, AmbiguityMessage(type.Name, found), path);
                return VTypes.Error;
        }
    }
}
