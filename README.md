# TenantKit: multi-tenant SaaS starter with Stripe billing

A working SaaS foundation: companies sign up, get their own isolated workspace, invite their team with roles, pick a plan, pay through Stripe, and connect their tools with a per-workspace REST API. A platform admin sees every workspace, MRR and plan mix.

Built with **ASP.NET Core (.NET 10 LTS)**, **Blazor** (static SSR plus Interactive Server), **Entity Framework Core**, **ASP.NET Core Identity**, **Stripe.net**, **SQL Server** (or SQLite for a zero-setup demo), **Swagger** and **xUnit**.

![Workspace dashboard](docs/screenshots/02-dashboard.png)

## Features

- **Tenant isolation:** every tenant-owned row carries a `TenantId`; an EF Core global query filter adds `WHERE TenantId = @current` to every query, and `SaveChanges` stamps new rows and refuses writes into another tenant. Another workspace's data returns 404, not 403.
- **Self-service signup:** creating an account creates the workspace and its Owner on the Free plan.
- **Team and roles:** Owner, Admin and Member, enforced with authorization policies on pages and endpoints. Invitations by link, with expiry.
- **Plans and limits:** Free (3 projects, 2 members), Pro and Business. Limits are checked before every write, in the UI and in the API.
- **Stripe billing:** Checkout for upgrades, Customer Portal for changes and cancellation, and a webhook handler for `checkout.session.completed`, `customer.subscription.updated/deleted`, `invoice.paid` and `invoice.payment_failed`. Signatures are verified, old events are refused (replay protection) and each event id is processed once (idempotency). A failed payment shows a "past due" banner.
- **Runs without a Stripe account:** the default `Simulated` provider sends you to a local test checkout. Paying there creates a Stripe-format, HMAC-signed event that goes through the same verification and handler as real Stripe events.
- **REST API:** `/api/v1/projects` with per-workspace API keys (stored as SHA-256 hashes, shown once), plan check, and a 60-requests-per-minute rate limit per key. Swagger at `/swagger`.
- **Platform admin:** all workspaces, MRR, paying share, past-due count, plan mix and recent webhook events.
- **Live UI where it helps:** the work-item board is an Interactive Server component (tick, filter and add without reloads); the rest is fast server-rendered Blazor.

## Run it locally (2 minutes, no database install)

```bash
cd src/TenantKit.Web
dotnet run --urls http://localhost:5090
```

Open http://localhost:5090 and sign in with a demo account (password `Demo#2026`), or use the one-click **Sign in** buttons on the sign-in page (Development only):

| Account | Workspace | Shows |
| --- | --- | --- |
| owner@acme.demo | Acme Studio, Pro | Owner view: billing, team, API key |
| member@acme.demo | Acme Studio, Pro | Member view: no billing |
| owner@northwind.demo | Northwind Bakery, Free | Plan limits reached, upgrade flow |
| owner@blueharbor.demo | Blue Harbor Logistics, Business | Unlimited plan |
| admin@tenantkit.demo | none | Platform admin dashboard |

SQLite is used by default, and 24 workspaces of fake data are created on first start.

## Use real Stripe (test mode)

1. In the Stripe dashboard (test mode), create two monthly prices for Pro and Business.
2. Set these in `appsettings.json` or environment variables:
   `Billing__Provider=Stripe`, `Billing__StripeSecretKey=sk_test_...`, `Billing__StripePrices__Pro=price_...`, `Billing__StripePrices__Business=price_...`
3. Forward webhooks: `stripe listen --forward-to localhost:5090/api/billing/webhook`, and put the `whsec_...` it prints in `Billing__WebhookSecret`.

## Run with SQL Server

`docker compose up --build` starts SQL Server 2022 Developer edition and the app on http://localhost:8080. Starting SQL Server means you accept its EULA, so first create a `.env` file with `ACCEPT_EULA=Y`.

## Tests

```bash
dotnet test
```

14 integration tests run the real app against a temporary SQLite database:

- query filter returns only the current tenant's rows; new rows are stamped; cross-tenant writes throw
- another workspace's project page is 404; anonymous users go to sign-in
- Members can't open billing; only platform admins open `/admin`
- the Free plan blocks the 4th project; signup creates a workspace and its Owner
- webhooks: wrong signature rejected, old (replayed) events rejected, retried event processed once, payment failure sets past due, cancellation moves to Free
- API: missing key 401, Free plan 403, Pro key sees only its own projects and can create
- one-click demo sign-in works only for seeded demo accounts, and only in Development

## Project layout

```
src/TenantKit.Core     Entities, plans and limits
src/TenantKit.Web      Blazor pages, EF Core DbContext with tenant filters, Identity, billing, webhooks, REST API
  Data/                AppDbContext (global query filters), TenantContext, claims, seed data
  Billing/             Stripe and simulated providers, webhook handler, signature helper
  Endpoints/           Account, app actions, billing and /api/v1 endpoints
  Components/          Blazor layouts, pages and the interactive TaskBoard
tests/TenantKit.Tests  xUnit integration tests with WebApplicationFactory
```

## Screenshots

| | |
| --- | --- |
| ![01-login-demo-accounts.png](docs/screenshots/01-login-demo-accounts.png) Sign-in with one-click demo accounts for each role | ![03-projects.png](docs/screenshots/03-projects.png) Projects in the workspace, with progress |
| ![04-live-task-board.png](docs/screenshots/04-live-task-board.png) Live work-item board (Blazor Interactive Server) | ![05-team-roles.png](docs/screenshots/05-team-roles.png) Team with Owner, Admin and Member roles, invite links |
| ![06-billing.png](docs/screenshots/06-billing.png) Billing: current plan, usage and history | ![07-api-key.png](docs/screenshots/07-api-key.png) Per-workspace API key, shown once, stored hashed |
| ![08-free-plan-limit.png](docs/screenshots/08-free-plan-limit.png) Free plan limit reached: create is blocked | ![09-test-checkout.png](docs/screenshots/09-test-checkout.png) Test checkout that sends a signed Stripe event |
| ![10-upgraded-by-webhook.png](docs/screenshots/10-upgraded-by-webhook.png) Plan upgraded by the verified webhook | ![11-platform-admin.png](docs/screenshots/11-platform-admin.png) Platform admin: MRR, plan mix, webhook events |
| ![12-swagger.png](docs/screenshots/12-swagger.png) REST API documented in Swagger | ![00-landing.png](docs/screenshots/00-landing.png) Public landing page with pricing |

All data is generated. No real customer data is used.

See also: [OpsDesk](https://github.com/Teeefa7/opsdesk), an ASP.NET Core + Angular admin portal, and [SQL Server Tuning Lab](https://github.com/Teeefa7/sql-tuning-lab).
