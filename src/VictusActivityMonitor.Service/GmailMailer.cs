using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Requests;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Services;
using Google.Apis.Gmail.v1;
using Google.Apis.Util.Store;
using System.Text;

namespace VictusActivityMonitor.Service;

internal sealed class GmailMailer
{
    private const string Recipient =
        "georgiankapilsingh4981@gmail.com";

    private const string UserId =
        "victus-activity-monitor";

    private static readonly string[] Scopes =
        [GmailService.Scope.GmailSend];

    private readonly string _secureRoot =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData),
            "VictusActivityMonitor",
            "Secure");

    public async Task SendAsync(
        string subject,
        string htmlBody,
        string attachmentPath,
        CancellationToken cancellationToken)
    {
        var credentialsPath =
            Path.Combine(
                _secureRoot,
                "credentials.json");

        var tokenPath =
            Path.Combine(
                _secureRoot,
                "oauth-token");

        if (!File.Exists(credentialsPath))
            throw new FileNotFoundException(
                "Google OAuth credentials are missing.",
                credentialsPath);

        if (!Directory.Exists(tokenPath))
            throw new InvalidOperationException(
                "Gmail authorization has not been completed.");

        using var stream = new FileStream(
            credentialsPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);

        var secrets =
            await GoogleClientSecrets.FromStreamAsync(
                stream,
                cancellationToken);

        var credential =
            await GoogleWebAuthorizationBroker.AuthorizeAsync(
                secrets.Secrets,
                Scopes,
                UserId,
                cancellationToken,
                new FileDataStore(
                    tokenPath,
                    fullPath: true),
                new NonInteractiveCodeReceiver());

        using var gmail =
            new GmailService(
                new BaseClientService.Initializer
                {
                    HttpClientInitializer = credential,
                    ApplicationName =
                        "Victus Activity Monitor"
                });

        var boundary =
            "VictusActivity_" +
            Guid.NewGuid().ToString("N");

        var htmlBase64 =
            Convert.ToBase64String(
                Encoding.UTF8.GetBytes(
                    htmlBody));

        var attachment =
            await File.ReadAllBytesAsync(
                attachmentPath,
                cancellationToken);

        var attachmentBase64 =
            Convert.ToBase64String(attachment);

        var filename =
            Path.GetFileName(attachmentPath);

        var raw =
            $"To: {Recipient}\r\n" +
            $"Subject: {subject}\r\n" +
            $"MIME-Version: 1.0\r\n" +
            $"Content-Type: multipart/mixed; boundary=\"{boundary}\"\r\n" +
            "\r\n" +
            $"--{boundary}\r\n" +
            "Content-Type: text/html; charset=utf-8\r\n" +
            "Content-Transfer-Encoding: base64\r\n" +
            "\r\n" +
            $"{htmlBase64}\r\n" +
            "\r\n" +
            $"--{boundary}\r\n" +
            $"Content-Type: text/html; name=\"{filename}\"\r\n" +
            $"Content-Disposition: attachment; filename=\"{filename}\"\r\n" +
            "Content-Transfer-Encoding: base64\r\n" +
            "\r\n" +
            $"{attachmentBase64}\r\n" +
            $"--{boundary}--";

        var message =
            new Google.Apis.Gmail.v1.Data.Message
            {
                Raw =
                    Convert.ToBase64String(
                        Encoding.UTF8.GetBytes(raw))
                    .Replace("+", "-")
                    .Replace("/", "_")
                    .TrimEnd('=')
            };

        await gmail.Users.Messages.Send(
            message,
            "me")
            .ExecuteAsync(
                cancellationToken);
    }

    private sealed class NonInteractiveCodeReceiver
        : ICodeReceiver
    {
        public string RedirectUri =>
            "http://127.0.0.1:1/unsupported";

        public Task<AuthorizationCodeResponseUrl>
            ReceiveCodeAsync(
                AuthorizationCodeRequestUrl url,
                CancellationToken cancellationToken)
        {
            throw new InvalidOperationException(
                "Gmail OAuth authorization is unavailable. " +
                "Run the one-time Authorizer.");
        }
    }
}
