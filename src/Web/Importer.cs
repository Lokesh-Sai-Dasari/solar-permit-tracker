using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Web;

public record ImportResult(int Read, int Added, int Changed, int Skipped);

/// <summary>Copies Chicago's solar permits from the city's open-data API. Running it again only applies what changed.</summary>
public class Importer(Db db, HttpClient http)
{
    // Owner and applicant names are public in the source, but this app has no use for them, so they are never requested.
    const string Url = "https://data.cityofchicago.org/resource/ydr8-5enu.json?$select=id,permit_,permit_status,permit_type,application_start_date,issue_date,processing_time,work_description,community_area,reported_cost"
        + "&$where=upper(work_description) like '%25SOLAR%25' AND (upper(work_description) like '%25PANEL%25' OR upper(work_description) like '%25PHOTOVOLTAIC%25' OR upper(work_description) like '%25ARRAY%25')&$order=id";

    public async Task<ImportResult> RunAsync(int pageSize = 5000, CancellationToken stop = default)
    {
        int read = 0, added = 0, changed = 0, skipped = 0;
        for (var offset = 0; ; offset += pageSize)
        {
            using var page = JsonDocument.Parse(await http.GetStringAsync($"{Url}&$limit={pageSize}&$offset={offset}", stop));
            var rows = page.RootElement.EnumerateArray().ToList();
            var ids = rows.Select(r => Text(r, "id")).ToList();
            var known = await db.Permits.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, stop);
            foreach (var row in rows)
            {
                read++;
                if (Map(row) is not { } fresh) { skipped++; continue; }
                if (!known.TryGetValue(fresh.Id, out var old)) { db.Permits.Add(fresh); known[fresh.Id] = fresh; added++; continue; }
                db.Entry(old).CurrentValues.SetValues(fresh); // notes live in their own table, so staff notes survive an import
                if (db.Entry(old).State == EntityState.Modified) changed++;
            }
            await db.SaveChangesAsync(stop);
            db.ChangeTracker.Clear();
            if (rows.Count < pageSize) return new(read, added, changed, skipped);
        }
    }

    static string Text(JsonElement r, string name) => r.TryGetProperty(name, out var v) ? v.ToString() : "";

    public static Permit? Map(JsonElement r)
    {
        static DateOnly? Day(string s) => DateTime.TryParse(s, CultureInfo.InvariantCulture, out var d) ? DateOnly.FromDateTime(d) : null;
        var text = Text(r, "work_description");
        if (Text(r, "id") is not { Length: > 0 } id || Day(Text(r, "application_start_date")) is not { } applied || Day(Text(r, "issue_date")) is not { } issued || issued < applied) return null;
        var d = DescriptionReader.Read(text);
        return new Permit
        {
            Id = id, Number = Text(r, "permit_"), Status = Text(r, "permit_status"), Applied = applied, Issued = issued, DaysToIssue = issued.DayNumber - applied.DayNumber,
            Type = Text(r, "permit_type").Replace("PERMIT - ", "").Replace("PERMIT – ", ""), Description = text,
            CommunityArea = int.TryParse(Text(r, "community_area"), out var a) ? a : null,
            ReportedCost = decimal.TryParse(Text(r, "reported_cost"), CultureInfo.InvariantCulture, out var c) ? c : null,
            ArrayKw = d.ArrayKw, InverterKw = d.InverterKw, BatteryKwh = d.BatteryKwh, Roof = d.Roof, SizeWarning = d.SizeWarning
        };
    }
}
