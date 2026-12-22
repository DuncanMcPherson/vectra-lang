using Vectra.Compiler.Ast;

namespace Vectra.Compiler.Semantics;

/// <summary>
/// The built-in standard library, declared directly as symbols (there is no Vectra source for it yet).
/// Built-ins live on a class like any other type: `Console.PrintLine("hi");`.
/// Every file implicitly enters <see cref="SpaceName"/>, so no `enter` is needed for the basics.
/// </summary>
internal static class Stdlib
{
    public static readonly string[] SpaceName = { "Vectra", "Core" };

    public static SpaceSymbol Register(SymbolTable table)
    {
        var space = table.GetOrCreateSpace(SpaceName);

        var console = new ClassSymbol("Console", space, null, Modifiers.Public | Modifiers.Static, isBuiltin: true);
        AddStatic(console, "Print", VTypes.Void, VTypes.String);
        AddStatic(console, "PrintLine", VTypes.Void, VTypes.String);
        AddStatic(console, "ReadLine", VTypes.String);
        space.Classes[console.Name] = console;

        return space;
    }

    private static void AddStatic(ClassSymbol owner, string name, VType returnType, params VType[] parameterTypes)
    {
        var parameters = parameterTypes
            .Select((type, i) => new ParameterSymbol($"arg{i}", type))
            .ToList();
        owner.Methods.Add(new MethodSymbol(name, owner, returnType, parameters, Modifiers.Public | Modifiers.Static));
    }
}
