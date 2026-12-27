# solar-permit-tracker

Before solar panels go on a roof, the installer needs a permit from the city, and how long that takes decides when the job can start. Chicago publishes every permit it issues. This web app collects the ones for solar panels, reads the system size out of the free text, shows how long permits take, and lets a team search them and keep notes.

Built with AI pair-programming (Claude Code); I reviewed and ran it.

![The app](docs/app.png)

## What it found (13,314 permits, data to 23 December 2026)

- **499 permits list their size in the wrong unit.** A form asks for kilowatts, but many applicants typed megawatts, for example `ARRAY OUTPUT: 0.00738 KW` next to an 11.5 kW inverter. Added up as they stand, those systems would almost vanish. The app keeps the original number, flags it, and says what it probably was.
- **Waiting times became less predictable.** In 2023 the typical permit took 12 days and nine in ten were done in 13. In 2026 the typical permit takes 9 days, but one in ten takes more than 29.
- **Averages over all years mislead about batteries.** Taken together, permits with a battery look slower. Compared within a year they were faster in 2025 (4 days against 7) and in 2026 (8 against 13), and slower only in 2024. Batteries became common just as the whole office slowed down. The app therefore compares year by year. This shows a pattern, not a cause.

## How it is put together

| Part | What it does |
|---|---|
| `Importer.cs` | Pages through the city's API and adds or updates permits. A second run adds nothing, and staff notes survive it |
| `DescriptionReader.cs` | Reads size, battery and roof type from the text, and leaves the size empty when the text is unclear |
| `Program.cs` | JSON API (ASP.NET Core): search, filters, sorting, paging, notes, statistics |
| `wwwroot/` | The page, in plain HTML, CSS and JavaScript |
| `tests/` | 18 xUnit tests; the API tests run the real app on an in-memory database |

Data is stored in SQLite through Entity Framework Core. The city's records include the names of owners and applicants. This app has no use for them and never requests them.

## Run it (needs the .NET 10 SDK)

```
dotnet test
cd src/Web
dotnet run -- --import      # about 13,000 permits, under a minute
dotnet run --urls http://127.0.0.1:5188
```

## Limits

The size can be read from only 48% of permits, because the city's older form did not ask for it. The app has no login, so it is meant for one computer or a private network.

Data: [City of Chicago building permits](https://data.cityofchicago.org/Buildings/Building-Permits/ydr8-5enu).
