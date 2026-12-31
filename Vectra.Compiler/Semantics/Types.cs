namespace Vectra.Compiler.Semantics;

/// <summary>
/// A resolved Vectra type. Primitive types and the null/error types are singletons, and every class has exactly one
/// <see cref="ClassType"/>, so types can be compared by reference.
/// </summary>
public abstract class VType
{
    public abstract string Name { get; }
    public override string ToString() => Name;
}

public sealed class PrimitiveType : VType
{
    public PrimitiveType(string name) => Name = name;
    public override string Name { get; }
}

public sealed class ClassType : VType
{
    public ClassType(ClassSymbol symbol) => Symbol = symbol;
    public ClassSymbol Symbol { get; }
    public override string Name => Symbol.Name;
}

/// <summary>The type of the `null` literal. Assignable to any class type.</summary>
public sealed class NullType : VType
{
    public override string Name => "null";
}

/// <summary>
/// Produced after an error has already been reported. Compatible with everything so one mistake
/// does not cascade into a wall of follow-up diagnostics.
/// </summary>
public sealed class ErrorType : VType
{
    public override string Name => "<error>";
}

public static class VTypes
{
    public static readonly PrimitiveType Int = new("int");
    public static readonly PrimitiveType Float = new("float");
    public static readonly PrimitiveType String = new("string");
    public static readonly PrimitiveType Bool = new("bool");
    public static readonly PrimitiveType Void = new("void");
    public static readonly NullType Null = new();
    public static readonly ErrorType Error = new();

    public static VType? Primitive(string name) => name switch
    {
        "int" => Int,
        "float" => Float,
        "string" => String,
        "bool" => Bool,
        _ => null
    };

    public static bool IsNumeric(VType type) => ReferenceEquals(type, Int) || ReferenceEquals(type, Float);

    /// <summary>
    /// Implicit conversion rules. There are deliberately none between int and float: use `as`.
    /// </summary>
    public static bool IsAssignable(VType from, VType to)
    {
        if (from is ErrorType || to is ErrorType) return true;
        if (ReferenceEquals(from, to)) return true;
        if (to is ClassType { Symbol.IsObject: true }) return !ReferenceEquals(from, Void);
        return from is NullType && (to is ClassType || ReferenceEquals(to, String));
    }
}
