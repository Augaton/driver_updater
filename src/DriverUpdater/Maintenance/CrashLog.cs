using System.Diagnostics.Eventing.Reader;

namespace DriverUpdater.Maintenance;

/// <summary>Reads the crashes Windows noted in its System log (see <see cref="Crash"/>), which every user may read.</summary>
public static class CrashLog
{
    const int Days = 60;

    static readonly string Query =
        $"*[System[((Provider[@Name='{Crash.BlueScreens}'] and EventID=1001) or (Provider[@Name='{Crash.Display}'] and EventID=4101) " +
        $"or (Provider[@Name='{Crash.Nvidia}'] and EventID=153)) and TimeCreated[timediff(@SystemTime) <= {Days * 24L * 3600 * 1000}]]]";

    public static CrashHistory Read()
    {
        var since = DateTime.Now.AddDays(-Days);
        // The log has a size limit: on a busy PC it can start later than that.
        using (var log = new EventLogReader(new EventLogQuery("System", PathType.LogName)))
        using (var oldest = log.ReadEvent())
            if (oldest?.TimeCreated is { } start && start > since) since = start;

        var crashes = new List<Crash>();
        using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, Query));
        for (var record = reader.ReadEvent(); record is not null; record = reader.ReadEvent())
            using (record)
                if (record.TimeCreated is { } when
                    && Crash.From(record.ProviderName, record.Id, when, record.Properties.Select(p => p.Value?.ToString() ?? "").ToList()) is { } crash)
                    crashes.Add(crash);
        return new CrashHistory(since, Crash.Episodes(crashes));
    }
}
