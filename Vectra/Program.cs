using System.Reflection;
using Spectre.Console.Cli;
using Vectra.Commands;

var app = new CommandApp();

app.Configure(config =>
{
    config.SetApplicationName("vecc");
    var version =
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split("+")[0] ?? "unknown";
    config.SetApplicationVersion(version);

    config.AddCommand<RunCommand>("run")
        .WithDescription("Runs a Vectra program using the built in interpreter");
    
#if DEBUG
    config.PropagateExceptions();
    config.ValidateExamples();
#endif
});

return await app.RunAsync(args);