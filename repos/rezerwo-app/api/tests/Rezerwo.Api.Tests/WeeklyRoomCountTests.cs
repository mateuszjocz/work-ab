using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class WeeklyRoomCountTests
{
    // Monday 2026-11-30 05:30Z: Warsaw 06:30 (week from 2026-11-30 05:00Z),
    // Lisbon 05:30, i.e. before 06:00, so the week started 2026-11-23 06:00Z.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-30T05:30:00Z");

    private static async Task<ApiFactory> Arrange()
    {
        var app = new ApiFactory();
        app.Clock.AdjustTime(Now);
        using (app.CreateClient()) { }
        var db = app.Services.GetRequiredService<Db>();
        await using var c = db.Open();
        await c.ExecuteAsync("DELETE FROM bookings");
        // Warsaw, room 1
        await Insert(c, 1, "2026-11-30T05:00:00Z", "confirmed"); // Monday 06:00 local: start, included
        await Insert(c, 1, "2026-12-07T05:00:00Z", "confirmed"); // next Monday 06:00: excluded
        await Insert(c, 1, "2026-12-01T09:00:00Z", "cancelled"); // cancelled: excluded
        await Insert(c, 1, "2026-11-30T04:00:00Z", "confirmed", hours: 2); // overlaps only: excluded
        await Insert(c, 1, "2026-11-30T04:59:00Z", "confirmed", hours: 1); // one minute early: excluded
        // Warsaw, room 2
        await Insert(c, 2, "2026-12-06T22:00:00Z", "confirmed"); // Sunday 23:00 local: included
        await Insert(c, 2, "2026-12-07T04:59:00Z", "confirmed"); // Monday 05:59 local: included
        // Lisbon, room 7
        await Insert(c, 7, "2026-11-23T06:00:00Z", "confirmed"); // Monday 06:00 local: included
        await Insert(c, 7, "2026-11-30T05:00:00Z", "confirmed"); // Monday 05:00 (before 06:00): included
        await Insert(c, 7, "2026-11-30T06:00:00Z", "confirmed"); // Monday 06:00: next week, excluded
        await Insert(c, 7, "2026-11-23T05:59:00Z", "confirmed"); // previous week: excluded
        // Lisbon, room 8 only cancelled
        await Insert(c, 8, "2026-11-25T10:00:00Z", "cancelled");
        // inactive room 6 must stay hidden
        await Insert(c, 6, "2026-12-01T09:00:00Z", "confirmed");
        return app;
    }

    private static Task Insert(
        Microsoft.Data.Sqlite.SqliteConnection c,
        int room,
        string start,
        string status,
        int hours = 1
    )
    {
        var s = DateTimeOffset.Parse(start).UtcDateTime;
        return c.ExecuteAsync(
            "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                + "starts_at_utc,ends_at_utc,status,cost_minor,cancellation_fee_minor,created_at_utc) "
                + "VALUES(@room,1,1,'t',1,@s,@e,@status,100,0,@created)",
            new { room, s, e = s.AddHours(hours), status, created = s.AddDays(-2) }
        );
    }

    private static async Task<Dictionary<int, int>> Counts(ApiFactory app, string path)
    {
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", "1");
        var rooms = await client.GetFromJsonAsync<JsonElement[]>(path);
        return rooms!.ToDictionary(
            r => r.GetProperty("id").GetInt32(),
            r =>
            {
                var v = r.GetProperty("weekly_booking_count");
                Assert.That(v.ValueKind, Is.EqualTo(JsonValueKind.Number));
                return v.GetInt32();
            }
        );
    }

    [Test]
    public async Task Counts_confirmed_bookings_per_office_finance_week()
    {
        using var app = await Arrange();
        var counts = await Counts(app, "/rooms");
        Assert.That(
            counts,
            Is.EquivalentTo(
                new Dictionary<int, int>
                {
                    [1] = 1, [2] = 2, [3] = 0, [4] = 0, [5] = 0,
                    [7] = 2, [8] = 0, [9] = 0,
                }
            )
        );
    }

    [Test]
    public async Task Office_filter_keeps_counts()
    {
        using var app = await Arrange();
        var counts = await Counts(app, "/rooms?officeId=2");
        Assert.That(
            counts,
            Is.EquivalentTo(new Dictionary<int, int> { [7] = 2, [8] = 0, [9] = 0 })
        );
    }

    [Test]
    public async Task Equipment_filter_is_case_insensitive_and_keeps_counts()
    {
        using var app = await Arrange();
        var counts = await Counts(app, "/rooms?equipment=TABLICA");
        Assert.That(
            counts,
            Is.EquivalentTo(new Dictionary<int, int> { [1] = 1, [2] = 2, [3] = 0, [8] = 0 })
        );
    }

    [Test]
    public async Task Week_rolls_over_at_monday_0600_local()
    {
        using var app = await Arrange();
        // Lisbon now 06:00 Monday: new week starts, only the 06:00 booking counts.
        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-11-30T06:00:00Z"));
        var counts = await Counts(app, "/rooms?officeId=2");
        Assert.That(counts[7], Is.EqualTo(1));
    }

    [Test]
    public async Task Other_routes_do_not_expose_the_count()
    {
        using var app = await Arrange();
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", "1");
        Assert.That(await client.GetStringAsync("/offices"), Does.Not.Contain("weekly_booking_count"));
        Assert.That(
            await client.GetStringAsync("/rooms/1/availability?date=2026-11-30"),
            Does.Not.Contain("weekly_booking_count")
        );
    }
}
