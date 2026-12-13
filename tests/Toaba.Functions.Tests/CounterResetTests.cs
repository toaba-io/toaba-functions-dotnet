using System.Text.Json;
using Toaba.Functions.Hosting;

namespace Toaba.Functions.Tests;

public class CounterResetTests
{
    static readonly PlayerCounter Daily = new(14, 0);
    static readonly PlayerCounter Weekly = new(11, 3);
    static readonly PlayerCounter Monthly = new(12, 0);
    static readonly PlayerCounter Forever = new(13, 0);
    static readonly PlayerCounter UnknownUnit = new(15, 0);
    static readonly PlayerCounter Missing = new(16, 0);
    static readonly PlayerCounter NoPeriod = new(17, 0);
    static readonly PlayerCounter OffsetAnchor = new(18, 0);
    static readonly DateTimeOffset Start = Time("2026-12-13T10:00:00Z");
    static readonly DateTimeOffset Earlier = Time("2026-12-12T09:00:00Z");

    [Theory]
    [InlineData("minute", 15, "2026-01-01T00:00:00", "2026-12-13T10:07:00Z", 0, "2026-12-13T10:15:00Z")]
    [InlineData("hour", 5, "2026-01-01T00:00:00", "2026-01-01T23:00:00Z", 0, "2026-01-02T01:00:00Z")]
    [InlineData("hour", 5, "2026-01-01T00:00:00", "2026-01-01T23:00:00Z", -720, "2026-01-02T03:00:00Z")]
    [InlineData("day", 1, "2026-01-05T00:00:00", "2026-12-13T10:00:00Z", 840, "2026-12-14T10:00:00Z")]
    [InlineData("day", 7, "2026-01-04T00:00:00", "2026-12-13T10:00:00Z", 0, "2026-12-20T00:00:00Z")]
    [InlineData("day", 5, "2026-01-01T00:00:00", "2026-01-31T06:00:00Z", 0, "2026-02-05T00:00:00Z")]
    [InlineData("month", 1, "2026-01-01T00:00:00", "2026-12-31T23:00:00Z", 0, "2027-01-01T00:00:00Z")]
    [InlineData("month", 1, "2026-01-31T00:00:00", "2026-02-10T00:00:00Z", 0, "2026-02-28T00:00:00Z")]
    [InlineData("month", 1, "2026-01-31T00:00:00", "2026-02-28T00:00:00Z", 0, "2026-03-31T00:00:00Z")]
    [InlineData("month", 3, "2026-01-15T06:00:00", "2026-05-01T00:00:00Z", 0, "2026-07-15T06:00:00Z")]
    [InlineData("hour", 5, "2026-01-01T00:00:00", "2025-12-31T18:00:00Z", 0, "2025-12-31T19:00:00Z")]
    [InlineData("month", 1, "2026-01-31T00:00:00", "2025-11-30T12:00:00Z", 0, "2025-12-31T00:00:00Z")]
    [InlineData("month", 3, "2026-01-15T06:00:00", "2025-09-01T00:00:00Z", 0, "2025-10-15T06:00:00Z")]
    [InlineData("hour", 5, "2026-01-01T00:00:00", "2025-12-31T23:30:00Z", 0, "2026-01-01T00:00:00Z")]
    [InlineData("hour", 5, "2026-01-01T00:00:00", "2025-12-31T19:00:00Z", 0, "2026-01-01T00:00:00Z")]
    [InlineData("month", 2, "2026-01-31T00:00:00", "2025-11-15T00:00:00Z", 0, "2025-11-30T00:00:00Z")]
    public void A_value_lapses_at_the_first_boundary_strictly_after_the_start_time(
        string unit, int every, string anchor, string start, int offset, string expireTime)
    {
        var reset = CounterReset.Read(JsonSerializer.SerializeToElement(new { unit, every, anchor }))!;

        Assert.Equal(Time(expireTime), reset.ExpireTime(Time(start), TimeSpan.FromMinutes(offset)));
    }

    [Fact]
    public void A_boundary_beyond_the_calendar_gives_no_expire_time()
    {
        foreach (var unit in new[] { "day", "month" })
            Assert.Null(CounterReset.Read(JsonSerializer.SerializeToElement(new { unit, every = int.MaxValue, anchor = "2026-01-01T00:00:00" }))!
                .ExpireTime(Start, TimeSpan.Zero));
        Assert.Null(new CounterReset(TimeSpan.TicksPerDay, 1, new DateTime(2026, 1, 1)).ExpireTime(DateTimeOffset.MaxValue, TimeSpan.FromHours(14)));
    }

