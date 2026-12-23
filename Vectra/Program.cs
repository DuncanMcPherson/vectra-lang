using Spectre.Console.Cli;
using Vectra.Commands;

var app = new CommandApp();

app.Configure(config =>
{
    config.SetApplicationName("vecc");

    config.AddCommand<RunCommand>("run")
        .WithDescription("Runs a Vectra program using the built in interpreter");
    
#if DEBUG
    config.PropagateExceptions();
    config.ValidateExamples();
#endif
});

return await app.RunAsync(args);