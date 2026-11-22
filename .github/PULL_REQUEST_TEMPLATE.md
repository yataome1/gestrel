## What and why

## Checklist

- [ ] Related requirement ids: `FR-…` / `NFR-…`
- [ ] `specs/` updated and merged first (behaviour changes)
- [ ] Tests carry `[Trait("Req", "…")]` for every requirement touched
- [ ] `dotnet format --verify-no-changes` and `dotnet test` pass locally
- [ ] Hook path still allocation-free (no new code in `InputStateMachine.Process` that allocates)
- [ ] `CHANGELOG.md` updated
