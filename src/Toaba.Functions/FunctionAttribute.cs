namespace Toaba.Functions;

/// <summary>Marks a method as a function, served at <c>/{name}</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FunctionAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
