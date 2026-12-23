using Antlr4.Runtime;

namespace Vectra.Compiler;

public enum DiagnosticSeverity
{
    Error,
    Warning
}

/// <summary>
/// Line is 1-based. Column is 0-based (as ANTLR reports it); renderers should add 1 for display.
/// </summary>
public sealed record Diagnostic(
    string Code,
    int Line,
    int Column,
    int Length,
    string Message,
    DiagnosticSeverity Severity);

public static class DiagnosticCodes
{
    public const string UnterminatedString = "VEC0001";
    public const string UnexpectedCharacter = "VEC0002";
    public const string SyntaxError = "VEC1001";
    public const string DuplicateModifier = "VEC1002";
    public const string InvalidAssignmentTarget = "VEC1003";
    public const string UnsupportedLiteralSuffix = "VEC1004";
    public const string LiteralOutOfRange = "VEC1005";
    public const string InvalidEscapeSequence = "VEC1006";
}

public sealed record ParseResult(
    VectraParser.ProgramContext? Tree,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool Success => Tree is not null && Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);
}

public static class TreeCompiler
{
    public static ParseResult Compile(string source)
    {
        var lexer = new VectraLexer(CharStreams.fromString(source));
        lexer.RemoveErrorListeners();

        var tokens = new CommonTokenStream(lexer);
        tokens.Fill();

        var diagnostics = new List<Diagnostic>();
        foreach (var token in tokens.GetTokens())
        {
            switch (token.Type)
            {
                case VectraLexer.UNTERMINATED_STRING:
                    diagnostics.Add(new(DiagnosticCodes.UnterminatedString, token.Line, token.Column, LengthOf(token), "Unterminated string literal.", DiagnosticSeverity.Error));
                    break;
                case VectraLexer.ERROR_CHAR:
                    diagnostics.Add(new(DiagnosticCodes.UnexpectedCharacter, token.Line, token.Column, LengthOf(token), $"Unexpected character '{token.Text}'.", DiagnosticSeverity.Error));
                    break;
            }
        }

        if (diagnostics.Count > 0)
            return new(null, diagnostics);

        var parser = new VectraParser(tokens);
        parser.RemoveErrorListeners();
        var listener = new CollectingErrorListener();
        parser.AddErrorListener(listener);

        var tree = parser.program();

        var ordered = listener.Diagnostics
            .OrderBy(d => d.Line)
            .ThenBy(d => d.Column)
            .ToList();

        return new(ordered.Count == 0 ? tree : null, ordered);
    }

    internal static int LengthOf(IToken token) => Math.Max(1, token.StopIndex - token.StartIndex + 1);
}

internal sealed class CollectingErrorListener : BaseErrorListener
{
    public List<Diagnostic> Diagnostics { get; } = [];

    public override void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol, int line,
        int charPositionInLine, string msg, RecognitionException e)
    {
        var length = offendingSymbol is null ? 1 : TreeCompiler.LengthOf(offendingSymbol);
        Diagnostics.Add(new(DiagnosticCodes.SyntaxError, line, charPositionInLine, length, msg, DiagnosticSeverity.Error));
    }
}