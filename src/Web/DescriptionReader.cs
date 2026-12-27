using System.Globalization;
using System.Text.RegularExpressions;

namespace Web;

public record SystemDetails(double? ArrayKw, double? InverterKw, double? BatteryKwh, string? Roof, string? SizeWarning);

/// <summary>Pulls the system size, battery and roof type out of the free text the city stores for each permit.</summary>
public static partial class DescriptionReader
{
    public static SystemDetails Read(string text)
    {
        var array = Number(ArrayOutput().Match(text));
        var inverter = Number(InverterOutput().Match(text));
        if (array == null && inverter == null)
        {
            // Older permits are written by hand, e.g. "17 SOLAR PANELS (4.08 KW)". Use the size only if the text gives exactly one.
            var sizes = AnyKw().Matches(text).Select(m => Number(m)).Distinct().ToList();
            if (sizes.Count == 1) array = sizes[0];
        }
        var roof = RoofType().Match(text) is { Success: true } r ? r.Groups[1].Value.ToUpperInvariant() switch { "SLOPED" => "Sloped", "STEEP" => "Steep", _ => "Low slope" } : null;
        return new(array, inverter, Number(Battery().Match(text)), roof, Warn(array, inverter));
    }

    /// <summary>Many applicants typed megawatts into a box meant for kilowatts, e.g. "0.00984 KW" beside a 6.96 kW inverter.</summary>
    static string? Warn(double? array, double? inverter) => (array, inverter) switch
    {
        ( <= 0, _) or (_, <= 0) => "Size is zero",
        ( < 0.05, _) => string.Create(CultureInfo.InvariantCulture, $"Probably megawatts typed as kilowatts, so {array * 1000:0.##} kW"),
        ( < 0.5, _) => "Under 0.5 kW, about one panel or less",
        ({ } a, { } i) when a / i is < 0.1 or > 3 => string.Create(CultureInfo.InvariantCulture, $"Panels are {a / i:0.##} times the inverter"),
        _ => null
    };

    static double? Number(Match m) => m.Success && double.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Num = @"(\d[\d,]*\.?\d*|\.\d+)";
    [GeneratedRegex(@"ARRAY OUTPUT:\s*" + Num + @"\s*KW(?!H)", O)] private static partial Regex ArrayOutput();
    [GeneratedRegex(@"INVERTER OUTPUT:\s*" + Num + @"\s*KW(?!H)", O)] private static partial Regex InverterOutput();
    [GeneratedRegex(@"INCLUDES\s+" + Num + @"\s*KWH", O)] private static partial Regex Battery();
    [GeneratedRegex(@"(?<![\d.,])" + Num + @"\s*-?\s*KW(?!H)", O)] private static partial Regex AnyKw();
    [GeneratedRegex(@"ROOF TYPE:\s*(LOW-SLOPED|SLOPED|STEEP)", O)] private static partial Regex RoofType();
}
