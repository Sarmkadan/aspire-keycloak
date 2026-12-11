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

## Readiness and health checks

A container being up does not mean Keycloak can serve requests, so the resource waits for readiness before it touches the Admin API. The wait is done by `IKeycloakHealthCheck`, whose default implementation (`HttpKeycloakHealthCheck`) probes `GET {base}/health/ready`.

The probe only works when Keycloak's health endpoints are enabled. The resource sets `KC_HEALTH_ENABLED=true` on the container, so you do not need to configure it yourself.

### Health status values

`CheckAsync` maps one probe to a `KeycloakHealthStatus`:

- `Unreachable`: no HTTP response was received. This covers transport failures and the client's own request timeout. The instance is not listening yet, or cannot be reached.
- `Starting`: the endpoint returned HTTP 503 and the body reports `"status":"DOWN"`. Keycloak is up but still starting, for example while it runs database migrations.
- `Ready`: the endpoint returned a success status and the body does not report `DOWN`. The instance can serve requests.
- `Unhealthy`: any other result. That includes a success status whose body reports `DOWN`, a 503 without a `DOWN` body, and other error codes. A non-JSON body is treated as carrying no status, so the HTTP status code decides the outcome.

### How `WaitUntilReadyAsync` waits

`WaitUntilReadyAsync` calls `CheckAsync` repeatedly, once per second by default, and returns as soon as the status is `Ready`. Any other status keeps it polling, with two exceptions:

- If `Unhealthy` is observed three times in a row, it throws `InvalidOperationException` and stops early. Any other status resets that count.
- If the timeout elapses, it throws `TimeoutException`. The message includes the base address and the last observed status.

The timeout is `KeycloakOptions.StartupTimeout`, which defaults to 120 seconds. Raise it on slow machines, as shown below.

```csharp
// Slow CI runners often need more time for the first start and migrations.
var keycloakOptions = new KeycloakOptions
{
    StartupTimeout = TimeSpan.FromMinutes(5),
};
```

### Startup order

The resource runs its startup steps in this order:

1. The container starts.
2. The health check waits until `/health/ready` reports `Ready`.
3. Realms and clients are provisioned in declaration order.
4. Dependents are released. Projects that declare `.WaitFor(keycloak)` start only after step 3.

### Consuming the connection string

The API receives `ConnectionStrings:keycloak` in the form `Endpoint=...;Realm=...;ClientId=...`. Parse it with `KeycloakConnectionString.Parse` and use the `Authority` property, which is `{Endpoint}/realms/{Realm}`.

```csharp
using Aspire.Hosting.Keycloak;
using Microsoft.AspNetCore.Authentication.JwtBearer;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("keycloak")
    ?? throw new InvalidOperationException("ConnectionStrings:keycloak is not set.");
var keycloak = KeycloakConnectionString.Parse(connectionString);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = keycloak.Authority.AbsoluteUri;
    });
```

`Parse` throws `FormatException` when `Endpoint` or `Realm` is missing, or when `Endpoint` is not an absolute URI. Use `TryParse` if you prefer to handle that case without an exception.

## Troubleshooting

- **Timeout on first run (image pull):** the first start downloads the Keycloak image, and the first boot can take longer than the default 120 seconds on a slow network or disk. Pre-pull the image with `docker pull quay.io/keycloak/keycloak:26.0`, or raise `StartupTimeout` as shown above.
- **503 `Starting` for a long time:** Keycloak is still starting, usually running database migrations. The health check keeps polling while the status is `Starting`, so wait for the migrations to finish. If it never leaves `Starting`, check the Keycloak container logs for errors.
- **401 from the Admin API:** the admin token request was rejected, so `AdminUsername` or `AdminPassword` does not match the Keycloak instance. The exception message names the user and the Keycloak error, for example `Keycloak rejected the admin token request for user 'admin' at '...': 401 Unauthorized (invalid_grant: Invalid user credentials).` `invalid_grant` with `Invalid user credentials` means the password is wrong for that user. The password itself is never included in the message. Check the values passed to `WithAdminCredentials` or the defaults in `KeycloakOptions`. If the instance was started earlier with other credentials, those credentials still apply.

## Installation

```bash
dotnet add package aspire-keycloak
```

Requires .NET 9 and a container runtime (Docker or Podman) on the development machine.

## Status

Early scaffold. Public API shape is defined (`IKeycloakResource`, `IKeycloakHealthCheck`, `IKeycloakRealmProvisioner`, `KeycloakOptions`); implementations are stubs.

## License

MIT - see [LICENSE](LICENSE).
