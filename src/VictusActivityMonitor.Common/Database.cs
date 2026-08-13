using Microsoft.Data.Sqlite;

namespace VictusActivityMonitor.Common;

public sealed class ActivityDatabase
{
    private readonly string _connectionString;

    public ActivityDatabase(string dbPath)
    {
        var directory = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        _connectionString =
            $"Data Source={dbPath};Mode=ReadWriteCreate;Cache=Shared";

        Initialize();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000;";
        command.ExecuteNonQuery();

        return connection;
    }

    private void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS foreground_sessions(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                process_name TEXT NOT NULL,
                window_title TEXT NOT NULL,
                start_utc TEXT NOT NULL,
                end_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS process_sessions(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                process_id INTEGER NOT NULL,
                process_name TEXT NOT NULL,
                path TEXT,
                start_utc TEXT NOT NULL,
                end_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS reports(
                report_date TEXT PRIMARY KEY,
                generated_utc TEXT NULL,
                sent_utc TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_fg_time
                ON foreground_sessions(start_utc, end_utc);

            CREATE INDEX IF NOT EXISTS ix_proc_time
                ON process_sessions(start_utc, end_utc);
            """;

        command.ExecuteNonQuery();
    }

    public void AddForeground(ForegroundInterval interval)
    {
        if (interval.EndUtc <= interval.StartUtc)
            return;

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO foreground_sessions(
                process_name, window_title, start_utc, end_utc)
            VALUES($process, $title, $start, $end);
            """;

        command.Parameters.AddWithValue("$process", interval.ProcessName);
        command.Parameters.AddWithValue("$title", interval.WindowTitle);
        command.Parameters.AddWithValue("$start", interval.StartUtc.ToString("O"));
        command.Parameters.AddWithValue("$end", interval.EndUtc.ToString("O"));
        command.ExecuteNonQuery();
    }

    public void AddProcessSession(ProcessSession session)
    {
        if (session.EndUtc <= session.StartUtc)
            return;

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO process_sessions(
                process_id, process_name, path, start_utc, end_utc)
            VALUES($pid, $process, $path, $start, $end);
            """;

        command.Parameters.AddWithValue("$pid", session.ProcessId);
        command.Parameters.AddWithValue("$process", session.ProcessName);
        command.Parameters.AddWithValue("$path", (object?)session.Path ?? DBNull.Value);
        command.Parameters.AddWithValue("$start", session.StartUtc.ToString("O"));
        command.Parameters.AddWithValue("$end", session.EndUtc.ToString("O"));
        command.ExecuteNonQuery();
    }

    public bool IsReportSent(DateTime localDate)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT sent_utc
            FROM reports
            WHERE report_date=$date
            LIMIT 1;
            """;

        command.Parameters.AddWithValue("$date", localDate.ToString("yyyy-MM-dd"));
        var value = command.ExecuteScalar();

        return value is string text && !string.IsNullOrWhiteSpace(text);
    }

    public void MarkGenerated(DateTime localDate)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO reports(report_date, generated_utc)
            VALUES($date, $generated)
            ON CONFLICT(report_date)
            DO UPDATE SET generated_utc=excluded.generated_utc;
            """;

        command.Parameters.AddWithValue("$date", localDate.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$generated", DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    public void MarkSent(DateTime localDate)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE reports
            SET sent_utc=$sent
            WHERE report_date=$date;
            """;

        command.Parameters.AddWithValue("$sent", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$date", localDate.ToString("yyyy-MM-dd"));
        command.ExecuteNonQuery();
    }

    public DailySummary BuildDailySummary(DateTime localDate)
    {
        var localStart = localDate.Date;
        var localEnd = localStart.AddDays(1);
        var utcStart = localStart.ToUniversalTime();
        var utcEnd = localEnd.ToUniversalTime();

        var foreground = ReadForeground(utcStart, utcEnd);
        var processes = ReadProcesses(utcStart, utcEnd);

        var apps = AggregateForeground(foreground);
        var browsers = AggregateBrowserActivity(foreground);
        var processRuntime = AggregateProcessRuntime(processes);

        var merged = MergeIntervals(
            foreground.Select(x => (x.StartUtc, x.EndUtc)));

        var activeSeconds = merged.Sum(
            item => (item.End - item.Start).TotalSeconds);

        var active = TimeSpan.FromSeconds(
            Math.Max(0, activeSeconds));

        var nonActive = TimeSpan.FromDays(1) - active;

        if (nonActive < TimeSpan.Zero)
            nonActive = TimeSpan.Zero;

            DateTime? first = foreground.Count == 0
                ? (DateTime?)null
                : foreground.Min(x => x.StartUtc).ToLocalTime();

            DateTime? last = foreground.Count == 0
                ? (DateTime?)null
                : foreground.Max(x => x.EndUtc).ToLocalTime();

        return new DailySummary(
            localDate,
            active,
            nonActive,
            apps,
            browsers,
            processRuntime,
            first,
            last);
    }

    private List<ForegroundRow> ReadForeground(
        DateTime startUtc,
        DateTime endUtc)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT process_name, window_title, start_utc, end_utc
            FROM foreground_sessions
            WHERE end_utc > $start
              AND start_utc < $end
            ORDER BY start_utc;
            """;

        command.Parameters.AddWithValue("$start", startUtc.ToString("O"));
        command.Parameters.AddWithValue("$end", endUtc.ToString("O"));

        var rows = new List<ForegroundRow>();
        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            var start = DateTime.Parse(
                reader.GetString(2), null,
                System.Globalization.DateTimeStyles.RoundtripKind);

            var end = DateTime.Parse(
                reader.GetString(3), null,
                System.Globalization.DateTimeStyles.RoundtripKind);

            if (start < startUtc) start = startUtc;
            if (end > endUtc) end = endUtc;

            if (end > start)
            {
                rows.Add(new ForegroundRow(
                    reader.GetString(0),
                    reader.GetString(1),
                    start,
                    end));
            }
        }

        return rows;
    }

    private List<ProcessRow> ReadProcesses(
        DateTime startUtc,
        DateTime endUtc)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT process_id, process_name, path, start_utc, end_utc
            FROM process_sessions
            WHERE end_utc > $start
              AND start_utc < $end
            ORDER BY start_utc;
            """;

        command.Parameters.AddWithValue("$start", startUtc.ToString("O"));
        command.Parameters.AddWithValue("$end", endUtc.ToString("O"));

        var rows = new List<ProcessRow>();
        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            var start = DateTime.Parse(
                reader.GetString(3), null,
                System.Globalization.DateTimeStyles.RoundtripKind);

            var end = DateTime.Parse(
                reader.GetString(4), null,
                System.Globalization.DateTimeStyles.RoundtripKind);

            if (start < startUtc) start = startUtc;
            if (end > endUtc) end = endUtc;

            if (end > start)
            {
                rows.Add(new ProcessRow(
                    reader.GetInt32(0),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    start,
                    end));
            }
        }

        return rows;
    }

