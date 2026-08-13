# Google OAuth

You already have the Google Cloud Desktop App OAuth credential.

1. Put the existing `credentials.json` beside `Setup.ps1`.
2. Run `Setup.ps1` as Administrator.
3. Setup copies the credential into protected service storage.
4. The one-time Authorizer opens the browser-based Google authorization flow.
5. Authorize the Gmail account used to send reports.
6. Only the Gmail send scope is requested.
7. Setup moves the resulting OAuth token into protected service storage.
8. The original project-folder `credentials.json` can then be deleted.

The application requests:
https://www.googleapis.com/auth/gmail.send
