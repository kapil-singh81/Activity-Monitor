namespace VictusActivityMonitor.Common;

public static class ReportBuilder
{
    public static string BuildHtml(DailySummary summary)
    {
        static string Encode(string value) =>
            System.Net.WebUtility.HtmlEncode(value);

        static string FormatDuration(TimeSpan value) =>
            $"{(int)value.TotalHours}h {value.Minutes}m";

        var appRows = string.Join(
            Environment.NewLine,
            summary.ForegroundApplications.Take(25).Select(
                item =>
                    $"<tr><td>{Encode(item.Process)}</td><td>{FormatDuration(item.Duration)}</td></tr>"));

        var browserRows = string.Join(
            Environment.NewLine,
            summary.BrowserActivity.Take(50).Select(
                item =>
                    $"<tr><td>{Encode(item.Browser)}</td><td>{Encode(item.SiteTitle)}</td><td>{FormatDuration(item.Duration)}</td></tr>"));

        var processRows = string.Join(
            Environment.NewLine,
            summary.ProcessRuntime.Take(50).Select(
                item =>
                    $"<tr><td>{Encode(item.Process)}</td><td>{FormatDuration(item.Duration)}</td></tr>"));

        var first = summary.FirstActiveLocal?.ToString("HH:mm") ?? "—";
        var last = summary.LastActiveLocal?.ToString("HH:mm") ?? "—";

        return $@"
<!doctype html>
<html>
<head>
<meta charset=""utf-8"">
<style>
body {{ font-family: Segoe UI, Arial, sans-serif; background:#f5f7fa; color:#202124; margin:0; padding:28px; }}
.card {{ max-width:1100px; margin:auto; background:#fff; padding:30px; border-radius:14px; }}
.metric {{ display:inline-block; background:#f1f3f4; padding:14px 20px; border-radius:10px; margin:0 10px 12px 0; }}
.metric b {{ display:block; font-size:24px; }}
table {{ width:100%; border-collapse:collapse; margin-top:12px; }}
th,td {{ padding:9px; border-bottom:1px solid #ddd; text-align:left; }}
th {{ background:#fafafa; }}
.note {{ margin-top:30px; color:#6b7280; font-size:12px; }}
</style>
</head>
<body>
<div class=""card"">
<h1>Daily PC Activity Report</h1>
<p><b>Date:</b> {summary.LocalDate:yyyy-MM-dd}</p>

<div class=""metric""><b>{FormatDuration(summary.ActiveForegroundTime)}</b>Active foreground time</div>
<div class=""metric""><b>{FormatDuration(summary.NonActiveTime)}</b>Non-active time</div>
<div class=""metric""><b>{first}</b>First activity</div>
<div class=""metric""><b>{last}</b>Last activity</div>

<h2>Most-used applications</h2>
<table>
<tr><th>Application</th><th>Approx. foreground time</th></tr>
{appRows}
</table>

<h2>Browser activity</h2>
<table>
<tr><th>Browser</th><th>Visible site/page title</th><th>Approx. time</th></tr>
{browserRows}
</table>

<h2>Process runtime</h2>
<table>
<tr><th>Process</th><th>Approx. runtime</th></tr>
{processRows}
</table>

<div class=""note"">
Browser activity is based on the foreground window title exposed by Windows.
This monitor does not collect exact URLs, browser history, cookies, passwords,
keystrokes, clipboard contents, page contents, or private/incognito data.
</div>
</div>
</body>
</html>
";;
    }
}
