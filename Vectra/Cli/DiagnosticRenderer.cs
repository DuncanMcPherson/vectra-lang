using Spectre.Console;
using Vectra.Compiler;

namespace Vectra.Cli;

/// <summary>
/// Renders diagnostics with the offending source line and an underline
/// </summary>
public sealed class DiagnosticRenderer
{
    private readonly IAnsiConsole _console;
    private readonly string _path;
    private readonly string[] _lines;

    public DiagnosticRenderer(IAnsiConsole console, string path, string source)
    {
        _console = console;
        _path = path;
        _lines = source.ReplaceLineEndings("\n").Split("\n");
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
        _console.MarkupLine($"{margin}[grey]-->[/] {Markup.Escape(_path)}:{d.Line}:{d.Column + 1}");

        if (d.Line < 1 || d.Line > _lines.Length)
            return;
        var line = _lines[d.Line - 1].Replace('\t', ' ');
        var length = Math.Max(1, Math.Min(d.Length, line.Length - d.Column));
        
        _console.MarkupLine($"{margin} [grey]|[/]");
        _console.MarkupLine($"[grey]{gutter} |[/] {Markup.Escape(line)}");
        _console.MarkupLine($"{margin} [grey]|[/] {new string(' ', d.Column)}[bold {color}]{new string('^', length)}[/]");
        _console.WriteLine();
    }
}