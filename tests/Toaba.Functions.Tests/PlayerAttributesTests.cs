namespace Toaba.Functions.Tests;

public class PlayerAttributesTests
{
    static readonly PlayerAttributes Attributes = new(new Dictionary<string, object>
    {
        ["vip"] = true,
        ["banned"] = false,
        ["tier"] = "gold",
        ["level"] = 3,
    });

    [Fact]
    public void Reads_each_kind()
    {
        Assert.True(Attributes.GetBoolean("vip"));
        Assert.False(Attributes.GetBoolean("banned"));
        Assert.Equal("gold", Attributes.GetString("tier"));
        Assert.Equal(3, Attributes.GetDouble("level"));
    }

    [Fact]
    public void Reads_an_attribute_not_set_or_of_another_kind_as_false_or_null()
    {
        Assert.All(["missing", "tier", "level"], name => Assert.False(Attributes.GetBoolean(name)));
        Assert.All(["missing", "vip", "level"], name => Assert.Null(Attributes.GetString(name)));
        Assert.All(["missing", "vip", "tier"], name => Assert.Null(Attributes.GetDouble(name)));
    }

    [Fact]
    public void Refuses_a_value_that_isnt_a_bool_a_string_or_a_number()
    {
        var error = Assert.Throws<ArgumentException>(() => new PlayerAttributes(new Dictionary<string, object> { ["since"] = DateTime.UtcNow }));

        Assert.Contains("since", error.Message);
    }

    [Fact]
    public void Prints_as_json()
    {
        Assert.Equal("""{"vip":true,"banned":false,"tier":"gold","level":3}""", Attributes.ToString());
        Assert.Equal("{}", PlayerAttributes.None.ToString());
    }

    [Fact]
    public void A_context_has_none_unless_given_them()
    {
        var context = new FunctionContext { AppId = "app", OrgId = "org", PlayerId = "player", Function = "f", RequestId = "request" };

        Assert.Same(PlayerAttributes.None, context.PlayerAttributes);
    }
}
