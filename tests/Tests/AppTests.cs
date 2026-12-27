using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Web;

namespace Tests;

public class ReaderTests
{
    const string Form = "INSTALL SOLAR PANELS ON ROOF OF PRINCIPAL BUILDING. ROOF TYPE: SLOPED (2:12 TO 5:12). INVERTER OUTPUT: 13.3 KW. ARRAY OUTPUT: 15.99 KW.   INCLUDES 10 KWH ENERGY STORAGE SYSTEM.  LOCATION: ROOFTOP.";

    [Fact] public void Reads_the_city_form() => Assert.Equal(new SystemDetails(15.99, 13.3, 10, "Sloped", null), DescriptionReader.Read(Form));
    [Theory]
    [InlineData("INSTALLATION OF 17 SOLAR PANELS (4.08 KW) ON THE ROOF", 4.08)]
    [InlineData("SOLAR ARRAY 1,250 KW ON ROOF", 1250.0)]
    [InlineData("REPLACE 5 KW WITH 7 KW SOLAR ARRAY", null)]          // two sizes: do not guess
    [InlineData("SOLAR PANELS WITH 13.5 KWH BATTERY", null)]          // battery energy is not panel size
    [InlineData("SOLAR PANEL PERMIT.  ERECT A PHOTOVOLTAIC ARRAY ON THE ROOF", null)]
    public void Reads_older_text_only_when_it_is_clear(string text, double? kw) => Assert.Equal(kw, DescriptionReader.Read(text).ArrayKw);
    [Theory]
    [InlineData("INVERTER OUTPUT: 0.405 KW. ARRAY OUTPUT: 0.07424 KW.", true)]
    [InlineData("INVERTER OUTPUT: 10 KW. ARRAY OUTPUT: 100 KW.", true)]
    [InlineData("INVERTER OUTPUT: 0 KW. ARRAY OUTPUT: 7 KW.", true)]
    [InlineData("INVERTER OUTPUT: 10 KW. ARRAY OUTPUT: 14.96 KW.", false)]
    [InlineData("INVERTER OUTPUT: 11.5 KW. ARRAY OUTPUT: 2.7 KW.", false)]
    public void Flags_sizes_that_look_mistyped(string text, bool flagged) => Assert.Equal(flagged, DescriptionReader.Read(text).SizeWarning != null);
}

public class UnitTests
{
    [Fact]
    public void Says_what_the_size_probably_was_but_keeps_the_original()
    {
        var d = DescriptionReader.Read("INVERTER OUTPUT: 6.96 KW. ARRAY OUTPUT: 0.00984 KW.");
        Assert.Equal(0.00984, d.ArrayKw);
        Assert.Contains("9.84 kW", d.SizeWarning);
    }

    [Fact]
    public void Batteries_are_compared_within_each_year()
    {
        List<StatRow> Rows(int year, int n, int days, double? battery) => [.. Enumerable.Repeat(new StatRow(year, "", days, 7, 6, battery, null), n)];
        // Faster with a battery in both years, although pooling the years would say the opposite.
        var s = Stats.Build([.. Rows(2025, 500, 7, null), .. Rows(2025, 60, 4, 10), .. Rows(2026, 60, 13, null), .. Rows(2026, 500, 8, 10)]);
        Assert.All(s.Batteries, b => Assert.True(b.MedianDaysWith < b.MedianDaysWithout));
        Assert.Equal(2, s.Batteries.Count);
    }
}

/// <summary>The real app on an in-memory database, with the city's API replaced by a fixed answer.</summary>
public class App : WebApplicationFactory<Program>
{
    readonly SqliteConnection connection = new("Data Source=:memory:");
    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        connection.Open();
        b.ConfigureServices(s => { s.AddDbContext<Db>(o => o.UseSqlite(connection)); s.AddSingleton<DbContextOptions<Db>>(new DbContextOptionsBuilder<Db>().UseSqlite(connection).Options); });
    }
    protected override void Dispose(bool disposing) { base.Dispose(disposing); connection.Dispose(); }

    public async Task<ImportResult> Import(params string[] rows)
    {
        using var scope = Services.CreateScope();
        return await new Importer(scope.ServiceProvider.GetRequiredService<Db>(), new HttpClient(new Fixed("[" + string.Join(",", rows) + "]"))).RunAsync();
    }
    class Fixed(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
    }
    public static string Row(string id, string text = "INVERTER OUTPUT: 6 KW. ARRAY OUTPUT: 7 KW.", string applied = "2025-03-01", string issued = "2025-03-11", string status = "ACTIVE") =>
        JsonSerializer.Serialize(new { id, permit_ = "B" + id, permit_status = status, permit_type = "PERMIT - EASY PERMIT PROCESS", application_start_date = applied, issue_date = issued, work_description = text, reported_cost = "10000" });
}

public class ApiTests : IDisposable
{
    readonly App app = new();
    public void Dispose() => app.Dispose();
    async Task<JsonElement> Get(string url) => await app.CreateClient().GetFromJsonAsync<JsonElement>(url);

    [Fact]
    public async Task Importing_twice_adds_nothing_and_updates_what_changed()
    {
        Assert.Equal(new ImportResult(2, 2, 0, 0), await app.Import(App.Row("1"), App.Row("2")));
        Assert.Equal(new ImportResult(2, 0, 0, 0), await app.Import(App.Row("1"), App.Row("2")));
        Assert.Equal(new ImportResult(2, 0, 1, 0), await app.Import(App.Row("1", status: "COMPLETE"), App.Row("2")));
        Assert.Equal("COMPLETE", (await Get("/api/permits/1")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_permit_issued_before_it_was_requested_is_skipped() =>
        Assert.Equal(new ImportResult(1, 0, 0, 1), await app.Import(App.Row("1", applied: "2025-03-11", issued: "2025-03-01")));

    [Fact]
    public async Task Filters_sorts_and_pages()
    {
        await app.Import(App.Row("1"), App.Row("2", "INVERTER OUTPUT: 10 KW. ARRAY OUTPUT: 12 KW. INCLUDES 10 KWH ENERGY STORAGE SYSTEM."), App.Row("3", issued: "2026-01-05"));
        Assert.Equal(1, (await Get("/api/permits?battery=true")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Get("/api/permits?year=2026")).GetProperty("total").GetInt32());
        Assert.Equal("2", (await Get("/api/permits?sort=largest")).GetProperty("items")[0].GetProperty("id").GetString());
        var second = await Get("/api/permits?size=2&page=2");
        Assert.Equal((3, 1), (second.GetProperty("total").GetInt32(), second.GetProperty("items").GetArrayLength()));
        Assert.Equal(HttpStatusCode.BadRequest, (await app.CreateClient().GetAsync("/api/permits?sort=price")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.CreateClient().GetAsync("/api/permits?page=0")).StatusCode);
    }

    [Fact]
    public async Task Notes_are_checked_saved_and_survive_the_next_import()
    {
        await app.Import(App.Row("1"));
        var http = app.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/permits/1/notes", new { text = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync("/api/permits/9/notes", new { text = "hello" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/permits/1/notes", new { text = "Call the inspector" })).StatusCode);
        await app.Import(App.Row("1", status: "COMPLETE"));
        Assert.Equal("Call the inspector", (await Get("/api/permits/1")).GetProperty("notes")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Stats_use_the_middle_value()
    {
        await app.Import(App.Row("1", issued: "2025-03-02"), App.Row("2", issued: "2025-03-04"), App.Row("3", issued: "2025-06-01"));
        Assert.Equal(3, (await Get("/api/stats")).GetProperty("years")[0].GetProperty("medianDays").GetDouble());
    }
}
