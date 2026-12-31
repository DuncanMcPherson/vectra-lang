using Vectra.Compiler.Ast;

namespace Vectra.Compiler.Semantics;

public abstract class Symbol
{
    protected Symbol(string name) => Name = name;
    public string Name { get; }
}

/// <summary>A space and the spaces/types declared directly inside it. The unnamed root has an empty name.</summary>
public sealed class SpaceSymbol : Symbol
{
    public SpaceSymbol(string name, SpaceSymbol? parent) : base(name) => Parent = parent;

    public SpaceSymbol? Parent { get; }
    public Dictionary<string, SpaceSymbol> Children { get; } = new();
    public Dictionary<string, ClassSymbol> Classes { get; } = new();

    public string FullName => Parent is null || Parent.Parent is null ? Name : $"{Parent.FullName}.{Name}";
}

public sealed class ClassSymbol : Symbol
{
    public ClassSymbol(string name, SpaceSymbol space, ClassDecl? declaration, Modifiers modifiers, bool isBuiltin = false)
        : base(name)
    {
        Space = space;
        Declaration = declaration;
        Modifiers = modifiers;
        IsBuiltin = isBuiltin;
        Type = new ClassType(this);
    }

    public SpaceSymbol Space { get; }
    public ClassDecl? Declaration { get; }
    public Modifiers Modifiers { get; }
    public bool IsBuiltin { get; }
    public ClassType Type { get; }
    public bool IsObject { get; init; }

    /// <summary>Fields and properties share one namespace.</summary>
    public Dictionary<string, DataMemberSymbol> DataMembers { get; } = new();
    public List<MethodSymbol> Methods { get; } = new();
    public List<ConstructorSymbol> Constructors { get; } = new();

    public string FullName => string.IsNullOrEmpty(Space.FullName) ? Name : $"{Space.FullName}.{Name}";
}

public abstract class TypedSymbol : Symbol
{
    protected TypedSymbol(string name, VType type) : base(name) => Type = type;
    public VType Type { get; }
}

public abstract class DataMemberSymbol : TypedSymbol
{
    protected DataMemberSymbol(string name, ClassSymbol owner, VType type, Modifiers modifiers) : base(name, type)
    {
        Owner = owner;
        Modifiers = modifiers;
    }

    public ClassSymbol Owner { get; }
    public Modifiers Modifiers { get; }
    public bool IsStatic => (Modifiers & Modifiers.Static) != 0;
}

public sealed class FieldSymbol : DataMemberSymbol
{
    public FieldSymbol(string name, ClassSymbol owner, VType type, Modifiers modifiers)
        : base(name, owner, type, modifiers)
    {
    }

    public bool IsReadonly => (Modifiers & Modifiers.Readonly) != 0;
}

public sealed class PropertySymbol : DataMemberSymbol
{
    public PropertySymbol(string name, ClassSymbol owner, VType type, Modifiers modifiers, bool canRead, bool canWrite)
        : base(name, owner, type, modifiers)
    {
        CanRead = canRead;
        CanWrite = canWrite;
    }

    public bool CanRead { get; }
    public bool CanWrite { get; }
}

public sealed class ParameterSymbol : TypedSymbol
{
    public ParameterSymbol(string name, VType type) : base(name, type)
    {
    }
}

public sealed class LocalSymbol : TypedSymbol
{
    public LocalSymbol(string name, VType type) : base(name, type)
    {
    }
}

public interface ICallableSymbol
{
    IReadOnlyList<ParameterSymbol> Parameters { get; }
}

public sealed class MethodSymbol : Symbol, ICallableSymbol
{
    public MethodSymbol(string name, ClassSymbol owner, VType returnType, IReadOnlyList<ParameterSymbol> parameters,
        Modifiers modifiers) : base(name)
    {
        Owner = owner;
        ReturnType = returnType;
        Parameters = parameters;
        Modifiers = modifiers;
    }

    public ClassSymbol Owner { get; }
    public VType ReturnType { get; }
    public IReadOnlyList<ParameterSymbol> Parameters { get; }
    public Modifiers Modifiers { get; }
    public bool IsStatic => (Modifiers & Modifiers.Static) != 0;
}

public sealed class ConstructorSymbol : Symbol, ICallableSymbol
{
    public ConstructorSymbol(ClassSymbol owner, IReadOnlyList<ParameterSymbol> parameters, Modifiers modifiers)
        : base(owner.Name)
    {
        Owner = owner;
        Parameters = parameters;
        Modifiers = modifiers;
    }

    public ClassSymbol Owner { get; }
    public IReadOnlyList<ParameterSymbol> Parameters { get; }
    public Modifiers Modifiers { get; }
}
