# Legacy collector (.NET Framework 4.8) – migration exercise

`LegacyCollector.cs` does the same job as `MeterHub.Collector/Worker.cs`,
written the way it might have looked in an older .NET Framework 4.8 Windows Service.
These files are **not compiled** – they are here only to be read.

## Part 1 – map old to new

For each item, find the equivalent in the modern MeterHub code and say why the new way is better.

1. `App.config` + `ConfigurationManager.AppSettings`
2. `ServiceBase`, `OnStart`, `OnStop`
3. `new Thread(...)`, `Join`, `Thread.Sleep`
4. `BitConverter` + `Array.Reverse`
5. `new DateTime(1970, 1, 1).AddSeconds(...)`
6. `System.Data.SqlClient`
7. `Log(...)` with `Console.WriteLine` and string concatenation
8. `LegacyCollector.csproj.txt` vs `MeterHub.Collector.csproj`

## Part 2 – code review

`LegacyCollector.cs` contains **at least 8 bugs or serious problems**
(some only show up under load, on a slow network, or on a computer with Slovenian regional settings).
Find as many as you can. For each one write:

- the line,
- what goes wrong (a concrete situation),
- how the modern code avoids it.
