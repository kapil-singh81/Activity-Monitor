using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using VictusActivityMonitor.Common;

namespace VictusActivityMonitor.Agent;

internal static class Program
{
    private const int PollMilliseconds = 1000;
    private const int IdleThresholdSeconds = 120;
    private const int CheckpointSeconds = 30;

    public static async Task Main()
    {
        var root =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonApplicationData),
                "VictusActivityMonitor");

        Directory.CreateDirectory(root);

        var database =
            new ActivityDatabase(
                Path.Combine(
                    root,
                    "activity.db"));

        ForegroundState? current = null;
        var nextCheckpoint =
            DateTime.UtcNow.AddSeconds(
                CheckpointSeconds);

        while (true)
        {
            try
            {
                var now = DateTime.UtcNow;
                var idleSeconds =
                    GetIdleSeconds();

                var foreground =
                    GetForegroundWindowInfo();

                if (idleSeconds >= IdleThresholdSeconds)
                {
                    if (current is not null)
                    {
                        var idleStarted =
                            now.AddSeconds(-idleSeconds);

                        if (idleStarted <
                            current.Value.StartUtc)
                        {
                            idleStarted =
                                current.Value.StartUtc;
                        }

                        PersistForeground(
                            database,
                            current.Value,
                            idleStarted);

                        current = null;
                    }
                }
                else if (foreground is not null)
                {
                    if (current is null)
                    {
                        current =
                            new ForegroundState(
                                foreground.Value.Key,
                                foreground.Value.ProcessName,
                                foreground.Value.Title,
                                now);
                    }
                    else if (!string.Equals(
                        current.Value.Key,
                        foreground.Value.Key,
                        StringComparison.Ordinal))
                    {
                        PersistForeground(
                            database,
                            current.Value,
                            now);

                        current =
                            new ForegroundState(
                                foreground.Value.Key,
                                foreground.Value.ProcessName,
                                foreground.Value.Title,
                                now);
                    }
                    else if (now >= nextCheckpoint)
                    {
                        PersistForeground(
                            database,
                            current.Value,
                            now);

                        current =
                            current.Value with
                            {
                                StartUtc = now
                            };

                        nextCheckpoint =
                            now.AddSeconds(
                                CheckpointSeconds);
                    }
                }

                await Task.Delay(
                    PollMilliseconds);
            }
            catch
            {
                await Task.Delay(3000);
            }
        }
    }

    private static void PersistForeground(
        ActivityDatabase database,
        ForegroundState state,
        DateTime endUtc)
    {
        if (endUtc <= state.StartUtc)
            return;

        database.AddForeground(
            new ForegroundInterval(
                state.ProcessName,
                state.Title,
                state.StartUtc,
                endUtc));
    }

    private static ForegroundInfo? GetForegroundWindowInfo()
    {
        var handle =
            NativeMethods.GetForegroundWindow();

        if (handle == IntPtr.Zero)
            return null;

        NativeMethods.GetWindowThreadProcessId(
            handle,
            out var processId);

        if (processId == 0)
            return null;

        var title =
            new StringBuilder(1024);

        NativeMethods.GetWindowText(
            handle,
            title,
            title.Capacity);

        try
        {
            using var process =
                Process.GetProcessById(
                    (int)processId);

            return new ForegroundInfo(
                $"{processId}|{process.ProcessName}|{title}",
                process.ProcessName,
                title.ToString());
        }
        catch
        {
            return null;
        }
    }

    private static double GetIdleSeconds()
    {
        var info =
            new NativeMethods.LastInputInfo
            {
                Size =
                    (uint)Marshal.SizeOf<
                        NativeMethods.LastInputInfo>()
            };

        if (!NativeMethods.GetLastInputInfo(
            ref info))
        {
            return 0;
        }

        var now =
            unchecked(
                (uint)Environment.TickCount);

        var elapsedMilliseconds =
            now >= info.Time
                ? now - info.Time
                : uint.MaxValue - info.Time + now;

        return elapsedMilliseconds / 1000.0;
    }

    private readonly record struct ForegroundInfo(
        string Key,
        string ProcessName,
        string Title);

    private readonly record struct ForegroundState(
        string Key,
        string ProcessName,
        string Title,
        DateTime StartUtc);

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct LastInputInfo
        {
            public uint Size;
            public uint Time;
        }

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(
            IntPtr handle,
            out uint processId);

        [DllImport(
            "user32.dll",
            CharSet = CharSet.Unicode)]
        internal static extern int GetWindowText(
            IntPtr handle,
            StringBuilder text,
            int count);

        [DllImport("user32.dll")]
        internal static extern bool GetLastInputInfo(
            ref LastInputInfo info);
    }
}
