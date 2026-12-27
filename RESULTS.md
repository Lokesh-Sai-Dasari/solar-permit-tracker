# Results

27 December 2026, Windows 11 laptop, .NET 10. `dotnet test`: 18 passed.

`dotnet run -c Release -- --import`: 13,314 permits read and added. Second run: 13,314 read, 0 added, 0 changed.

`GET /api/stats`:

- Size read from 6,373 of 13,314 permits (48%). 703 flagged for a check, 499 of them as probably megawatts typed as kilowatts (array under 0.05 kW).
- Median days / 90th percentile: 2019 2/8, 2020 8/13, 2021 10/14, 2022 11/14, 2023 12/13, 2024 4/23, 2025 6/21, 2026 9/29.

| Year | With battery | Median days | Without | Median days |
|---|---|---|---|---|
| 2024 | 257 | 7 | 2,030 | 4 |
| 2025 | 1,120 | 4 | 733 | 7 |
| 2026 | 1,317 | 8 | 343 | 13 |

A filtered search over all permits answered in 0.04 s on the laptop.
