namespace Web;

public record StatRow(int Year, string Type, int Days, double? ArrayKw, double? InverterKw, double? BatteryKwh, string? Warning);
public record YearStat(int Year, int Permits, double MedianDays, double SlowTenthDays, double? MedianKw, double? BatteryShare);
public record BatteryStat(int Year, int With, double MedianDaysWith, int Without, double MedianDaysWithout);
public record StatsResult(int Permits, int WithSize, int WithWarning, int WrongUnit, IReadOnlyList<YearStat> Years, IReadOnlyList<BatteryStat> Batteries);

public static class Stats
{
    public static double Quantile(IEnumerable<double> values, double q)
    {
        var v = values.Order().ToArray();
        if (v.Length == 0) return double.NaN;
        var at = q * (v.Length - 1);
        var i = (int)at;
        return i + 1 < v.Length ? v[i] + (at - i) * (v[i + 1] - v[i]) : v[i];
    }

    public static StatsResult Build(List<StatRow> rows)
    {
        double Med(IEnumerable<StatRow> r) => Quantile(r.Select(x => (double)x.Days), .5);
        // Compared year by year on purpose. Batteries became common just as the whole office got slower, so one figure for all
        // years makes battery permits look slower even though they were faster within each year.
        var form = rows.Where(r => r.InverterKw != null).ToList(); // the city's current form, which has a place for a battery
        return new(rows.Count, rows.Count(r => r.ArrayKw != null), rows.Count(r => r.Warning != null), rows.Count(r => r.Warning?.StartsWith("Probably megawatts") == true),
            [.. rows.GroupBy(r => r.Year).OrderBy(g => g.Key).Select(g =>
            {
                var sized = g.Where(r => r.InverterKw != null).ToList();
                var kw = g.Where(r => r is { ArrayKw: not null, Warning: null }).Select(r => r.ArrayKw!.Value).ToList();
                return new YearStat(g.Key, g.Count(), Med(g), Quantile(g.Select(x => (double)x.Days), .9), kw.Count >= 20 ? Quantile(kw, .5) : null,
                    sized.Count >= 20 ? (double)sized.Count(r => r.BatteryKwh != null) / sized.Count : null);
            })],
            [.. form.GroupBy(r => r.Year).OrderBy(g => g.Key).Select(g =>
            {
                var by = g.ToLookup(r => r.BatteryKwh != null);
                return (g.Key, With: by[true].ToList(), Without: by[false].ToList());
            }).Where(x => x.With.Count >= 50 && x.Without.Count >= 50).Select(x => new BatteryStat(x.Key, x.With.Count, Med(x.With), x.Without.Count, Med(x.Without)))]);
    }
}
