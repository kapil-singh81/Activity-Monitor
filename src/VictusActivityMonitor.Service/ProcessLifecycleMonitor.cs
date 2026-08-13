using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VictusActivityMonitor.Common;

namespace VictusActivityMonitor.Service;

internal sealed class ProcessLifecycleMonitor(
    ActivityDatabase database,
    ILogger<ProcessLifecycleMonitor> logger) : BackgroundService
{
    private readonly Dictionary<int, ProcessState> _running = new();

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        SeedProcesses();

        logger.LogInformation(
            "Process lifecycle monitoring started using process polling.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                ReconcileProcesses();
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Process lifecycle reconciliation failed.");
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(3),
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        FinalizeRunningProcesses();
    }

    private void SeedProcesses()
    {
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                _running[process.Id] = new ProcessState(
                    process.Id,
                    process.ProcessName,
                    TryGetPath(process),
                    TryGetStartTime(process));
            }
            catch
            {
                // Some protected/system processes cannot expose all metadata.
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private void ReconcileProcesses()
    {
        var seen = new HashSet<int>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var pid = process.Id;
                seen.Add(pid);

                if (_running.ContainsKey(pid))
                    continue;

                _running[pid] = new ProcessState(
                    pid,
                    process.ProcessName,
                    TryGetPath(process),
                    TryGetStartTime(process));
            }
            catch
            {
                // Best effort for restricted/system processes.
            }
            finally
            {
                process.Dispose();
            }
        }

        var stoppedIds = _running.Keys
            .Where(pid => !seen.Contains(pid))
            .ToList();

        foreach (var pid in stoppedIds)
        {
            if (!_running.TryGetValue(
                pid,
                out var state))
            {
                continue;
            }

            _running.Remove(pid);

            Persist(
                state with
                {
                    EndUtc = DateTime.UtcNow
                });
        }
    }

    private void FinalizeRunningProcesses()
    {
        var end = DateTime.UtcNow;

        foreach (var state in _running.Values)
        {
            Persist(
                state with
                {
                    EndUtc = end
                });
        }

        _running.Clear();
    }

    private void Persist(ProcessState state)
    {
        if (state.EndUtc <= state.StartUtc)
            return;

        try
        {
            database.AddProcessSession(
                new ProcessSession(
                    state.ProcessId,
                    state.ProcessName,
                    state.Path,
                    state.StartUtc,
                    state.EndUtc));
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Could not persist process session for PID {Pid}.",
                state.ProcessId);
        }
    }

    private static string? TryGetPath(
        Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static DateTime TryGetStartTime(
        Process process)
    {
        try
        {
            return process.StartTime.ToUniversalTime();
        }
        catch
        {
            return DateTime.UtcNow;
        }
    }

    private sealed record ProcessState(
        int ProcessId,
        string ProcessName,
        string? Path,
        DateTime StartUtc)
    {
        public DateTime EndUtc { get; init; }
    }
}