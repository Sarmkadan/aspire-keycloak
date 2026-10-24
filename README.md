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

## Realm configuration

Realms and clients are plain objects collected in `KeycloakOptions.Realms`. Nothing is sent to Keycloak until the instance reports healthy. After that, each realm is created or updated in declaration order.

- `KeycloakRealmDefinition` holds the realm `Name`, `DisplayName`, `Enabled`, `Clients` and `ImportFilePath`.
- `KeycloakClientDefinition` holds the `ClientId`, `Secret`, `RedirectUris` and `WebOrigins`. A `null` secret makes the client public.

Realm names must not contain `/`, `\`, `?`, `#` or whitespace. Client ids must be unique within a realm and must not contain whitespace. A redirect URI must be an absolute URI or end in `*`. A web origin must be an absolute URI, `+` or `*`. `Validate()` reports violations with a message that names the realm.

### Confidential client

Use `WithRealm` to add the realm and `WithClient` to add a client to it. Read the secret from the environment or a secret store, not from source code.

```csharp
var keycloak = new KeycloakOptions()
    .WithRealm("shop", realm => realm
        .WithClient("shop-web", client =>
        {
            client.Secret = Environment.GetEnvironmentVariable("SHOP_WEB_CLIENT_SECRET")
                ?? throw new InvalidOperationException("SHOP_WEB_CLIENT_SECRET is not set.");
            client.RedirectUris.Add("https://localhost:7001/signin-oidc");
            client.WebOrigins.Add("https://localhost:7001");
        }));
```

### Realm import from an export file

Set `ImportFilePath` to a Keycloak realm export JSON file. The import overwrites the realm with the contents of that file, so its clients come from the export and not from `WithClient`. `KeycloakRealmDefinition.Validate()` rejects a realm that sets `ImportFilePath` and also declares clients, so use one approach per realm.

```csharp
var keycloak = new KeycloakOptions()
    .WithRealm("shop", realm =>
    {
        realm.ImportFilePath = "realms/shop-export.json";
    });
```

### Explicit or generated admin credentials

`WithAdminCredentials` sets the bootstrap admin user and password. The password must not be empty. If `AdminPassword` stays `null`, a random 32-character password is generated instead.

```csharp
// Explicit: the password comes from the environment.
var explicitAdmin = new KeycloakOptions()
    .WithAdminCredentials(
        "keycloak-admin",
        Environment.GetEnvironmentVariable("KEYCLOAK_ADMIN_PASSWORD")
            ?? throw new InvalidOperationException("KEYCLOAK_ADMIN_PASSWORD is not set."));

// Generated: leave AdminPassword null and a random password is created.
var generatedAdmin = new KeycloakOptions();
```

### KeycloakOptions reference

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Image` | `string` | `quay.io/keycloak/keycloak` | Container image used to run Keycloak. |
| `Tag` | `string` | `26.0` | Image tag, which is the Keycloak version. |
| `HttpPort` | `int?` | `null` | Host port for the HTTP endpoint. `null` lets Aspire pick a free port. |
| `AdminUsername` | `string` | `admin` | Bootstrap admin user name. |
| `AdminPassword` | `string?` | `null` | Bootstrap admin password. `null` generates a random one. |
| `DevelopmentMode` | `bool` | `true` | Runs `start-dev` instead of production mode. |
| `Realms` | `IList<KeycloakRealmDefinition>` | empty list | Realms created or updated after the instance is healthy. |
| `StartupTimeout` | `TimeSpan` | `120` seconds | How long the health check waits for readiness before the resource fails. |

## Installation

```bash
dotnet add package aspire-keycloak
```

Requires .NET 9 and a container runtime (Docker or Podman) on the development machine.

## Status

Early scaffold. Public API shape is defined (`IKeycloakResource`, `IKeycloakHealthCheck`, `IKeycloakRealmProvisioner`, `KeycloakOptions`); implementations are stubs.

## License

MIT - see [LICENSE](LICENSE).
