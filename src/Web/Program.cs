using Microsoft.EntityFrameworkCore;
using Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Permits") ?? "Data Source=permits.db"));
builder.Services.AddHttpClient<Importer>(c => c.Timeout = TimeSpan.FromMinutes(2));
builder.Services.AddProblemDetails();
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();
    if (args.Contains("--import"))
    {
        Console.WriteLine(await scope.ServiceProvider.GetRequiredService<Importer>().RunAsync());
        return;
    }
}

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/permits", async (Db db, string? q, int? year, double? minKw, double? maxKw, bool? battery, bool? warning, string? sort, int page = 1, int size = 25) =>
{
    if (page < 1 || size is < 1 or > 100) return Results.Problem("page starts at 1 and size is 1 to 100", statusCode: 400);
    var p = Filter(db.Permits.AsNoTracking(), q, year, minKw, maxKw, battery, warning);
    p = sort switch
    {
        null or "newest" => p.OrderByDescending(x => x.Issued).ThenBy(x => x.Id),
        "largest" => p.OrderByDescending(x => x.ArrayKw).ThenBy(x => x.Id),
        "slowest" => p.OrderByDescending(x => x.DaysToIssue).ThenBy(x => x.Id),
        _ => null!
    };
    if (p is null) return Results.Problem("sort is newest, largest or slowest", statusCode: 400);
    var total = await p.CountAsync();
    var items = await p.Skip((page - 1) * size).Take(size)
        .Select(x => new { x.Id, x.Number, x.Status, x.Type, x.Issued, x.DaysToIssue, x.ArrayKw, x.BatteryKwh, x.SizeWarning, notes = x.Notes.Count }).ToListAsync();
    return Results.Ok(new { total, page, size, items });
});

app.MapGet("/api/permits/{id}", async (Db db, string id) =>
    await db.Permits.AsNoTracking().Include(p => p.Notes.OrderByDescending(n => n.Id)).FirstOrDefaultAsync(p => p.Id == id) is { } p ? Results.Ok(p) : Results.NotFound());

app.MapPost("/api/permits/{id}/notes", async (Db db, string id, NewNote body) =>
{
    var text = body.Text?.Trim() ?? "";
    if (text.Length is 0 or > 500) return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = ["A note needs 1 to 500 characters"] });
    if (!await db.Permits.AnyAsync(p => p.Id == id)) return Results.NotFound();
    var note = new Note { PermitId = id, Text = text, Created = DateTime.UtcNow };
    db.Notes.Add(note);
    await db.SaveChangesAsync();
    return Results.Created($"/api/permits/{id}", note);
});

app.MapGet("/api/stats", async (Db db) => Stats.Build(await db.Permits.AsNoTracking()
    .Select(p => new StatRow(p.Issued.Year, p.Type, p.DaysToIssue, p.ArrayKw, p.InverterKw, p.BatteryKwh, p.SizeWarning)).ToListAsync()));

app.Run();

static IQueryable<Permit> Filter(IQueryable<Permit> p, string? q, int? year, double? minKw, double? maxKw, bool? battery, bool? warning)
{
    if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToUpper(); p = p.Where(x => x.Description.ToUpper().Contains(t) || x.Number.Contains(t)); }
    if (year is { } y) { DateOnly from = new(Math.Clamp(y, 1, 9998), 1, 1), to = from.AddYears(1); p = p.Where(x => x.Issued >= from && x.Issued < to); }
    if (minKw is { } lo) p = p.Where(x => x.ArrayKw >= lo);
    if (maxKw is { } hi) p = p.Where(x => x.ArrayKw <= hi);
    if (battery is { } b) p = p.Where(x => (x.BatteryKwh != null) == b);
    if (warning is { } w) p = p.Where(x => (x.SizeWarning != null) == w);
    return p;
}

public record NewNote(string? Text);
public partial class Program;
