namespace VictusActivityMonitor.Common;

public sealed record ForegroundInterval(
    string ProcessName,
    string WindowTitle,
    DateTime StartUtc,
    DateTime EndUtc);

public sealed record ProcessSession(
    int ProcessId,
    string ProcessName,
    string? Path,
    DateTime StartUtc,
    DateTime EndUtc);

public sealed record DailySummary(
    DateTime LocalDate,
    TimeSpan ActiveForegroundTime,
    TimeSpan NonActiveTime,
    IReadOnlyList<(string Process, TimeSpan Duration)> ForegroundApplications,
    IReadOnlyList<(string Browser, string SiteTitle, TimeSpan Duration)> BrowserActivity,
    IReadOnlyList<(string Process, TimeSpan Duration)> ProcessRuntime,
    DateTime? FirstActiveLocal,
    DateTime? LastActiveLocal);
