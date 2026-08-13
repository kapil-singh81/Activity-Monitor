using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VictusActivityMonitor.Common;
using System.Text.Json;

namespace VictusActivityMonitor.Service;

internal sealed class Worker(
    ActivityDatabase database,
    GmailMailer mailer,
    ILogger<Worker> logger) : BackgroundService
{
    private readonly string _root =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData),
            "VictusActivityMonitor");

    private readonly string _reportsRoot =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData),
            "VictusActivityMonitor",
            "Reports");

    private bool EmailEnabled =>
        ReadEmailEnabled();

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        Directory.CreateDirectory(_reportsRoot);

        await TryProcessPreviousDayAsync(
            stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(
                    TimeSpan.FromMinutes(10),
                    stoppingToken);

                await TryProcessPreviousDayAsync(
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Daily report cycle failed.");
            }
        }
    }

    private async Task TryProcessPreviousDayAsync(
        CancellationToken token)
    {
        var yesterday =
            DateTime.Now.Date.AddDays(-1);

        if (database.IsReportSent(yesterday))
            return;

        var summary =
            database.BuildDailySummary(yesterday);

        var html =
            ReportBuilder.BuildHtml(summary);

        var reportPath =
            Path.Combine(
                _reportsRoot,
                $"Activity_{yesterday:yyyy-MM-dd}.html");

        await File.WriteAllTextAsync(
            reportPath,
            html,
            token);

        database.MarkGenerated(yesterday);

        if (!EmailEnabled)
        {
            logger.LogInformation(
                "Email disabled; local report generated for {Date}.",
                yesterday);

            return;
        }

        try
        {
            await mailer.SendAsync(
                $"Daily PC Activity Report — {yesterday:yyyy-MM-dd}",
                html,
                reportPath,
                token);

            database.MarkSent(yesterday);

            logger.LogInformation(
                "Daily report sent for {Date}.",
                yesterday);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Report generated but email delivery failed; will retry.");
        }
    }

    private bool ReadEmailEnabled()
    {
        var path =
            Path.Combine(
                _root,
                "config.json");

        if (!File.Exists(path))
            return true;

        try
        {
            using var stream =
                File.OpenRead(path);

            var config =
                JsonSerializer.Deserialize<MonitorConfig>(
                    stream);

            return config?.EmailEnabled ?? true;
        }
        catch
        {
            return true;
        }
    }

    private sealed record MonitorConfig(
        bool EmailEnabled);
}
