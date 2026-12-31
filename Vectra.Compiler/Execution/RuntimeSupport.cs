// ReSharper disable InconsistentNaming

using Vectra.Compiler.Ast;
using Vectra.Compiler.Semantics;

namespace Vectra.Compiler.Execution;

public interface IProgramIO
{
    void Write(string text);
    string? ReadLine();
}

public sealed class ConsoleIO : IProgramIO
{
    public void Write(string text) => Console.Out.Write(text);
    public string? ReadLine() => Console.In.ReadLine();
}

public static class RuntimeDiagnosticCodes
{
    public const string DivisionByZero = "VEC3001";
    public const string NullReference = "VEC3002";
    public const string CallDepthExceeded = "VEC3003";
    public const string MissingReturn = "VEC3004";
    public const string InstanceMemberInStaticContext = "VEC3005";
    public const string IntegerOverflow = "VEC3006";
    public const string ConversionOutOfRange = "VEC3007";
    public const string NoEntryPoint = "VEC3100";
    public const string AmbiguousEntryPoint = "VEC3101";
    public const string InvalidEntryPoint = "VEC3102";
    public const string InternalError = "VEC3999";
    public const string InvalidBodyThis = "VEC3008";
}

public sealed record RunResult(int ExitCode, Diagnostic? Error)
{
    public bool Success => Error is null;
}

internal sealed class RuntimeError : Exception
{
    public RuntimeError(string code, Span span, string message) : base(message)
    {
        Code = code;
        Span = span;
    }
    
    public string Code { get; }
    public Span Span { get; }
}

internal sealed class ObjectInstance
{
    public ObjectInstance(ClassSymbol cls) => Class = cls;
    public ClassSymbol Class { get; }
    public Dictionary<DataMemberSymbol, object?> Members { get; } = new();
}

internal enum Flow
{
    Normal,
    Break,
    Continue,
    Return
}

internal sealed class Frame
{
    public Frame(ObjectInstance? self) => This = self;
    public ObjectInstance? This { get; }
    public Dictionary<TypedSymbol, object?> Locals { get; } = new();
    public object? ReturnValue { get; set; }
}