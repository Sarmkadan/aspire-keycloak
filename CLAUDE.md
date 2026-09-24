# aspire-keycloak

Keycloak as a first-class .NET Aspire resource: health-gated startup + declarative realm provisioning.

## Commands

```bash
dotnet build                 # TreatWarningsAsErrors is on; XML docs required on public API
dotnet test                  # xunit, tests/aspire-keycloak.Tests
dotnet pack src/aspire-keycloak -c Release
```

## Layout

- `src/aspire-keycloak/` - library, namespace `Aspire.Hosting.Keycloak`, PackageId `aspire-keycloak`
- `tests/aspire-keycloak.Tests/` - xunit tests
- `Directory.Build.props` - shared compiler settings (nullable, latest C#, warnings as errors)

## Architecture

- `KeycloakOptions` / `KeycloakRealmDefinition` / `KeycloakClientDefinition` - declarative config, no I/O
- `IKeycloakHealthCheck` - probes `/health/ready`, `WaitUntilReadyAsync` gates provisioning
- `IKeycloakRealmProvisioner` - idempotent realm/client upsert via Admin REST API, realm import
- `IKeycloakResource` / `KeycloakResource` - the Aspire resource; `InitializeAsync` = wait for health, then provision
- `KeycloakResourceBuilderExtensions` - fluent `WithRealm` / `WithClient` / `WithAdminCredentials`

Startup order: container up -> health ready -> realms provisioned -> dependents released (`WaitFor`).

## Conventions

- File-scoped namespaces, braces always, 4 spaces, `_camelCase` private fields (enforced by .editorconfig)
- Every public member has XML docs (build fails otherwise)
- Config classes are plain POCOs; all network calls go through the interfaces so they can be faked in tests
- Provisioning must be idempotent: re-running the app host against an existing realm updates, never duplicates or fails
- No hard sleep for readiness; poll the health endpoint with `StartupTimeout`
- Do not add `Aspire.Hosting` package reference until the actual resource integration is implemented (keeps scaffold buildable)