    private static List<(string Process, TimeSpan Duration)>
        AggregateForeground(List<ForegroundRow> rows)
    {
        var totals = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var seconds = (row.EndUtc - row.StartUtc).TotalSeconds;

            if (!totals.TryAdd(row.ProcessName, seconds))
                totals[row.ProcessName] += seconds;
        }

        return totals.OrderByDescending(x => x.Value)
            .Select(x => (x.Key, TimeSpan.FromSeconds(x.Value)))
            .ToList();
    }

    private static List<(string Browser, string SiteTitle, TimeSpan Duration)>
        AggregateBrowserActivity(List<ForegroundRow> rows)
    {
        var totals =
            new Dictionary<(string Browser, string Site), double>();

        foreach (var row in rows)
        {
            if (!IsBrowser(row.ProcessName))
                continue;

            var site = NormalizeBrowserTitle(row.WindowTitle);

            if (string.IsNullOrWhiteSpace(site))
                continue;

            var seconds =
                (row.EndUtc - row.StartUtc).TotalSeconds;

            var key = (row.ProcessName, site);

            if (!totals.TryAdd(key, seconds))
                totals[key] += seconds;
        }

        return totals.OrderByDescending(x => x.Value)
            .Select(x => (
                x.Key.Browser,
                x.Key.Site,
                TimeSpan.FromSeconds(x.Value)))
            .ToList();
    }

    private static List<(string Process, TimeSpan Duration)>
        AggregateProcessRuntime(List<ProcessRow> rows)
    {
        var totals = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            if (row.ProcessName.Equals(
                    "Idle",
                    StringComparison.OrdinalIgnoreCase))
                continue;

            if (row.ProcessName.Equals(
                    "System",
                    StringComparison.OrdinalIgnoreCase))
                continue;

            if (row.ProcessName.Equals(
                    "Registry",
                    StringComparison.OrdinalIgnoreCase))
                continue;

            var seconds =
                (row.EndUtc - row.StartUtc).TotalSeconds;

            if (!totals.TryAdd(row.ProcessName, seconds))
                totals[row.ProcessName] += seconds;
        }

        return totals.OrderByDescending(x => x.Value)
            .Select(x => (x.Key, TimeSpan.FromSeconds(x.Value)))
            .ToList();
    }

    private static bool IsBrowser(string process) =>
        process.Equals("chrome", StringComparison.OrdinalIgnoreCase)
        || process.Equals("msedge", StringComparison.OrdinalIgnoreCase)
        || process.Equals("firefox", StringComparison.OrdinalIgnoreCase)
        || process.Equals("brave", StringComparison.OrdinalIgnoreCase)
        || process.Equals("opera", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeBrowserTitle(string title)
    {
        foreach (var suffix in new[]
        {
            " - Google Chrome",
            " - Microsoft Edge",
            " - Mozilla Firefox",
            " - Brave",
            " - Opera"
        })
        {
            if (title.EndsWith(
                suffix,
                StringComparison.OrdinalIgnoreCase))
            {
                return title[..^suffix.Length].Trim();
            }
        }

        return title.Trim();
    }

    private static List<(DateTime Start, DateTime End)>
        MergeIntervals(IEnumerable<(DateTime Start, DateTime End)> source)
    {
        var sorted = source
            .Where(x => x.End > x.Start)
            .OrderBy(x => x.Start)
            .ToList();

        var output =
            new List<(DateTime Start, DateTime End)>();

        foreach (var item in sorted)
        {
            if (output.Count == 0)
            {
                output.Add(item);
                continue;
            }

            var previous = output[^1];

            if (item.Start <= previous.End)
            {
                if (item.End > previous.End)
                    output[^1] = (
                        previous.Start,
                        item.End);
            }
            else
            {
                output.Add(item);
            }
        }

        return output;
    }

    private sealed record ForegroundRow(
        string ProcessName,
        string WindowTitle,
        DateTime StartUtc,
        DateTime EndUtc);

    private sealed record ProcessRow(
        int ProcessId,
        string ProcessName,
        string? Path,
        DateTime StartUtc,
        DateTime EndUtc);
}
