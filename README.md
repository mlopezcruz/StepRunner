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
| `src/StepRunner.Core` | Step model, JSON loader and validation, templating, runner |
| `src/StepRunner.Playwright` | `IBrowserDriver` implementation using Microsoft Playwright |
| `tests/StepRunner.Core.Tests` | Unit tests (xUnit, Moq, a hand-written fake driver) |
| `tests/StepRunner.E2E.Tests` | End-to-end tests driving real Chromium |
| `testsite/` | Local HTML form and step file used by the E2E tests |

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

## Background

This is a clean-room demo inspired by production work automating permit ordering across 40+ U.S. state DOT portals. No proprietary code is included.
