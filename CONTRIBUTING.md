# Contributing

Thanks for helping. Gestrel intercepts global input, so the bar for reliability is high. Please read [specs/000-constitution.md](specs/000-constitution.md) first.

## Build and test

Requirements: Windows 11, .NET 10 SDK (pinned in `global.json`), and Visual Studio, Rider, or VS Code.

```bash
dotnet build
dotnet test   # integration tests skip themselves unless GESTREL_INTEGRATION=1
dotnet format --verify-no-changes
dotnet run --project tools/Gestrel.Replay -- eval tests/corpus
dotnet run --project tools/Gestrel.Replay -- trace --specs specs --tests tests
dotnet run --project src/Gestrel.Daemon -- --dev
```

- `--dev` uses `%AppData%\Gestrel-dev` and its own single-instance name, so it can run next to an installed copy.
- **Don't set breakpoints in hook callbacks.** Windows removes a hook whose callback stalls, and the mouse lags. Debug input logic by replaying event streams with `dotnet run --project tools/Gestrel.Replay -- replay tests/corpus/events/<file>.jsonl`, or run the daemon with `--no-swallow` to log decisions without intercepting anything.
- Integration tests need an interactive desktop: `set GESTREL_INTEGRATION=1` and then `dotnet test tests/Gestrel.Integration.Tests`.
- Without NuGet access, the unit tests still run through the bundled xUnit shim: `dotnet build tests/Gestrel.Core.Tests -p:UseXunitShim=true` and then run the built dll.

## Spec-driven workflow

1. Behaviour changes start in `specs/NNN-*/spec.md` and are merged first.
2. Every test names the requirements it verifies: `[Trait("Req", "FR-02")]`. CI fails if an `auto` requirement has no test.
3. If the spec turns out to be infeasible, change the spec rather than quietly diverging in code.

## Commits and PRs

- [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `docs:` …), and update `CHANGELOG.md`.
- Fill in the PR template, including the related requirement ids.

## Contributing gesture samples

Real-world samples improve recognition more than anything else. See [tests/corpus/README.md](tests/corpus/README.md). Samples must not contain anything that identifies you, and the recorder stores only stroke coordinates.