    [Theory]
    [InlineData("\"day\"")]
    [InlineData("""{"unit": "day", "every": 1.5, "anchor": "2026-01-05T00:00:00"}""")]
    [InlineData("""{"unit": "day", "every": "1", "anchor": "2026-01-05T00:00:00"}""")]
    [InlineData("""{"unit": "day", "every": 1}""")]
    public void Doesnt_read_a_reset_of_another_shape(string reset)
    {
        Assert.Null(CounterReset.Read(JsonDocument.Parse(reset).RootElement));
    }

    [Fact]
    public void A_call_with_many_stored_counters_changes_the_one_it_sets()
    {
        var state = HostedState.Create(Start, 0, [],
            [.. Enumerable.Range(1, 2000).Select(number => (new PlayerCounter(number, 0), (long)number, (DateTimeOffset?)Earlier, (DateTimeOffset?)null))]);

        state.Counter(new PlayerCounter(1500, 0)).Increment();

        Assert.Equal(1999, state.Counter(new PlayerCounter(1999, 0)).Value);
        Assert.Equal([(new PlayerCounter(1500, 0), 1501L)], HostedState.CounterChanges(state));
    }

    [Fact]
    public async Task The_host_reads_each_changed_counters_expire_time_after_the_run()
    {
        using var folder = Resets();
        var snapshot = await folder.LoadAsync();
        var state = HostedState.Create(Start, 60, [], []);

        using (TestGameData.Use(snapshot))
            foreach (var counter in new[] { Daily, Weekly, Monthly, Forever, Missing, Missing })
                state.Counter(counter).Increment();

        Assert.Equal(
            [
                (Daily, 1L, Time("2026-12-13T23:00:00Z")),
                (Weekly, 1L, Time("2026-12-13T23:00:00Z")),
                (Monthly, 1L, Time("2026-12-31T23:00:00Z")),
                (Forever, 1L, null),
                (Missing, 2L, null),
            ],
            HostedState.CounterChanges(state).Select(change => (change.Counter, change.Value, state.Counter(change.Counter).ExpireTime)));
    }

    [Fact]
    public async Task Setting_a_counter_whose_reset_this_version_cant_read_fails_and_reading_it_works()
    {
        var warnings = new List<string>();
        using var folder = Resets();
        using var run = TestGameData.Use(await folder.LoadAsync(warnings));
        var later = Time("2026-12-20T00:00:00Z");
        var state = HostedState.Create(Start, 0, [], [(UnknownUnit, 3, Earlier, later), (NoPeriod, 4, Earlier, Start)]);

        foreach (var counter in new[] { UnknownUnit, NoPeriod, OffsetAnchor })
        {
            var error = Assert.Throws<ToabaException>(() => state.Counter(counter).Increment());
            Assert.Equal((ErrorCodes.CounterResetUnsupported, 500), (error.Code, error.Status));
            Assert.Equal($"Counter {counter.Number}'s reset isn't supported by the version of Toaba.Functions these functions were deployed with. Deploy them again.", error.Message);
        }

        Assert.Equal((3L, (DateTimeOffset?)later), (state.Counter(UnknownUnit).Value, state.Counter(UnknownUnit).ExpireTime));
        Assert.Equal((0L, (DateTimeOffset?)null), (state.Counter(NoPeriod).Value, state.Counter(NoPeriod).ExpireTime));
        Assert.Empty(HostedState.CounterChanges(state));
        Assert.Equal(
            [
                """Game data counter 15 resets by {"unit":"week","every":1,"anchor":"2026-01-05T00:00:00"}, which this version of Toaba.Functions can't read: setting it fails.""",
                """Game data counter 17 resets by {"unit":"day","every":0,"anchor":"2026-01-05T00:00:00"}, which this version of Toaba.Functions can't read: setting it fails.""",
                """Game data counter 18 resets by {"unit":"day","every":1,"anchor":"2026-01-05T00:00:00Z"}, which this version of Toaba.Functions can't read: setting it fails.""",
            ],
            warnings);
    }

    [Fact]
    public void A_value_whose_expire_time_is_the_start_time_has_lapsed()
    {
        var state = HostedState.Create(Start, 0, [], [(Daily, 3, Earlier, Start), (Weekly, 4, Earlier, Start.AddTicks(1))]);

        var (lapsed, held) = (state.Counter(Daily), state.Counter(Weekly));

        Assert.Equal((0L, Earlier, (DateTimeOffset?)null), (lapsed.Value, lapsed.UpdateTime, lapsed.ExpireTime));
        Assert.Equal((4L, Earlier, (DateTimeOffset?)Start.AddTicks(1)), (held.Value, held.UpdateTime, held.ExpireTime));
        Assert.Empty(HostedState.CounterChanges(state));
    }

