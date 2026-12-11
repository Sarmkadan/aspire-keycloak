# Tests

## Unit tests

```bash
dotnet test tests/aspire-keycloak.Tests
```

These run against stub `HttpMessageHandler`s and need no Keycloak instance.

## Live Keycloak tests

Tests in `aspire-keycloak.Tests/Live` check the HTTP contract the library assumes (token endpoint, health endpoint,
Admin REST realm and client calls, realm import) against a real Keycloak. They are skipped unless the environment
variables below are set, so the default run does not need Docker.

Start a local Keycloak 26.0 instance. The ports are bound to localhost only:

```bash
export KC_BOOTSTRAP_ADMIN_PASSWORD='<choose-a-password>'
docker run --rm --name keycloak-live-tests \
  -p 127.0.0.1:8080:8080 -p 127.0.0.1:9000:9000 \
  -e KC_BOOTSTRAP_ADMIN_USERNAME=admin \
  -e KC_BOOTSTRAP_ADMIN_PASSWORD \
  quay.io/keycloak/keycloak:26.0 start-dev --health-enabled=true
```

Use the same password in the test environment and run the tests from another shell:

```bash
export KEYCLOAK_TEST_URL=http://127.0.0.1:8080
export KEYCLOAK_TEST_MANAGEMENT_URL=http://127.0.0.1:9000
export KEYCLOAK_TEST_ADMIN_PASSWORD='<the same password>'
dotnet test tests/aspire-keycloak.Tests --filter "Category=Live"
```

Stop the container when you are done. `--rm` removes it on stop. Do not publish the ports on a public interface.

### Environment variables

| Variable | Required | Default | Purpose |
|---|---|---|---|
| `KEYCLOAK_TEST_URL` | yes | none | Main HTTP endpoint, for example `http://127.0.0.1:8080`. |
| `KEYCLOAK_TEST_ADMIN_PASSWORD` | yes | none | Password of the bootstrap admin user. It is never logged. |
| `KEYCLOAK_TEST_MANAGEMENT_URL` | no | value of `KEYCLOAK_TEST_URL` | Endpoint that serves `/health/ready`. On Keycloak 26 this is port 9000. |
| `KEYCLOAK_TEST_ADMIN_USER` | no | `admin` | Admin user name. |

If `KEYCLOAK_TEST_URL` or `KEYCLOAK_TEST_ADMIN_PASSWORD` is missing or empty, every live test is reported as skipped.

Each test creates its own realms named `it-` plus 12 hex characters, and deletes them in its teardown.

### Known failing test

`ResourceInitialize_EndToEnd_AuthorityServesDiscoveryDocument` fails against Keycloak 26.0. `KeycloakResource.InitializeAsync`
polls `/health/ready` on the main address, but on 26.0 that path is served only on the management port (9000). The test
keeps the intended assertion and documents the defect in a comment. Until the library accepts a separate management
address, expect this one failure.

### Running only the live-test namespace

```bash
dotnet test tests/aspire-keycloak.Tests --filter "FullyQualifiedName~aspire_keycloak.Tests.Live"
```

With the variables unset, this runs the always-on `LiveKeycloakFactAttribute_WithoutEnvironment_IsSkipped` test and skips the rest.
