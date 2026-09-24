# aspire-keycloak

Keycloak as a first-class .NET Aspire resource with health checks and auto-realm setup.

Spin up Keycloak from your Aspire app host, wait until it is actually ready (not just "container started"), and have realms and OIDC clients provisioned declaratively before your APIs boot. Dependent projects get a ready-to-use authority URL via a connection string.

## Features

- Keycloak container as an Aspire resource with a single `AddKeycloak(...)` call
- Readiness gating on `/health/ready` instead of a fixed sleep
- Declarative realms and OIDC clients, provisioned idempotently through the Admin REST API
- Realm import from Keycloak export JSON
- Generated admin password stored as an Aspire parameter, or explicit credentials
- Authority and connection-string helpers for `WithReference(...)`
- Development (`start-dev`) and production modes

## Quick start

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var keycloak = builder.AddKeycloak("keycloak", options => options
    .WithAdminCredentials("admin", "admin")
    .WithRealm("shop", realm => realm
        .WithClient("shop-api")
        .WithClient("shop-web", client =>
        {
            client.RedirectUris.Add("https://localhost:7001/signin-oidc");
            client.WebOrigins.Add("https://localhost:7001");
        })));

builder.AddProject<Projects.Shop_Api>("api")
    .WithReference(keycloak, realm: "shop", clientId: "shop-api")
    .WaitFor(keycloak);

builder.Build().Run();
```

In the API project the authority is available as `ConnectionStrings:keycloak`:

```text
Endpoint=http://localhost:8080;Realm=shop;ClientId=shop-api
```

## Installation

```bash
dotnet add package aspire-keycloak
```

Requires .NET 9 and a container runtime (Docker or Podman) on the development machine.

## Status

Early scaffold. Public API shape is defined (`IKeycloakResource`, `IKeycloakHealthCheck`, `IKeycloakRealmProvisioner`, `KeycloakOptions`); implementations are stubs.

## License

MIT - see [LICENSE](LICENSE).
