using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using GameDefinitions;
using Toaba.Functions.Hosting;
using StoredRecord = (long Template, string Key, System.ReadOnlyMemory<byte> Data, System.DateTimeOffset CreateTime, System.DateTimeOffset UpdateTime);

namespace Toaba.Functions.Tests;

public class PlayerRecordsTests
{
    static readonly DateTimeOffset Start = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset Earlier = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Adds_finds_lists_by_creation_and_removes_records()
    {
        var state = new PlayerState();
        var added = Enumerable.Range(1, 50).Select(level => state.Add(new OwnedUnit { Level = level })).ToList();

        Assert.Equal(added, state.All<OwnedUnit>());
        Assert.All(added, unit => Assert.Matches("^[0-9a-f]{32}$", unit.Key));
        Assert.Equal((1, 0, (DateTimeOffset?)null), (added[0].Level, added[0].Boosts.Count, added[0].CreateTime));
        Assert.Same(added[3], state.Find<OwnedUnit>(added[3].Key!));
        Assert.True(state.TryFind<OwnedUnit>(added[3].Key!, out var found) && found == added[3]);

        Assert.True(state.Remove(added[3]));
        Assert.False(state.Remove(added[3]));
        Assert.False(state.Remove(new OwnedUnit()));
        Assert.False(new PlayerState().Remove(added[4]));
        Assert.False(state.TryFind<OwnedUnit>(added[3].Key!, out _));
        var error = Assert.Throws<ToabaException>(() => state.Find<OwnedUnit>(added[3].Key!));
        Assert.Equal((ErrorCodes.NotFound, 404, $"The player has no OwnedUnit record with key {added[3].Key}."), (error.Code, error.Status, error.Message));

        foreach (var unit in state.All<OwnedUnit>())
            state.Remove(unit);
        Assert.Empty(state.All<OwnedUnit>());
        Assert.Empty(HostedState.RecordChanges(state));
    }

    [Fact]
    public void A_removed_record_can_be_added_again()
    {
        var state = Hosted(
            Stored(31, "a", """{"l3v3l0id":2,"b0o5t0id":[]}"""), Stored(31, "b", """{"l3v3l0id":2,"b0o5t0id":[]}"""), Stored(31, "c", """{"l3v3l0id":2,"b0o5t0id":[]}"""));
        var a = state.Find<OwnedUnit>("a");
        var b = state.Find<OwnedUnit>("b");
        var c = state.Find<OwnedUnit>("c");

        Assert.True(state.Remove(a));
        Assert.Same(a, state.Add(a));
        Assert.True(state.Remove(b));
        state.Add(b, "b");
        b.Level = 3;
        Assert.True(state.Remove(c));
        state.Add(c, "c");

        Assert.Equal(
            [(31L, "a", null), (31L, "b", """{"l3v3l0id":3,"b0o5t0id":[]}"""), (31L, a.Key!, """{"l3v3l0id":2,"b0o5t0id":[]}""")],
            Changes(state));
        Assert.Equal([a, c, b], state.All<OwnedUnit>().OrderBy(unit => unit.Level).ThenBy(unit => unit.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void A_change_by_property_by_list_or_by_a_replaced_component_is_written()
    {
        var state = Hosted(
            Stored(31, "a", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[{"b5n4m3q2":5}]}"""),
            Stored(31, "b", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[{"b5n4m3q2":5}]}"""),
            Stored(31, "c", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[{"b5n4m3q2":5}]}"""),
            Stored(31, "d", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[{"b5n4m3q2":5}]}"""));

        state.Find<OwnedUnit>("a").Level += 1;
        state.Find<OwnedUnit>("b").Boosts.Add(new Stats { Hp = 3 });
        var c = state.Find<OwnedUnit>("c");
        c.Boosts[0] = c.Boosts[0] with { Hp = 9 };
        var d = state.Find<OwnedUnit>("d");

        Assert.Equal((40L, (DateTimeOffset?)Earlier, (DateTimeOffset?)Earlier), (d.Unit.Number, d.CreateTime, d.UpdateTime));
        Assert.Equal(
            [
                (31L, "a", """{"u4n1t0id":40,"l3v3l0id":3,"b0o5t0id":[{"b5n4m3q2":5}]}"""),
                (31L, "b", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[{"b5n4m3q2":5},{"b5n4m3q2":3}]}"""),
                (31L, "c", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[{"b5n4m3q2":9}]}"""),
            ],
            Changes(state));
    }

