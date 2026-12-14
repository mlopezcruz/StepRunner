![CI](https://github.com/mlopezcruz/StepRunner/actions/workflows/ci.yml/badge.svg)

# StepRunner

A JSON-driven browser automation engine in C#. Workflows are described as data (fill this field, pick that option, wait for the result), so adding a new form means writing a step file, not new code.

Built with .NET 11, Microsoft Playwright, Polly, xUnit and Moq. It runs locally, and in Azure as a queue-triggered worker behind a Minimal API, with an Angular dashboard, infrastructure as code (Bicep) and CI/CD on GitHub Actions.

**Highlights:** unit, integration and end-to-end tests · Minimal API with dependency injection · Angular dashboard (TypeScript, RxJS, Vitest) · Azure Container Apps, Storage, Key Vault and managed identities · no stored passwords anywhere

## How it works

```mermaid
flowchart LR
    A[Step file JSON] --> B[StepLoader<br/>parse + validate]
    B --> C[StepRunner<br/>templating + Polly retries]
    C --> D[IBrowserDriver]
    D --> E[PlaywrightDriver<br/>real Chromium]
    D --> F[FakeBrowserDriver<br/>unit tests]
```

**Example step file**

```json
[
  { "action": "Fill",   "selector": "#carrier", "value": "{{CarrierName}}" },
  { "action": "Select", "selector": "#state",   "value": "{{State}}" },
  { "action": "Click",  "selector": "#permit-type" },
  { "action": "Click",  "selector": "#permit-type li[data-value='{{PermitType}}']" },
  { "action": "Click",  "selector": "#submit" },
  { "action": "WaitFor", "selector": "#result", "timeoutMs": 5000 },
  { "action": "AssertText", "selector": "#result", "value": "Order submitted: {{PermitType}} permit for {{CarrierName}} ({{State}})" }
]
```

Supported actions: `Fill`, `Click`, `Select`, `WaitFor`, `AssertText`. Values like `{{CarrierName}}` are filled from input data at run time.

## Design decisions

- **The engine never touches the browser directly.** `StepRunner` only talks to `IBrowserDriver`. This keeps the core logic fast to unit test with a fake driver, and makes the browser library replaceable (Playwright today, Selenium tomorrow).
- **Retries are selective.** Flaky browser errors are retried with a Polly policy; failed assertions and cancellation are not, because retrying a wrong answer only hides bugs.
- **Fail early, fail clearly.** Step files are validated before anything runs, missing variables throw before the browser is touched, and failures report the exact step number.
- **E2E tests run against a local test site,** not someone else's website, so they're deterministic. The page includes a custom (non-`<select>`) dropdown and a delayed result to mirror real-world portals.
- **Failures are debuggable.** Every E2E run records a Playwright trace; CI uploads it when a test fails.

## Project layout

| Path | What's in it |
|---|---|
| `src/StepRunner.Core` | Step model, JSON loader and validation, templating, runner with Polly retries |
| `src/StepRunner.Playwright` | `IBrowserDriver` implementation using Microsoft Playwright |
| `src/StepRunner.Worker` | Queue-triggered worker: runs jobs, records results, uploads failure traces |
| `src/StepRunner.Api` | Minimal API for submitting jobs and reading results |
| `tests/StepRunner.Core.Tests` | Unit tests (xUnit, Moq, a hand-written fake driver) |
| `tests/StepRunner.E2E.Tests` | End-to-end tests driving real Chromium |
| `tests/StepRunner.Api.Tests` | API integration tests (WebApplicationFactory, fakes swapped in through DI) |
| `web/` | Angular dashboard: submit jobs and watch their status (TypeScript, RxJS, Vitest) |
| `testsite/` | Local HTML pages and step files used by the tests and the worker |
| `infra/main.bicep` | All Azure infrastructure as code |

## Running it

Requires the .NET 11 SDK.

```powershell
dotnet build
pwsh tests/StepRunner.E2E.Tests/bin/Debug/net11.0/playwright.ps1 install chromium
dotnet test
```

Dashboard (requires Node 26):

```powershell
cd web
npm ci
npx ng test --watch=false
```

Coverage report:

```powershell
dotnet test --collect:"XPlat Code Coverage"
reportgenerator -reports:"tests/**/coverage.cobertura.xml" -targetdir:coverage-report -filefilters:"-*.g.cs"
```

## CI/CD

- **CI** (`ci.yml`): every push and pull request to `main` builds the solution and runs unit, integration and E2E tests, with a coverage summary on the run page and test results as downloadable artifacts. Playwright traces are uploaded when a test fails. A second job runs the Angular dashboard's Vitest tests and a production build.
- **Deploy** (`deploy.yml`): every push to `main` runs unit tests, builds the worker and API images tagged with the commit SHA, previews infrastructure changes with what-if, and deploys the Bicep template to Azure.

![The deploy pipeline: test, then build, then deploy.](docs/images/deploy-graph.png)

*Every push to `main` runs tests, builds both images and deploys the infrastructure.*

## Releases (CD)

Pushing a version tag (for example `v1.0.0`) triggers the release workflow: it builds, runs all tests, packs `StepRunner.Core` and `StepRunner.Playwright` as NuGet packages, and publishes them to a GitHub Release.

## StepRunner Cloud (Azure)

The worker also runs in Azure as a queue-triggered job. Submit a job through the API (or drop a message on the queue), and a container starts, runs the steps in headless Chromium, records the result and exits.

```mermaid
flowchart LR
    C["Client"] -->|"X-Api-Key"| API["Minimal API<br/>Container App"]
    API -->|send| Q["Storage Queue<br/>jobs"]
    API -->|read| T
    Q -->|event trigger| JOB["Container Apps Job<br/>worker + Chromium"]
    KV["Key Vault<br/>site credentials + API key"] --> JOB
    KV --> API
    JOB --> T["Table Storage<br/>job results"]
    JOB --> B["Blob Storage<br/>failure traces"]
    JOB -->|after 3 failures| P["Queue<br/>jobs-poison"]
    GH["GitHub Actions<br/>test → build → deploy"] -->|OIDC + Bicep| ACR["Container Registry"]
    ACR --> API
    ACR --> JOB
```

**How it's built**

- **Event-driven:** Container Apps scales from zero when messages arrive; nothing runs (or costs) while the queue is empty.
- **Reliable:** failed jobs retry automatically via queue visibility timeouts; after 3 attempts they move to a poison queue.
- **Debuggable:** every attempt writes a result row; failures upload a Playwright trace you can replay at trace.playwright.dev.
- **No passwords anywhere:** the worker uses a managed identity; GitHub deploys through OIDC federation; site credentials live in Key Vault.
- **Least privilege:** each identity gets only the roles it needs, scoped to one resource (e.g. the worker can read secrets but not write them).
- **Infrastructure as code:** `infra/main.bicep` defines everything; every push to `main` runs tests, builds the worker and API images tagged with the commit SHA, previews the change with what-if, and deploys.

![A job that failed on attempt 1 and succeeded on attempt 2.](docs/images/RetrySuccess2.png)

*Attempt 1 failed because a Key Vault credential was missing. After adding it, the automatic retry succeeded with no resend.*

![A failed job replayed in the Playwright trace viewer.](docs/images/failure-trace.png)

*Failed jobs upload a Playwright trace, so I can replay exactly what the browser saw. Here, the requested permit type didn't exist in the dropdown.*

**Example job message.** The message names a credential; it never contains one:

```json
{ "jobId": "kv-002", "startPage": "login.html", "stepsFile": "login-steps.json", "credentialSecret": "acme-portal" }
```

### API

| Method | Route | What it does |
|---|---|---|
| `GET` | `/health` | Health check (no key needed) |
| `POST` | `/jobs` | Validates and queues a job; returns `202 Accepted` with a `Location` header |
| `GET` | `/jobs/{jobId}` | Returns the job's status and every attempt |

All `/jobs` routes require an `X-Api-Key` header.

**Submit a job**

```http
POST /jobs
X-Api-Key: <key>
Content-Type: application/json

{ "jobId": "demo-001", "variables": { "CarrierName": "Acme Hauling", "State": "TX", "PermitType": "Oversize" } }
```

```json
{ "jobId": "demo-001", "status": "Queued" }
```

**Check the result**

```http
GET /jobs/demo-001
X-Api-Key: <key>
```

```json
{
  "jobId": "demo-001",
  "status": "Succeeded",
  "attempts": [ { "attempt": 1, "status": "Succeeded", "durationMs": 3100, "error": "" } ]
}
```

**Design notes**

- **Dependency injection throughout:** endpoints depend on `IJobQueue` and `IJobResultStore`, so integration tests host the real app in memory with fakes swapped in.
- **Input validation:** job IDs are restricted, and file names can't contain paths, so `../secrets.json` is rejected with `400`.
- **API key from Key Vault:** fails closed if missing outside development, and is compared in constant time.
- **Least privilege:** the API's identity can only *send* queue messages and *read* results. It can't read the queue, write results or touch traces.
- **Non-root container,** scaling to zero when idle.

![Submitting a job through the API, then reading its result.](docs/images/api-call.png)

*A job submitted through the API, then processed by the cloud worker in about 3 seconds.*

### Dashboard (Angular)

An Angular 22 app in `web/` for submitting jobs and watching them run.

- **Submit form:** a reactive form with the same rules as the API's `SubmitJobRequest.Validate()`, key/value variables, and the API's own validation errors shown when it rejects a request.
- **Live status:** polls `GET /jobs/{id}` every 3 seconds with RxJS, treats `404` as "still queued", follows automatic retries, and stops once the job succeeds or reaches 3 failed attempts.
- **Recent jobs:** the last 10 jobs submitted from this browser, since the API has no list endpoint.
- **Tested:** Vitest unit tests cover the API service, the form and the status page (fake timers keep the polling tests instant). CI runs them plus a production build on every push.

![Submitting a job from the dashboard.](docs/images/dashboard-submit.png)

![A job's live status page, with each attempt listed.](docs/images/dashboard-status.png)

**Running it locally**

```powershell
# Terminal 1: the API (uses your az login to reach Azure Storage)
$env:QUEUE_URL = "https://<storage-account>.queue.core.windows.net/jobs"
$env:RESULTS_TABLE_URL = "https://<storage-account>.table.core.windows.net"
dotnet run --project src/StepRunner.Api --launch-profile http

# Terminal 2: the dashboard at http://localhost:4200
cd web
npm ci
npx ng serve
```

The Angular dev server proxies `/jobs` and `/health` to the API, so no CORS setup is needed. The dashboard runs locally only: in Development the API needs no key, and a browser app can't keep an API key secret, so a public version would need real user sign-in instead.

### Deploy your own copy

1. Create an Azure subscription, a resource group, and an Entra ID app registration trusted by your repo's `main` branch (OIDC federated credential).
2. Add repo secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, and repo variables `ACR_NAME`, `DEPLOY_SP_OBJECT_ID`, `DEVELOPER_OBJECT_ID`.
3. Give the app registration **Contributor** and **Role Based Access Control Administrator** on the resource group.
4. Run the **Build and deploy** workflow once to create the resources, add an `api-key` secret to the new Key Vault, then run the workflow again so the API picks it up.

**Tear down and rebuild**

```powershell
az group delete --name rg-steprunner-iac --yes
az keyvault purge --name <vault-name>   # vaults are soft-deleted for 7 days
```

Recreate the resource group and run the Build and deploy workflow to rebuild everything from code.

## Background

This is a clean-room demo inspired by production work automating permit ordering across 40+ U.S. state DOT portals. No proprietary code is included.

**Author:** Michael Lopez · [LinkedIn](https://www.linkedin.com/in/michaellopezdev) · michael.lopez.dev@gmail.com
