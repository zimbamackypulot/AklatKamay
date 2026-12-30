# AklatKamay

Free Document & Text Utilite. PDF, image and writing tools, free, with no paywall or watermarks.

## Run it

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
.\run.ps1          # http://localhost:5120
.\run.ps1 -Test    # all tests
.\run.ps1 -Fast   # optimized build, much quicker to load
```

The API also serves the Blazor client, so there is only one process. If PowerShell blocks the script:
`powershell -ExecutionPolicy Bypass -File .\run.ps1`.

PDF tools, citations, similarity, text compare and the word counter work with no configuration.
Paraphrase, Humanize, Translate, Summarize, Grammar, AI check and Create need an AI provider.
AI check is an impression, not proof, and Similarity only compares against a source you paste.

## Configure

Keep secrets out of `appsettings.json`. In development use user secrets; in production use environment variables.

```powershell
$p = "src/AklatKamay.Api"
dotnet user-secrets set "Admin:Email" "admin@example.com" --project $p
dotnet user-secrets set "Admin:Password" "<long password>" --project $p
dotnet user-secrets set "Providers:Gemini:ApiKey" "<key from Google AI Studio>" --project $p
```

| Setting | Environment variable | Default |
|---|---|---|
| `Admin:Email`, `Admin:Password` | `Admin__Email`, `Admin__Password` | empty (no admin) |
| `App:DatabasePath` | `App__DatabasePath` | `App_Data/aklatkamay.db` |
| `Email:Host`, `Port`, `User`, `Password`, `From` | `Email__Host`, ... | empty, port 587 |
| `Providers:Gemini:ApiKey` | `GEMINI_API_KEY` | empty |
| `Providers:Gemini:Model` | `Providers__Gemini__Model` | `gemini-flash-latest` |
| `Providers:Ollama:Model` | `Providers__Ollama__Model` | `llama3.2` |
| `Providers:Order` | `Providers__Order__0`, ... | Gemini, Ollama, Byok |
| `Web3Forms:AccessKey` | `WEB3FORMS_ACCESS_KEY` | empty |
| `Jobs:FileTtlMinutes` | `Jobs__FileTtlMinutes` | 10 |
| `Jobs:RequestsPerMinute` | `Jobs__RequestsPerMinute` | 30 per IP |

### AI providers

- **Gemini**: the server's free-tier key.
- **Ollama**: install [Ollama](https://ollama.com), then `ollama pull llama3.2`.
- **BYOK**: a visitor types their own Gemini key. It is sent in the `X-Gemini-Api-Key` header and never stored.

"Automatic" tries them in `Providers:Order`. Choosing a specific provider never falls back to another.

### Feedback email (Web3Forms to Gmail)

1. Create an access key at [web3forms.com](https://web3forms.com) using the Gmail address that should receive mail.
2. Put it in `src/AklatKamay.Client/wwwroot/appsettings.json` under `Web3Forms:AccessKey`.

The free plan [only accepts submissions from the browser](https://docs.web3forms.com/getting-started/troubleshooting).
The key in that file is public by design.

Server-sent mail (`POST /api/feedback` and admin alerts) needs a paid plan with the server's IP allow-listed.
Then set `Web3Forms:AccessKey` on the server and `Web3Forms:AdminAlertsEnabled` to `true`.

Filter in Gmail on the subject tags `[AklatKamay][BUG]`, `[FEEDBACK]`, `[FEATURE]` and `[ALERT]`.

## Accounts and panels

| Who | Pages |
|---|---|
| Visitor | Landing page, sign up, log in, forgot password |
| Customer | Dashboard, PDF Studio, Writing Studio, account settings |
| Admin | Dashboard, live monitor, users (disable, enable, delete), account settings, and the tools |

The admin account is created at startup from `Admin:Email` and `Admin:Password`; Register can never create one.
Changing `Admin:Password` later does not change an existing account. Use the account page.
The live monitor shows job metadata only: no documents, text, file names or download links.

### Password reset email

For Gmail, turn on 2-Step Verification, create an [app password](https://myaccount.google.com/apppasswords), then:

```powershell
dotnet user-secrets set "Email:Host" "smtp.gmail.com" --project $p
dotnet user-secrets set "Email:User" "you@gmail.com" --project $p
dotnet user-secrets set "Email:From" "you@gmail.com" --project $p
dotnet user-secrets set "Email:Password" "<app password>" --project $p
```

To try sign-up and password codes without email, run `dotnet user-secrets set "Email:TestMode" "true" --project $p`. Codes are then written to `src/AklatKamay.Api/App_Data/codes.txt`, in development only.

Without these, no email is sent. In development the 6-digit code is printed in the server's terminal.

Codes go only to the email on the account (customer or admin). Each lasts 10 minutes, works once, allows five wrong tries, and an address gets at most five an hour.

## Privacy behavior

- The database holds accounts only: name, email, password hash and join date.
- Uploads are held in memory. Only results are written to a temp folder.
- PDF tools run in the browser; documents are not uploaded. (The server's PDF endpoints remain, with one-time downloads that expire after 10 minutes.)
- Page previews are rendered in the browser (bundled pdf.js).
- The image tools (resize, compress, convert, crop) run entirely in the browser; pictures are never uploaded, and saved
  copies drop camera details such as GPS position (except when Compress cannot shrink a file and returns the original).
  They do not appear in the admin monitor.
- File names are not sent to the server.
- Gemini and BYOK send text to Google, whose free tier may use it to improve its products.

## Layout

```
src/AklatKamay.Shared   Result<T>, DTOs, citations, diff, counters, page ranges
src/AklatKamay.Api      Minimal API, SignalR hub, PDF service, providers, cleanup
src/AklatKamay.Client   Blazor WebAssembly UI
tests/                  unit, API integration and bUnit client tests
```

To add a provider, implement `ITextProvider`, add a `ProviderKind` value and register it in `Program.cs`.

Accounts are stored in SQLite through ASP.NET Core Identity. The tables are created on first run; there are no migrations,
so add EF Core migrations before changing the model on a database you want to keep. Back up the database file.

## Security

- **Picture check (CAPTCHA):** five digits, asked for on sign-up, on forgot password, and on login after two wrong tries from the same address. Set `App:Captcha` to `false` to turn it off. It stops ordinary bots, not determined ones, and it cannot be read by screen readers. Cloudflare Turnstile is the stronger choice for a public site.
- **Two-step login:** optional, under Account. It asks for a code from an authenticator app, with eight one-time recovery codes. Admins should turn it on.

- Passwords are hashed (ASP.NET Core Identity); guessable ones are refused; 5 wrong tries lock an account for 5 minutes.
- Sign-in cookies are HttpOnly and SameSite=Strict. API writes also need the app's own request header.
- Limits per address: 10 sign-in requests a minute and `App:SignUpsPerHour` (5) new accounts. Each account gets
  `App:AiRequestsPerDay` (100) AI requests. A hidden field turns away simple bots.
- Content-Security-Policy and related headers are sent on every response.
- Not independently audited.

## Before going public

- Serve over HTTPS. Passwords, sign-in cookies and BYOK keys travel in requests.
- Set up email, or password reset will not work.
- Email addresses are confirmed only once `Email:*` is set up. Set it before opening sign-up to the public.
- Behind a reverse proxy, configure forwarded headers, or all visitors share one rate limit.
- The client and API must be served from the same address, because the sign-in cookie is same-site only.
- Job state and temp files are per process, so run one instance (or use sticky sessions).

## Limits

- 50 MB and 30 files per request, 2,000 pages per PDF, 20,000 characters of text.
- "Clean up" drops metadata, bookmarks and form logic. It does not downsample scans.
- Merge and split copy pages, so bookmarks are not carried over.
- Password-protected PDFs and OCR are not supported.

## Dependency licenses

PDFsharp is pinned to 6.2.4 (MIT). **Do not upgrade to 6.5+** without accepting AGPL-3.0 or buying a license.
PdfPig and pdf.js are Apache-2.0. The Open XML SDK (MIT) is used only by the tests. The bundled Literata and Figtree fonts are under the SIL Open Font License.

## Deploying to Vercel

Vercel builds `Dockerfile.vercel` (container support is in beta). Files on its servers are not kept, so accounts need a Postgres database.

1. Create a Postgres database, for example Neon from the Vercel Marketplace.
2. Import the GitHub repository as a Vercel project.
3. Add these environment variables, then deploy:

| Variable | Value |
|---|---|
| `DATABASE_URL` | the `postgres://` connection string (required) |
| `Admin__Email`, `Admin__Password` | a new, strong password |
| `GEMINI_API_KEY` | a new key |
| `Providers__Gemini__Model` | `gemini-flash-lite-latest` |
| `Email__Host`, `Email__User`, `Email__From`, `Email__Password` | needed for sign-up and password codes |

Differences when hosted:
- PDF tools run in the visitor's browser, so they do not appear in the admin's job figures.
- The live monitor and job figures are per server copy and reset on restart. WebSockets on Vercel containers are unconfirmed.
- Whether Vercel allows Gmail's mail port (587) is unconfirmed; an email service with an HTTP API would be the fallback.
- `Email:TestMode` does nothing outside development.
