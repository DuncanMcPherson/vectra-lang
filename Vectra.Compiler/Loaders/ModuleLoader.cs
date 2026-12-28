using System.Text.Json;
using System.Text.Json.Serialization;
using Vectra.Compiler.CompilationContexts;

namespace Vectra.Compiler.Loaders;

internal record ModuleMetadata
{
    public required string Name { get; init; }
    public required string Type { get; init; }
}

public static class ModuleLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };
    /// <summary>
    /// Reads the associated module file and collects its type, name, and source files
    /// </summary>
    /// <param name="path">The full path to the module file. The path should be validated before calling into this method as this method does not validate the path</param>
    /// <returns>A <see cref="ModuleContext"/> containing the name, type, and source paths included in the module.</returns>
    public static ModuleContext LoadModule(string path)
    {
        var contents = File.ReadAllText(path);
        var parsed = JsonSerializer.Deserialize<ModuleMetadata>(contents, Options);
        if (parsed is null)
            throw new InvalidOperationException($"Could not load module {path}");
        var moduleType = ToModuleType(parsed.Type);
        var sources = GetSources(path);
        return new ModuleContext(moduleType, parsed.Name, sources);
    }

    private static ModuleType ToModuleType(string typeName) => typeName.ToLowerInvariant() switch
    {
        "executable" => ModuleType.Executable,
        "library" => ModuleType.Library,
        "testing" => ModuleType.Testing,
        _ => throw new ArgumentOutOfRangeException(nameof(typeName), typeName, null)
    };

    private static IReadOnlyList<string> GetSources(string path)
    {
        var root = Path.GetDirectoryName(path)!;
        return Directory.EnumerateFiles(root, "*.vec", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Where(p => !p.Split('/').Any(part => part is "bin" or "obj"))
            .Order(StringComparer.Ordinal)
            .Select(p => Path.Combine(root, p))
            .ToList();
    }
}