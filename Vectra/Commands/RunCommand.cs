using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using Vectra.Cli;
using Vectra.Compiler;
using Vectra.Compiler.Ast;
using Vectra.Compiler.Execution;
using Vectra.Compiler.Loaders;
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
        var fileExtension = Path.GetExtension(settings.File);

        return fileExtension switch
        {
            ".vec" => RunSingleFile(settings.File, settings.Ast),
            ".vmod" => RunModule(settings.File, settings.Ast),
            _ => UnknownFileType(fileExtension)
        };
    }

    private int RunModule(string path, bool printAst)
    {
        var module = ModuleLoader.LoadModule(path);
        var renderer = new DiagnosticRenderer(Console);

        List<CompilationUnit> files = [];
        List<Diagnostic> errors = [];
        bool succeededParse = true;

        foreach (var file in module.Sources)
        {
            if (!File.Exists(file))
            {
                renderer.Render(new("VEC0000", 0, 0, 0, $"Specified file '{file}' not found.", file,
                    DiagnosticSeverity.Error));
                continue;
            }
            
            renderer.AddSource(file, File.ReadAllText(file));

            var parsed = TreeCompiler.Compile(file);
            if (!parsed.Success)
            {
                errors.AddRange(parsed.Diagnostics);
                succeededParse = false;
                continue;
            }

            var diagnostics = new List<Diagnostic>();
            var ast = AstBuilder.Build(parsed.Tree!, diagnostics, file);
            files.Add(ast);
            errors.AddRange(diagnostics);
        }

        if (errors.Count > 0 || !succeededParse)
        {
            renderer.RenderAll(errors);
            return 1;
        }

        if (printAst)
        {
            var printer = new AstPrinter(Console);
            foreach (var file in files)
            {
                printer.Print(file);
            }

            return 0;
        }

        var semantic = SemanticAnalyzer.Analyze(files);
        if (!semantic.Success)
        {
            renderer.RenderAll(semantic.Diagnostics);
            return 1;
        }
        
        var run = new Interpreter(semantic.Model, new ConsoleIO()).Run();
        if (run.Error is not null)
            renderer.Render(run.Error);
        return run.ExitCode;
    }

    private int RunSingleFile(string path, bool printAst)
    {
        var renderer = new DiagnosticRenderer(Console);
        renderer.AddSource(path, File.ReadAllText(path));
        var res = TreeCompiler.Compile(path);
        if (!res.Success)
        {
            renderer.RenderAll(res.Diagnostics);

            return 1;
        }

        var diagnostics = new List<Diagnostic>();
        var ast = AstBuilder.Build(res.Tree!, diagnostics, path);

        renderer.RenderAll(diagnostics);

        if (printAst)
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

    private int UnknownFileType(string fileType)
    {
        Console.MarkupLine($"[red bold]error: [/] Unknown file extension '{fileType}'");
        return 1;
    }
}