    [Fact]
    public void Records_the_call_doesnt_ask_for_are_never_read_and_those_it_reads_unchanged_arent_written()
    {
        var state = Hosted(
            Stored(31, "a", """{ "b0o5t0id": [ {"b5n4m3q2": 5} ], "l3v3l0id": 2 }"""),
            Stored(31, "z", "not json"),
            Stored(32, "", "not json"),
            Stored(99, "x", "not json"));

        Assert.Equal(2, state.Find<OwnedUnit>("a").Level);
        Assert.False(state.TryFind<OwnedUnit>("y", out _));
        state.Add(new OwnedUnit(), "b");

        Assert.Equal([(31L, "b", """{"l3v3l0id":1,"b0o5t0id":[]}""")], Changes(state));
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => state.Find<OwnedUnit>("z"));
    }

    [Fact]
    public void A_singleton_reads_as_its_defaults_and_is_written_once_it_differs()
    {
        var state = new PlayerState();
        var preferences = state.Get<Preferences>();

        Assert.Equal((true, "en", (DateTimeOffset?)null), (preferences.Music, preferences.Language, preferences.CreateTime));
        Assert.Same(preferences, state.Get<Preferences>());
        Assert.Empty(Changes(state));
        preferences.Music = false;
        Assert.Equal([(32L, "", """{"m0u5i0id":false,"l4n6u0id":"en","p1t2a3g4":[]}""")], Changes(state));
        preferences.Music = true;
        Assert.Empty(Changes(state));

        var stored = Hosted(Stored(32, "", """{"m0u5i0id":false,"l4n6u0id":"pt"}""")).Get<Preferences>();
        Assert.Equal((false, "pt", (DateTimeOffset?)Earlier), (stored.Music, stored.Language, stored.UpdateTime));
    }

    [Fact]
    public void A_record_is_at_most_16384_bytes()
    {
        // {"m0u5i0id":true,"l4n6u0id":"","p1t2a3g4":[]} is 45 bytes.
        var state = new PlayerState();
        state.Get<Preferences>().Language = new string('a', 16384 - 45);
        Assert.Equal(16384, Changes(state).Single().Data!.Length);

        state.Get<Preferences>().Language += "é";

        var error = Assert.Throws<ToabaException>(() => HostedState.RecordChanges(state));
        Assert.Equal((ErrorCodes.RecordLimitExceeded, 409), (error.Code, error.Status));
        Assert.Equal("The Preferences record is 16386 bytes, over the limit of 16384 bytes per record.", error.Message);
    }

    [Fact]
    public void A_player_has_at_most_1000_records()
    {
        var state = Hosted([.. Enumerable.Range(0, 999).Select(i => Stored(99, $"k{i}", "{}"))]);
        state.Add(new OwnedUnit());
        Assert.Single(HostedState.RecordChanges(state));

        state.Add(new OwnedUnit());

        var error = Assert.Throws<ToabaException>(() => HostedState.RecordChanges(state));
        Assert.Equal((ErrorCodes.RecordLimitExceeded, 409), (error.Code, error.Status));
        Assert.Equal("Writing OwnedUnit records would give the player 1001 records, over the limit of 1000.", error.Message);
        state.Remove(state.All<OwnedUnit>()[0]);
        Assert.Single(HostedState.RecordChanges(state));
    }

    [Fact]
    public void A_players_records_are_at_most_262144_bytes_in_all()
    {
        // {"m0u5i0id":false,"l4n6u0id":"en","p1t2a3g4":[]} is 48 bytes.
        var state = Hosted([.. Enumerable.Range(0, 15).Select(i => Stored(99, $"k{i}", Filler(16384))), Stored(99, "last", Filler(262144 - 15 * 16384 - 48))]);
        state.Get<Preferences>().Music = false;
        Assert.Single(HostedState.RecordChanges(state));

        state.Get<Preferences>().Language = "enx";

        var error = Assert.Throws<ToabaException>(() => HostedState.RecordChanges(state));
        Assert.Equal((ErrorCodes.RecordLimitExceeded, 409), (error.Code, error.Status));
        Assert.Equal("Writing Preferences records would give the player 262145 bytes of records, over the limit of 262144 in all.", error.Message);
    }

    [Fact]
    public void A_given_key_is_1_to_64_letters_digits_underscores_or_dashes_and_new_to_the_player()
    {
        var state = Hosted(Stored(31, "taken", """{"l3v3l0id":1,"b0o5t0id":[]}"""));

        foreach (var key in new[] { "", new string('a', 65), "with space", "é", "a.b" })
            Assert.Throws<ArgumentException>(() => state.Add(new OwnedUnit(), key));
        Assert.Equal("Abc_09-z", state.Add(new OwnedUnit(), "Abc_09-z").Key);
        Assert.NotNull(state.Add(new OwnedUnit(), new string('a', 64)));
        Assert.Contains("already", Assert.Throws<ArgumentException>(() => state.Add(new OwnedUnit(), "Abc_09-z")).Message);
        Assert.Contains("already", Assert.Throws<ArgumentException>(() => state.Add(new OwnedUnit(), "taken")).Message);
        var unit = state.Add(new OwnedUnit());
        Assert.Contains("already", Assert.Throws<ArgumentException>(() => state.Add(unit)).Message);
    }

    [Fact]
    public async Task Every_parameter_type_is_written_and_read_back()
    {
        using var folder = Deploys.Deploy();
        using var run = TestGameData.Use(await folder.LoadAsync());
        var first = new PlayerState(Start);
        var gear = new Gear { Unit = GameData.Get<Unit>(40), Rarity = Rarity.Rare, Stats = new Stats { Hp = 2 }, Levels = [3], Write_ = 4, Cost = new Collectibles((GameData.Get<Shard>(21), 6)) };
        first.Add(new Everything
        {
            Name = "Sír",
            Count = -7,
            Weight = 0.1,
            Active = true,
            At = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567),
            Wait = TimeSpan.FromSeconds(90),
            Rarity = Rarity.Rare,
            Note = "n",
            Extra = 8,
            Speed = 2.5,
            Born = new DateTime(2025, 5, 6, 0, 0, 0, DateTimeKind.Utc),
            Unit = GameData.Get<Unit>(41),
            Reward = new Collectibles((GameData.Get<Currency>(20), 100), (GameData.Get<Shard>(21), 1)),
            Bonus = new Stats { Hp = 5 },
            Names = ["a", "b"],
            Counts = [1, 2],
            Weights = [1e16, 5],
            Flags = [true],
            Times = [new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)],
            Durations = [TimeSpan.FromMinutes(1)],
            Rarities = [Rarity.Common, 0],
            Units = [GameData.Get<Unit>(40)],
            Rewards = [new Collectibles((GameData.Get<Shard>(21), int.MaxValue)), new Collectibles()],
            Gears = [gear],
        }, "all");
        var json = Changes(first).Single().Data!;
        Assert.Equal(
            """{"n1a2m3e4":"Sír","c1o2u3n4":-7,"w1e2i3g4":0.1,"a1c2t3i4":true,"a1t2t3i4":"2026-01-02T03:04:05.1234567Z","w1a2i3t4":90,"r1a2r3i4":"r4r3r4r3","n1o2t3e4":"n","e1x2t3r4":8,"s1p2e3e4":2.5,"b1o2r3n4":"2025-05-06T00:00:00Z","f1a2c3t4":1.5,"s1i2n3c4":"2026-01-01T00:00:00Z","c1o2o3l4":30,"t1i2e3r4":"c0mm0n01","u1n2i3t4":41,"r1e2w3a4":[{"collectible":20,"quantity":100},{"collectible":21,"quantity":1}],"b1o2n3u4":{"b5n4m3q2":5},"s1t2a3t4":{"b5n4m3q2":0},"l1t2x3t4":["a","b"],"l1i2n3t4":[1,2],"l1d2e3c4":[10000000000000000.0,5.0],"l1b2o3o4":[true],"l1t2i3m4":["2026-01-01T00:00:00Z"],"l1d2u3r4":[60],"l1c2h3o4":["c0mm0n01",null],"l1r2e3f4":[40],"l1o2w3n4":[[{"collectible":21,"quantity":2147483647}],[]],"l1g2e3a4":[{"g1u2n3i4":40,"g1r2a3r4":"r4r3r4r3","g1s2t3a4":{"b5n4m3q2":2},"g1l2v3l4":[3],"g1w2r3t4":4,"g1c2o3s4":[{"collectible":21,"quantity":6}]}]}""",
            json);

        var stored = Hosted(Stored(33, "all", json));
        var read = stored.Find<Everything>("all");

        Assert.Equal(("Sír", -7, 0.1, true, Rarity.Rare, Rarity.Common), (read.Name, read.Count, read.Weight, read.Active, read.Rarity, read.Tier));
        Assert.Equal((new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567), TimeSpan.FromSeconds(90), (DateTime?)new DateTime(2025, 5, 6, 0, 0, 0, DateTimeKind.Utc)),
            (read.At, read.Wait, read.Born));
        Assert.Equal(("n", (int?)8, (double?)2.5, 1.5, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), TimeSpan.FromSeconds(30)),
            (read.Note, read.Extra, read.Speed, read.Factor, read.Since, read.Cooldown));
        Assert.Same(GameData.Get<Unit>(41), read.Unit.Value);
        Assert.Equal(new Collectibles((GameData.Get<Currency>(20), 100), (GameData.Get<Shard>(21), 1)), read.Reward);
        Assert.Equal((new Stats { Hp = 5 }, new Stats()), (read.Bonus, read.Stats));
        Assert.Equal(["a", "b"], read.Names);
        Assert.Equal([1, 2], read.Counts);
        Assert.Equal([1e16, 5], read.Weights);
        Assert.Equal([true], read.Flags);
        Assert.Equal([new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)], read.Times);
        Assert.Equal([TimeSpan.FromMinutes(1)], read.Durations);
        Assert.Equal([Rarity.Common, 0], read.Rarities);
        Assert.Same(GameData.Get<Unit>(40), read.Units.Single().Value);
        Assert.Equal(new Collectibles((GameData.Get<Shard>(21), int.MaxValue)), read.Rewards[0]);
        Assert.Equal((2, 0), (read.Rewards.Count, read.Rewards[1].Count));
        var readGear = read.Gears.Single();
        Assert.Equal((40L, Rarity.Rare, new Stats { Hp = 2 }, 4), (readGear.Unit.Number, readGear.Rarity, readGear.Stats, readGear.Write_));
        Assert.Equal([3], readGear.Levels);
        Assert.Equal(new Collectibles((GameData.Get<Shard>(21), 6)), readGear.Cost);
        Assert.Empty(Changes(stored));
    }

    [Fact]
    public void A_new_instance_writes_the_same_as_one_read_from_an_empty_row()
    {
        Assert.Equal(Json(w => OwnedUnit.Write(OwnedUnit.Read(GameDataRow.Empty), w)), Json(w => OwnedUnit.Write(new OwnedUnit(), w)));
        Assert.Equal(Json(w => Preferences.Write(Preferences.Read(GameDataRow.Empty), w)), Json(w => Preferences.Write(new Preferences(), w)));
        Assert.Equal(Json(w => Everything.Write(Everything.Read(GameDataRow.Empty), w)), Json(w => Everything.Write(new Everything(), w)));
        Assert.Equal(Json(w => Stats.Write(Stats.Read(GameDataRow.Empty), w)), Json(w => Stats.Write(new Stats(), w)));
        Assert.Equal(Json(w => Gear.Write(Gear.Read(GameDataRow.Empty), w)), Json(w => Gear.Write(new Gear(), w)));
    }

    [Fact]
    public async Task A_reference_is_set_from_a_document_typed_as_an_interface()
    {
        using var folder = Deploys.Deploy();
        using var run = TestGameData.Use(await folder.LoadAsync());
        ICollectible shard = GameData.Get<Shard>(21);

        var reference = Ref<ICollectible>.Of(shard);

        Assert.Equal(21, reference.Number);
        Assert.Same(shard, reference.Value);
        Assert.Equal(0, Ref<ICollectible>.Of(null).Number);
    }

    [Theory]
    [InlineData("😀", "\"😀\"")]
    [InlineData("中文", "\"中文\"")]
    [InlineData("\u007f\u2028\u2029/<>&'+é", "\"\u007f\u2028\u2029/<>&'+é\"")]
    [InlineData("a\"b\\c", "\"a\\\"b\\\\c\"")]
    [InlineData("\b\t\n\f\r", "\"\\b\\t\\n\\f\\r\"")]
    [InlineData("\u0001\u001f\u000b", "\"\\u0001\\u001F\\u000B\"")]
    public void Text_is_escaped_as_the_server_escapes_it(string value, string written)
    {
        Assert.Equal(Encoding.UTF8.GetBytes($$"""{"t":{{written}}}"""), Encoding.UTF8.GetBytes(Json(w => w.Text("t", value))));
    }

    // The server stores a decimal as Erlang's shortest form, which is never longer than this library's.
    [Theory]
    [InlineData(0.1, "0.1", "0.1")]
    [InlineData(5.0, "5.0", "5.0")]
    [InlineData(-0.0, "-0.0", "-0.0")]
    [InlineData(1200.0, "1200.0", "1.2e3")]
    [InlineData(1e16, "10000000000000000.0", "1.0e16")]
    [InlineData(1e21, "1.0e21", "1.0e21")]
    [InlineData(1e-5, "1.0e-5", "1.0e-5")]
    [InlineData(5e-324, "5.0e-324", "5.0e-324")]
    [InlineData(double.MaxValue, "1.7976931348623157e308", "1.7976931348623157e308")]
    [InlineData(123456789.125, "123456789.125", "123456789.125")]
    [InlineData(0.1 + 0.2, "0.30000000000000004", "0.30000000000000004")]
    public void A_decimal_is_never_shorter_than_the_servers_form(double value, string written, string server)
    {
        var json = Json(w => w.Decimal("d", value));

        Assert.Equal($$"""{"d":{{written}}}""", json);
        Assert.True(written.Length >= server.Length);
        Assert.Equal(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(Read(json).Value("d").Decimal()!.Value));
    }

    [Fact]
    public void Every_decimal_reads_back_as_written_whatever_the_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var random = new Random(7);
            for (var i = 0; i < 5000; i++)
            {
                var value = BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue));
                if (double.IsFinite(value))
                    Assert.Equal(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(Read(Json(w => w.Decimal("d", value))).Value("d").Decimal()!.Value));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void A_value_that_cant_be_stored_fails_naming_the_record_and_parameter()
    {
        var cases = new (Action<Everything> Set, string Parameter, string Held)[]
        {
            (record => record.Name = "a\0b", "n1a2m3e4", "a NUL character"),
            (record => record.Names = ["ok", "\uD800x"], "l1t2x3t4", "half of a surrogate pair"),
            (record => record.Name = "x\uDE00", "n1a2m3e4", "half of a surrogate pair"),
            (record => record.Name = "x\uD800", "n1a2m3e4", "half of a surrogate pair"),
            (record => record.Weight = double.NaN, "w1e2i3g4", "NaN or an infinity"),
            (record => record.Reward = new Collectibles((new Collectible(20), int.MaxValue + 1L)), "r1e2w3a4", "a quantity over 2147483647"),
            (record => record.Weights = [1, double.PositiveInfinity], "l1d2e3c4", "NaN or an infinity"),
        };
        foreach (var (set, parameter, held) in cases)
        {
            var state = new PlayerState();
            set(state.Add(new Everything()));

            var error = Assert.Throws<ToabaException>(() => HostedState.RecordChanges(state));

            Assert.Equal((ErrorCodes.RecordUnwritable, $"The Everything record's parameter {parameter} holds {held}, which can't be stored."), (error.Code, error.Message));
        }
    }

    [Fact]
    public void A_record_written_by_an_older_class_reads_its_new_parameters_as_their_defaults()
    {
        var state = Hosted(Stored(31, "a", """{"u4n1t0id":40}"""));

        var unit = state.Find<OwnedUnit>("a");

        Assert.Equal((40L, 1, 0), (unit.Unit.Number, unit.Level, unit.Boosts.Count));
        Assert.Empty(Changes(state));
    }

    [Fact]
    public void A_parameter_the_class_doesnt_know_is_kept_until_the_record_changes()
    {
        var state = Hosted(Stored(31, "a", """{"u4n1t0id":40,"l3v3l0id":2,"b0o5t0id":[],"n3w0p4id":"newer"}"""));

        var unit = state.Find<OwnedUnit>("a");
        Assert.Empty(Changes(state));
        unit.Level = 3;

        Assert.Equal([(31L, "a", """{"u4n1t0id":40,"l3v3l0id":3,"b0o5t0id":[]}""")], Changes(state));
    }

    [Fact]
    public void A_later_call_in_a_test_finds_the_records_as_stored()
    {
        var first = new PlayerState(Earlier);
        var key = first.Add(new OwnedUnit { Level = 4 }).Key!;
        first.Get<Preferences>().Language = "pt";

        var later = first.At(Start);

        var unit = later.Find<OwnedUnit>(key);
        Assert.Equal((4, (DateTimeOffset?)Earlier, (DateTimeOffset?)Earlier), (unit.Level, unit.CreateTime, unit.UpdateTime));
        Assert.Equal("pt", later.Get<Preferences>().Language);
        Assert.Empty(HostedState.RecordChanges(later));
        unit.Level = 5;
        var kept = later.At(Start).Find<OwnedUnit>(key);
        Assert.Equal((Earlier, Start), (kept.CreateTime, kept.UpdateTime));
    }

    [Fact]
    public void A_host_on_the_previous_level_still_runs_a_call()
    {
        var state = HostedState.Create(Start, 0, [(41, 5)], [(new PlayerCounter(14, 0), 3, Earlier, null)]);
        state.Counter(new PlayerCounter(14, 0)).Increment();
        state.Add(new OwnedUnit(), "a");

        Assert.Equal([(new PlayerCounter(14, 0), 4L)], HostedState.CounterChanges(state));
        Assert.Equal(5, state.Quantity(new Collectible(41)));
        Assert.Equal([(31L, "a", """{"l3v3l0id":1,"b0o5t0id":[]}""")], Changes(state));
        Assert.Empty(HostedState.RecordChanges(HostedState.Create(Start, [], [])));
    }


    static StoredRecord Stored(long template, string key, string json) => (template, key, Encoding.UTF8.GetBytes(json), Earlier, Earlier);

    static PlayerState Hosted(params StoredRecord[] records) => HostedState.Create(Start, 0, [], [], records);

    static string Json(Action<RecordWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            write(new RecordWriter(json));
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    static GameDataRow Read(string json) => GameDataReader.RecordReader().ReadOne(Encoding.UTF8.GetBytes(json));

    static string Filler(int bytes) => $$"""{"x":"{{new string('a', bytes - 8)}}"}""";

    static List<(long Template, string Key, string? Data)> Changes(PlayerState state) =>
        [.. HostedState.RecordChanges(state).Select(change => (change.Template, change.Key, change.Data is null ? null : Encoding.UTF8.GetString(change.Data)))];
}