    [Fact]
    public async Task Incrementing_a_lapsed_counter_starts_from_0_with_the_next_expire_time()
    {
        using var folder = Resets();
        using var run = TestGameData.Use(await folder.LoadAsync());
        var state = HostedState.Create(Start, 0, [], [(Daily, 3, Earlier, Time("2026-12-13T00:00:00Z"))]);
        var daily = state.Counter(Daily);

        daily.Increment(1);
        Assert.Equal((1L, Start, (DateTimeOffset?)Time("2026-12-14T00:00:00Z")), (daily.Value, daily.UpdateTime, daily.ExpireTime));
        daily.Increment();

        Assert.Equal((2L, (DateTimeOffset?)Time("2026-12-14T00:00:00Z")), (daily.Value, daily.ExpireTime));
        Assert.Equal([(Daily, 2L)], HostedState.CounterChanges(state));
    }

    [Fact]
    public async Task A_write_replaces_a_stored_expire_time_still_to_come()
    {
        using var folder = Resets();
        using var run = TestGameData.Use(await folder.LoadAsync());
        var later = Time("2027-01-01T00:00:00Z");
        var state = HostedState.Create(Start, 0, [], [(Weekly, 4, Earlier, later), (Forever, 5, Earlier, later)]);

        state.Counter(Weekly).Set(7);
        state.Counter(Forever).Increment();

        Assert.Equal((7L, (DateTimeOffset?)Time("2026-12-14T00:00:00Z")), (state.Counter(Weekly).Value, state.Counter(Weekly).ExpireTime));
        Assert.Equal((6L, (DateTimeOffset?)null), (state.Counter(Forever).Value, state.Counter(Forever).ExpireTime));
    }

    [Fact]
    public void A_state_without_expire_times_never_lapses()
    {
        var state = HostedState.Create(Time("2099-01-01T00:00:00Z"), [], [(Daily, 3, Earlier)]);

        Assert.Equal((3L, Earlier, (DateTimeOffset?)null), (state.Counter(Daily).Value, state.Counter(Daily).UpdateTime, state.Counter(Daily).ExpireTime));
    }

    [Fact]
    public void Without_game_data_counters_never_lapse()
    {
        var state = new PlayerState(Start);
        state.Counter(Daily).Set(2);

        using (GameData.Use(null))
            state.Counter(Weekly).Set(2);

        Assert.Equal([null, null], new[] { Daily, Weekly }.Select(counter => state.Counter(counter).ExpireTime));
    }

    [Fact]
    public void Setting_a_counter_fails_when_the_game_data_couldnt_be_loaded()
    {
        var state = HostedState.Create(Start, 0, [], [(Daily, 3, Earlier, null)]);

        using (HostedGameData.Use(null, "deploy"))
        {
            var error = Assert.Throws<ToabaException>(() => state.Counter(Daily).Increment());
            Assert.Equal((ErrorCodes.GameDataUnavailable, 503), (error.Code, error.Status));
        }
        Assert.Equal((3L, Earlier), (state.Counter(Daily).Value, state.Counter(Daily).UpdateTime));
        Assert.Empty(HostedState.CounterChanges(state));
    }

    [Fact]
    public async Task A_test_sets_the_time_and_offset_and_sees_the_value_lapse_in_a_later_call()
    {
        using var folder = Resets();
        using var run = TestGameData.Use(await folder.LoadAsync());
        var first = new PlayerState(Time("2026-12-14T22:30:00Z"), 120);
        first.Counter(Daily).Increment();

        var sameDay = first.At(Time("2026-12-15T21:59:59Z"));
        var nextDay = first.At(Time("2026-12-15T22:00:00Z"));

        Assert.Equal((1L, (DateTimeOffset?)Time("2026-12-15T22:00:00Z")), (first.Counter(Daily).Value, first.Counter(Daily).ExpireTime));
        Assert.Equal(1, sameDay.Counter(Daily).Value);
        Assert.Equal((0L, (DateTimeOffset?)null), (nextDay.Counter(Daily).Value, nextDay.Counter(Daily).ExpireTime));
    }

    [Fact]
    public void Refuses_an_offset_beyond_minus_12_and_plus_14_hours()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerState(Start, -721));
        Assert.Throws<ArgumentOutOfRangeException>(() => HostedState.Create(Start, 841, [], []));
    }

    static DeployFolder Resets()
    {
        var folder = new DeployFolder();
        folder.Deploy("c1", [], counters:
        [
            (14, new { unit = "day", every = 1, anchor = "2026-01-05T00:00:00" }),
            (11, new { unit = "day", every = 7, anchor = "2026-01-05T00:00:00" }),
            (12, new { unit = "month", every = 1, anchor = "2026-01-01T00:00:00" }),
            (13, null),
            (15, new { unit = "week", every = 1, anchor = "2026-01-05T00:00:00" }),
            (17, new { unit = "day", every = 0, anchor = "2026-01-05T00:00:00" }),
            (18, new { unit = "day", every = 1, anchor = "2026-01-05T00:00:00Z" }),
        ]);
        return folder;
    }

    static DateTimeOffset Time(string time) => DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture);
}
