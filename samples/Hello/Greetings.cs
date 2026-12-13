using Toaba.Functions;

namespace Hello;

public static class Greetings
{
    [Function("hello")]
    public static string Hello(string name, FunctionContext context)
    {
        context.Log($"Greeting {name}");
        return $"Hello {name}, you are player {context.PlayerId}";
    }
}
