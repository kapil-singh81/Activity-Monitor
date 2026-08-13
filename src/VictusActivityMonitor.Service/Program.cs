using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.EventLog;
using VictusActivityMonitor.Common;

namespace VictusActivityMonitor.Service;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Services.AddWindowsService(options =>
        {
            options.ServiceName = "Victus Activity Monitor";
        });

        builder.Logging.AddEventLog(options =>
        {
            options.SourceName = "Victus Activity Monitor";
        });

        var root =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonApplicationData),
                "VictusActivityMonitor");

        Directory.CreateDirectory(root);

        builder.Services.AddSingleton(
            new ActivityDatabase(
                Path.Combine(root, "activity.db")));

        builder.Services.AddSingleton<GmailMailer>();
        builder.Services.AddHostedService<ProcessLifecycleMonitor>();
        builder.Services.AddHostedService<Worker>();

        await builder.Build().RunAsync();
    }
}
