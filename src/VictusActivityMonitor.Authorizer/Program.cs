using Google.Apis.Auth.OAuth2;
using Google.Apis.Gmail.v1;
using Google.Apis.Util.Store;

namespace VictusActivityMonitor.Authorizer;

internal static class Program
{
    private const string Recipient =
        "georgiankapilsingh4981@gmail.com";

    private const string UserId =
        "victus-activity-monitor";

    public static async Task Main()
    {
        var root =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonApplicationData),
                "VictusActivityMonitor");

        var secureRoot =
            Path.Combine(
                root,
                "Secure");

        var credentials =
            Path.Combine(
                secureRoot,
                "credentials.json");

        if (!File.Exists(credentials))
        {
            throw new FileNotFoundException(
                "Secure Google OAuth credentials.json was not found.",
                credentials);
        }

        var tokenRoot =
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "VictusActivityMonitor",
                "oauth-token");

        Directory.CreateDirectory(tokenRoot);

        using var stream =
            new FileStream(
                credentials,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

        var secrets =
            await GoogleClientSecrets.FromStreamAsync(
                stream);

        await GoogleWebAuthorizationBroker.AuthorizeAsync(
            secrets.Secrets,
            [GmailService.Scope.GmailSend],
            UserId,
            CancellationToken.None,
            new FileDataStore(tokenRoot));

        Console.WriteLine();
        Console.WriteLine(
            $"Gmail authorization completed for {Recipient}.");
    }
}
