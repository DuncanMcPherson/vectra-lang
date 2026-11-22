using Antlr4.Runtime;

namespace Vectra.Compiler;

public sealed class CompilationResult
{
    public IReadOnlyList<Diagnostic> Diagnostics { get; init; } = [];
    public bool Success => Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);
}

public sealed record Diagnostic(int Line, int Column, string Message, DiagnosticSeverity Severity);

public enum DiagnosticSeverity { Error, Warning }

public static class Compiler
{
    public static CompilationResult Compile(string source)
    {
        var input = CharStreams.fromString(source);
        var lexer = new VectraLexer(input);
        var tokens = new CommonTokenStream(lexer);
        var parser = new VectraParser(tokens);

        var errorListener = new CollectingErrorListener();
        lexer.RemoveErrorListeners();
        // lexer.AddErrorListener(errorListener);
        parser.RemoveErrorListeners();
        parser.AddErrorListener(errorListener);

        var tree = parser.program();
        return new CompilationResult
        {
            Diagnostics = errorListener.Diagnostics
        };
    }
}

internal sealed class CollectingErrorListener : BaseErrorListener
{
    public List<Diagnostic> Diagnostics { get; } = [];

    public override void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol,
        int line, int charPositionInLine, string msg, RecognitionException e)
    {
        Diagnostics.Add(new Diagnostic(line, charPositionInLine, msg, DiagnosticSeverity.Error));
    }
}