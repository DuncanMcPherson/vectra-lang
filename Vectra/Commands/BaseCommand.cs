using Spectre.Console;
using Spectre.Console.Cli;

namespace Vectra.Commands;

public abstract class BaseSettings : CommandSettings
{
    [CommandOption("-v|--verbose")]
    protected bool Verbose { get; set; }
}

public abstract class BaseCommand<TSettings> : Command<TSettings>
    where TSettings : BaseSettings
{
    protected IAnsiConsole Console { get; }

    protected BaseCommand(IAnsiConsole console) => Console = console;
}

public abstract class BaseAsyncCommand<TSettings> : AsyncCommand<TSettings>
    where TSettings : BaseSettings
{
    protected IAnsiConsole Console { get; }
    protected BaseAsyncCommand(IAnsiConsole console) => Console = console;
}