# Contributing

## Build and test

```bash
dotnet build
dotnet test
```

Warnings are errors and every public member needs an XML doc comment, so a clean `dotnet build` is the bar.

## Pull requests

1. Branch from `main`, one topic per PR.
2. Add or update tests in `tests/aspire-keycloak.Tests` for behaviour changes.
3. Keep provisioning code idempotent and free of hard-coded sleeps.
4. Follow `.editorconfig` (file-scoped namespaces, braces required, 4 spaces).
5. Describe what changed and why in the PR body; link the issue if there is one.

Commit messages use Conventional Commits (`feat:`, `fix:`, `docs:`, `test:`, `chore:`).
