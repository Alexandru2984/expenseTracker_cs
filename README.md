# Expense Tracker

Expenses, subscriptions, budgets and savings goals in one place. The interface is in Romanian. Live at
[expenses.micutu.com](https://expenses.micutu.com).

![A month of expenses with the amount that can be spent per day](expense-tracker-ui/public/og.png)

ASP.NET Core 10, Entity Framework Core 10 and PostgreSQL 16 behind Nginx, with a Vue 3, Vite and Tailwind CSS
frontend that installs as a PWA.

- [What it does](#what-it-does)
- [Run it locally](#run-it-locally)
- [Tests](#tests)
- [Deploy](#deploy)
- [Configuration](#configuration)
- [API](#api)
- [Backup and restore](#backup-and-restore)

## What it does

**Expenses and income.** Type `cafea 12,50` or `taxi 30 lei ieri` and the amount, day and category are filled in.
Import a bank statement as CSV: the columns are recognised, the file is read in the browser and importing it twice
adds nothing. See [Expenses and payments](docs/EXPENSES-AND-PAYMENTS.md).

**Subscriptions.** Monthly and yearly costs with live exchange rates, trial periods, price history, notes, possible
duplicates, CSV and `.ics` export. Marking one as paid records the expense and moves the due date; it can also be
recorded automatically.

**Planning.** Budgets per currency or category count what was spent and what is still due, and show what is left per
day. A six-month forecast, a savings simulator and savings goals complete the picture.

**Calendar and reports.** Payments, trials, goals and expenses by day. Monthly reports compare an unfinished month
with the same days of the previous one. A private link keeps a phone or desktop calendar up to date.

**Account.** Email confirmation, TOTP two-step sign-in with recovery codes, optional passkeys, a list of devices,
security activity, optional email reminders, a full JSON archive and account deletion. See
[Passkeys and the calendar link](docs/PASSKEYS-AND-CALENDAR-LINK.md).

**Public pages.** The start page, a [demo](https://expenses.micutu.com/demo) with invented data a
[subscription cost calculator](https://expenses.micutu.com/calculator-abonamente) and a
[50/30/20 budget calculator](https://expenses.micutu.com/buget-50-30-20). None of them needs an account; see
[The demo](docs/DEMO.md).

## Run it locally

You need the .NET 10 SDK, Node.js 24 and PostgreSQL 16.

```bash
cd ExpenseTracker.Api
dotnet run --urls http://localhost:5000    # Development applies the migrations; Swagger at /swagger
```

```bash
cd expense-tracker-ui
npm ci
npm run dev                                # http://localhost:5173, /api is proxied to port 5000
```

`./dev.sh` starts both. Without SMTP settings, Development writes the email codes to the log.

## Tests

The backend suite needs an empty PostgreSQL database with the roles from `docker/postgres/roles.sql`. The exact
commands are in [the CI workflow](.github/workflows/ci.yml).

```bash
EXPENSE_TEST_POSTGRES='Host=...;Username=expense_app;...' \
EXPENSE_TEST_POSTGRES_OWNER='Host=...;Username=expense_owner;...' dotnet test ExpenseTracker.sln -c Release
```

```bash
cd expense-tracker-ui
npm run test:unit        # amounts, dates, quick entry, bank files
npm run build            # the browser suites run against dist/
npx playwright install chromium
npm run test:expenses    # also: dashboard, sessions, goals, notifications, mfa, account-data, access, finance
```

The browser suites use an in-memory API and check every screen at 1440, 390 and 320 px in both themes, including WCAG
2.1 AA rules. `EXPENSE_UI_WIDTHS=390` limits a run to one width.

## Deploy

[deploy.md](deploy.md) describes the full procedure. The short version for a new server:

```bash
cp .env.example .env                       # then fill in the values
scripts/setup-database-roles.py apply
docker compose run --rm migrate
docker compose up -d
```

The API listens on `127.0.0.1:8098` and Nginx on the host terminates TLS. Production serves immutable frontend
releases from `/opt/expense-tracker/releases/`. A release build writes the public pages into their HTML files, so they
can be read without JavaScript. `ops/nginx-expenses.conf` is the reference virtual host; an address without a file gets
`404.html` and status 404.

## Configuration

`.env.example` documents every variable. Never commit `.env`.

| Variable | Meaning |
|---|---|
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection of the data-only role |
| `Jwt__Secret` | Signing key, at least 32 characters (`openssl rand -hex 32`) |
| `Jwt__AccessTokenMinutes`, `Jwt__RefreshTokenDays` | Token lifetimes, 15 minutes and 14 days by default |
| `Jwt__SessionMaxDays` | Longest time a session lasts without signing in again, 90 days by default |
| `Mfa__EncryptionKey` | Separate 32-byte base64 key for TOTP secrets; back it up with the database |
| `Passkeys__Origin` | Public address of the site, for example `https://expenses.micutu.com`; without it passkeys are off |
| `AllowedHosts` | The public host name and `localhost`, separated by `;` |
| `ForwardedHeaders__TrustedNetworks` | Exact addresses of the trusted proxy, for example the Docker gateway as `/32` |
| `Cors__AllowedOrigins` | Empty in production, where the frontend has the same origin |
| `Auth__AllowRegistration` | `false` stops new accounts |
| `Smtp__*` | Mail server; `Smtp__Host` is required in production |
| `Notifications__Enabled` | Global switch for email reminders |
| `FinanceIntegration__Enabled` | Read-only export for the Finance F# application |

## API

Sessions use the cookies `__Host-access_token` and `__Host-refresh_token`, which scripts cannot read. A request that
changes data must repeat the `__Host-csrf_token` cookie in the `X-CSRF-Token` header. Over plain HTTP in development
the names have no `__Host-` prefix. Signed-in accounts may send 300 requests and 60 changes per minute; password and
code checks are limited to 10 per minute and address.

| Path | Purpose |
|---|---|
| `/health` | State of the application and the database |
| `/api/auth/*` | Registration, confirmation, sign-in, second step, passkey, password reset, refresh, sign-out |
| `/api/account`, `/api/account/*` | Profile, password, email, sessions, security events, MFA, passkeys, calendar link, notifications, archive, deletion |
| `/api/transactions` | Expenses and income: list, create, edit, delete, `import`, `export`, `categories` |
| `/api/subscriptions` | Subscriptions, `summary`, `insights`, `duplicates`, `calendar`, `rates/status`, `import`, `export` |
| `/api/subscriptions/{id}/*` | `payments`, `skip`, `status`, `price-history` |
| `/api/reports/month`, `/api/reports/calendar` | Figures of a month and its events by day |
| `/api/calendar.ics?key=` | The private calendar, read by calendar applications without a session |
| `/api/budgets`, `/api/goals` | Budgets, savings goals and contributions |
| `/api/integrations/finance/*` | Personal read-only export with its own token |

Edits send the version that was read; an outdated one gets `409`. More detail per area is in [docs](docs).

## Backup and restore

```bash
./scripts/backup-db.sh
./scripts/restore-db.sh backups/expense_tracker_TIMESTAMP.sql.gz
```

## License

[MIT](LICENSE)
