using System.Text.Json;

namespace Toaba.Functions;

/// <summary>The attributes the studio set on the player's account. A function reads them but can't set them.</summary>
public sealed class PlayerAttributes
{
    internal static readonly PlayerAttributes None = new([]);

    readonly JsonElement values;

    /// <summary>Attributes read from a JSON object, such as <c>{"vip":true}</c>.</summary>
    public PlayerAttributes(JsonElement values) => this.values = values;

    /// <summary>For tests: attributes with these values, each a bool, a string or a number.</summary>
    public PlayerAttributes(Dictionary<string, object> values) : this(JsonSerializer.SerializeToElement(Checked(values))) { }

    /// <summary>True when the attribute is true; false when it is false, another kind or not set.</summary>
    public bool GetBoolean(string name) => Get(name) is { ValueKind: JsonValueKind.True };

    /// <summary>The attribute's text; null when it is another kind or not set.</summary>
    public string? GetString(string name) => Get(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    /// <summary>The attribute's number; null when it is another kind or not set.</summary>
    public double? GetDouble(string name) => Get(name) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;

    /// <summary>The attributes as JSON, such as <c>{"vip":true}</c>; <c>{}</c> when there are none.</summary>
    public override string ToString() => values.GetRawText();

    JsonElement? Get(string name) => values.TryGetProperty(name, out var value) ? value : null;

    static Dictionary<string, object> Checked(Dictionary<string, object> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (name, value) in values)
            if (value is not (bool or string or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal))
                throw new ArgumentException($"The attribute {name} isn't a bool, a string or a number.", nameof(values));
        return values;
    }
}
