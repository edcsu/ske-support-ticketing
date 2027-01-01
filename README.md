# Support desk

A support ticket system. Staff work the queue. Customers get their own portal.

- **api/** is .NET 10: minimal endpoints, MediatR, Postgres. One app, split into modules.
- **web/** is Next.js with shadcn, Glint and overtrue/ui parts.

## Run it with Docker

```bash
cp .env.example .env     # then set the passwords in it
docker compose up --build
```

Open http://localhost and sign in with the admin email and password from `.env`.

To look around with made-up tickets, set `API_ENVIRONMENT=Development` and a `SAMPLE_PASSWORD` first. Test emails land in Mailpit at http://localhost:8025.

## Run it for development

You need .NET 10, Node 24 and Postgres.

```bash
docker compose -f docker-compose.dev.yml up -d   # Postgres and Mailpit
dotnet run --project api/src/SupportDesk.Web     # http://localhost:5080
cd web && npm install && npm run dev             # http://localhost:3000
```

The tables and sample data are made on the first start. It logs a few "Failed executing DbCommand" lines while it looks for tables that aren't there yet. That's normal. API docs are at http://localhost:5080/scalar.

Everyone's password is `support-desk-dev`:

| Email | Who |
|---|---|
| admin@example.com | Admin |
| sofia@example.com | Manager |
| maya@, noah@, amara@, leo@example.com | Agents |
| daniel.osei@example.com | Customer, company lead |
| hannah.weiss@example.com | Customer |

Changed an endpoint? Run `npm run types` in `web/` while the API is running.

## Tests

```bash
export TEST_DATABASE="Host=localhost;Username=supportdesk;Password=supportdesk;Database=supportdesk"
dotnet test api/SupportDesk.slnx

cd web
npm run lint && npm run typecheck && npm run build
npm run e2e
```

- The API tests use a real Postgres. Leave out `TEST_DATABASE` and they start one in Docker.
- The browser tests need the API and the web app running with sample data. Run `npx playwright install chromium` once, or set `CHROMIUM_PATH`.
- They sign in a lot, so start the API with `RateLimits__SignInPerIp=60` first.

## How it's built

Each module owns its tables and keeps its code to itself. Others may only use its `.Contracts` project. A test checks this.

| Module | What it does |
|---|---|
| Users | Accounts, roles, teams |
| Tickets | Tickets, replies, customers, SLA, tags, saved replies and views |
| Documents | Files on tickets, kept in Postgres |
| Reporting | Dashboard, reports, PDF / Excel / CSV |
| Audit | Who changed what |
| Notifications | Alerts and email |
| KnowledgeBase | Help articles |
| Automation | "When this happens, do that" rules |
| Feedback | Customer ratings |
| FeatureFlags | Turning features on and off |

Some things to know:

- **Side effects go through an outbox.** A change and its events are saved together, then a worker sends the emails, alerts and rules. If one keeps failing, it waits under Admin, Stuck messages.
- **Live updates use SignalR** at `/api/live`. This works for one copy of the API. To run several, add a SignalR backplane. Rate limits are counted per copy too.
- **Automation and email start switched off.** Turn them on under Admin, Feature flags.
- **Tickets are closed by hand.** Rules can't do it, and nothing closes on its own.
- The Closed column on the board shows the newest 50.
- PDFs stop at 2,000 rows. They don't show Chinese, Japanese or Korean letters. Excel and CSV do.

## Versions

Every address starts with `/api/v1`, like `/api/v1/tickets`. Only live updates (`/api/live`) and `/health` have no version. Replies list the versions you can use in an `api-supported-versions` header.

To change an endpoint without breaking the people who use it:

1. In `Program.cs`, change `.HasApiVersion(1)` to `.HasApiVersion(1).HasApiVersion(2)`. Every endpoint now works under both.
2. Add `.MapToApiVersion(1)` to the old endpoint.
3. Add the new one next to it, with the same address and `.MapToApiVersion(2)`.

The docs page then lists both versions.

## Putting it online

- Set `SITE_ADDRESS` and `WEB_URL` in `.env`. Caddy gets the HTTPS certificate.
- Keep Caddy (or another proxy) in front, and send `/api` straight to the API. Next.js doesn't pass on the visitor's address, and the sign-in limits need it.
- Not using our compose file? Put your proxy's network in `TrustedProxies`, and make sure it overwrites `X-Forwarded-For`.
- Fill in the `EMAIL_` settings, then switch on the email flag. Until then, copy set-up links by hand.
- Back up Postgres. The files are in there too. Keep the `keys` volume, or everyone gets signed out.
- Uploads aren't scanned for viruses.

## Thanks to

[Glint](https://glintui.vercel.app), [overtrue/ui](https://ui.overtrue.xyz) (MIT, licence in `web/src/components/overtrue`), [shadcn/ui](https://ui.shadcn.com), and [RiverBooks](https://github.com/ardalis/RiverBooks) for the module layout.
