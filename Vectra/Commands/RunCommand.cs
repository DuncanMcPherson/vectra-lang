using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using Vectra.Cli;
using Vectra.Compiler;
using Vectra.Compiler.Execution;
using Vectra.Compiler.Semantics;

namespace Vectra.Commands;

public class RunCommand : BaseCommand<RunCommand.Settings>
{
    public class Settings : BaseSettings
    {
        [CommandArgument(0, "<FILE>")] public string File { get; init; } = string.Empty;
        [CommandOption("--ast")]
        [Description("Pretty prints the AST before execution")]
        public bool Ast { get; init; }

        public override ValidationResult Validate()
        {
            return System.IO.File.Exists(File) ? ValidationResult.Success() : ValidationResult.Error($"File not found: {File}");
        }
    }

    public RunCommand(IAnsiConsole console) : base(console)
    {
    }

    // TODO: Branch on file type:
    // *.vec: Single-file program
    // *.vmod: Single-module program
    // *.vpkg: Multi-module program
    public override int Execute(CommandContext context, Settings settings, CancellationToken ct)
    {
        var src = File.ReadAllText(settings.File);
        var renderer = new DiagnosticRenderer(Console, settings.File, src);
        var res = TreeCompiler.Compile(src);
        if (!res.Success)
        {
            renderer.RenderAll(res.Diagnostics);

            return 1;
        }

        var diagnostics = new List<Diagnostic>();
        var ast = AstBuilder.Build(res.Tree!, diagnostics);

        renderer.RenderAll(diagnostics);

        if (settings.Ast)
        {
            var printer = new AstPrinter(Console);
            printer.Print(ast);
            return 0;
        }
        
        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            return 1;

        var semantic = SemanticAnalyzer.Analyze(ast);
        renderer.RenderAll(semantic.Diagnostics);
        if (!semantic.Success)
            return 1;

        var run = new Interpreter(semantic.Model, new ConsoleIO()).Run();
        if (run.Error is not null)
            renderer.Render(run.Error);
        return run.ExitCode;
    }
}