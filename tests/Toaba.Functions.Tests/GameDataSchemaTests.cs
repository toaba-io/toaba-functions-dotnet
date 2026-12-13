using GameDefinitions;

namespace Toaba.Functions.Tests;

[CollectionDefinition(DisableParallelization = true)]
public class Registration;

// Registering changes what every test reads, so these run alone and register the sample again.
[Collection(typeof(Registration))]
public class GameDataSchemaTests
{
    [Fact]
    public void Refuses_code_of_another_format_or_reading_a_template_twice()
    {
        try
        {
            Assert.Contains("format 2", Assert.Throws<ArgumentException>(() => GameDataSchema.Register("production", "", 2)).Message);
            Assert.Contains("template 2 twice", Assert.Throws<ArgumentException>(() => GameDataSchema.Register("production", "", 1,
                GameDataType.Document<Hero>(2, "Hero", Hero.Read), GameDataType.Document<Marker>(2, "Marker", Marker.Read))).Message);
        }
        finally
        {
            GameDataSchema_.Register_();
        }
    }
}
