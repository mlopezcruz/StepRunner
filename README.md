![CI](https://github.com/mlopezcruz/StepRunner/actions/workflows/ci.yml/badge.svg)

# StepRunner

A JSON-driven browser automation engine in C#. Workflows are described as data (fill this field, pick that option, wait for the result), so adding a new form means writing a step file, not new code.

Built with .NET 11, Microsoft Playwright, Polly, xUnit and Moq, with CI on GitHub Actions.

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
| `testsite/` | Local HTML pages and step files used by the tests and the worker |
| `infra/main.bicep` | All Azure infrastructure as code |

## Running it

Requires the .NET 11 SDK.

```powershell
dotnet build
pwsh tests/StepRunner.E2E.Tests/bin/Debug/net11.0/playwright.ps1 install chromium
dotnet test
```

Coverage report:

```powershell
dotnet test --collect:"XPlat Code Coverage"
reportgenerator -reports:"tests/**/coverage.cobertura.xml" -targetdir:coverage-report -filefilters:"-*.g.cs"
```

## CI

Every push and pull request to `main` runs on GitHub Actions: build, unit and E2E tests, a coverage summary on the run page, and test results as downloadable artifacts. Playwright traces are uploaded when a test fails.

## Releases (CD)

Pushing a version tag (for example `v1.0.0`) triggers the release workflow: it builds, runs all tests, packs `StepRunner.Core` and `StepRunner.Playwright` as NuGet packages, and publishes them to a GitHub Release.

## StepRunner Cloud (Azure)

The worker also runs in Azure as a queue-triggered job. Drop a job message on a queue, and a container starts, runs the steps in headless Chromium, records the result and exits.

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

**Example job message.** The message names a credential; it never contains one:

```json
{ "jobId": "kv-002", "startPage": "login.html", "stepsFile": "login-steps.json", "credentialSecret": "acme-portal" }
```

**How it's built**

- **Event-driven:** Container Apps scales from zero when messages arrive; nothing runs (or costs) while the queue is empty.
- **Reliable:** failed jobs retry automatically via queue visibility timeouts; after 3 attempts they move to a poison queue.
- **Debuggable:** every attempt writes a result row; failures upload a Playwright trace you can replay at trace.playwright.dev.
- **No passwords anywhere:** the worker uses a managed identity; GitHub deploys through OIDC federation; site credentials live in Key Vault.
- **Least privilege:** each identity gets only the roles it needs, scoped to one resource (e.g. the worker can read secrets but not write them).
- **Infrastructure as code:** `infra/main.bicep` defines everything; every push to `main` runs tests, builds an image tagged with the commit SHA, previews the change with what-if, and deploys.

**Tear down and rebuild**

```powershell
az group delete --name rg-steprunner-iac --yes
az keyvault purge --name <vault-name>   # vaults are soft-deleted for 7 days
```

Recreate the resource group and run the Build and deploy workflow to rebuild everything from code.

![A job submitted through the API, then processed by the cloud worker in about 3 seconds.](docs/images/api-call.png)
![Every push to main runs tests, builds both images and deploys the Bicep infrastructure.](docs/images/deploy-graph.png)
![Attempt 1 failed because a credential was missing; after adding it to Key Vault, the automatic retry succeeded.](docs/images/RetrySuccess2.png)
![Failed jobs upload a Playwright trace, so I can replay exactly what the browser saw.](docs/images/failure-trace.png)

## Background

This is a clean-room demo inspired by production work automating permit ordering across 40+ U.S. state DOT portals. No proprietary code is included.
