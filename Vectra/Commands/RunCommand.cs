using Spectre.Console;
using Spectre.Console.Cli;
using Vectra.Compiler;

namespace Vectra.Commands;

public class RunCommand : BaseCommand<RunCommand.Settings>
{
    public class Settings : BaseSettings
    {
        [CommandArgument(0, "<FILE>")] public string File { get; init; } = string.Empty;

        public override ValidationResult Validate()
        {
            return System.IO.File.Exists(File) ? ValidationResult.Success() : ValidationResult.Error($"File not found: {File}");
        }
    }

    public RunCommand(IAnsiConsole console) : base(console)
    {
    }

    public override int Execute(CommandContext context, Settings settings, CancellationToken ct)
    {
        var src = File.ReadAllText(settings.File);
        var res = TreeCompiler.Compile(src);
        if (!res.Success)
        {
            foreach (var resDiagnostic in res.Diagnostics)
            {
                var (level, color) = resDiagnostic.Severity switch
                {
                    DiagnosticSeverity.Error => ("ERROR", "red"),
                    DiagnosticSeverity.Warning => ("WARN", "ffa500"),
                    _ => ("INFO", "white")
                };

                var message =
                    $"[{color}][[{level}]][/]: {Markup.Escape(resDiagnostic.Message)} ({resDiagnostic.Line}:{resDiagnostic.Column})";
                Console.MarkupLine(message);
            }

            return 1;
        }

        var diagnostics = new List<Diagnostic>();
        var ast = AstBuilder.Build(res.Tree!, diagnostics);

        foreach (var diag in diagnostics)
        {
            var (level, color) = diag.Severity switch
            {
                DiagnosticSeverity.Error => ("ERROR", "red"),
                DiagnosticSeverity.Warning => ("WARN", "ffa500"),
                _ => ("INFO", "white")
            };

            var message =
                $"[{color}][[{level}]] [[{diag.Code}]][/]: {Markup.Escape(diag.Message)} ({diag.Line}:{diag.Column})";
            Console.MarkupLine(message);
        }
        return 0;
    }
}