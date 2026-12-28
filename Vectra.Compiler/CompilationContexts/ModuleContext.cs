namespace Vectra.Compiler.CompilationContexts;

public enum ModuleType
{
    Executable,
    Library,
    Testing
}

public sealed class ModuleContext
{
    public ModuleType Type { get; private set; }
    public string Name { get; private set; }
    public IReadOnlyList<string> Sources { get; private set; }
    // TODO: References (v0.3.0) and packages (v1.1.0)
    
    public ModuleContext(ModuleType type, string name, IReadOnlyList<string> sources)
    {
        Type = type;
        Name = name;
        Sources = sources;
    }
}