namespace Toaba.Functions;

/// <summary>
/// Fails the call with your own error code, for example
/// <c>throw new FunctionException("already_claimed", "The reward was already claimed", 409)</c>.
/// Callers receive it as <c>{"error": code, "message": message}</c> with that status. The status
/// must be 4xx and the code can't start with <c>function_</c>; otherwise the call fails with
/// <c>function_failed</c>.
/// </summary>
public sealed class FunctionException(string code, string message, int status = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}
