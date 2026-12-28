using Spectre.Console;
using Vectra.Compiler;

namespace Vectra.Cli;

/// <summary>
/// Renders diagnostics with the offending source line and an underline
/// </summary>
public sealed class DiagnosticRenderer
{
    private readonly IAnsiConsole _console;
    private readonly Dictionary<string, string[]> _sources = new();

    public DiagnosticRenderer(IAnsiConsole console)
    {
        _console = console;
    }

    public void AddSource(string path, string source)
    {
        if (_sources.ContainsKey(path))
            return;
        var lines = source.ReplaceLineEndings("\n").Split("\n");
        _sources.Add(path, lines);
    }

    public void RenderAll(IEnumerable<Diagnostic> diagnostics)
    {
        foreach (var diag in diagnostics)
            Render(diag);
    }

    public void Render(Diagnostic d)
    {
        var (color, label) = d.Severity == DiagnosticSeverity.Error ? ("red", "error") : ("yellow", "warning");
        var gutter = d.Line.ToString();
        var margin = new string(' ', gutter.Length);
        _console.MarkupLine($"[bold {color}]{label}[/] [grey]{d.Code}[/]: {Markup.Escape(d.Message)}");
        if (string.IsNullOrEmpty(d.Path))
            return;
        _console.MarkupLine($"{margin}[grey]-->[/] {Markup.Escape(d.Path)}:{d.Line}:{d.Column + 1}");

        if (!_sources.TryGetValue(d.Path, out var source) || d.Line < 1 || d.Line > source.Length)
            return;
        var line = source[d.Line - 1].Replace('\t', ' ');
        var length = Math.Max(1, Math.Min(d.Length, line.Length - d.Column));
        
        _console.MarkupLine($"{margin} [grey]|[/]");
        _console.MarkupLine($"[grey]{gutter} |[/] {Markup.Escape(line)}");
        _console.MarkupLine($"{margin} [grey]|[/] {new string(' ', d.Column)}[bold {color}]{new string('^', length)}[/]");
        _console.WriteLine();
    }
}