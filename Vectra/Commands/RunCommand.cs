using Spectre.Console;
using Spectre.Console.Cli;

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
        return 0;
    }
}