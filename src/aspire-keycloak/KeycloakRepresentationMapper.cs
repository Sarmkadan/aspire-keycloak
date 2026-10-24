using System.Text.Json.Nodes;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Maps declarative realm and client definitions to Keycloak Admin REST representations.
/// All methods are pure: they perform no I/O.
/// </summary>
public static class KeycloakRepresentationMapper
{
    /// <summary>
    /// Builds the realm representation sent to the Keycloak Admin REST API.
    /// </summary>
    /// <param name="realm">Realm definition to map.</param>
    /// <returns>A <see cref="JsonObject"/> with <c>realm</c>, <c>displayName</c> (when set) and <c>enabled</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="realm"/> is <c>null</c>.</exception>
    public static JsonObject ToRealmRepresentation(KeycloakRealmDefinition realm)
    {
        ArgumentNullException.ThrowIfNull(realm);

        var representation = new JsonObject
        {
            ["realm"] = realm.Name,
            ["enabled"] = realm.Enabled,
        };

        if (realm.DisplayName is not null)
        {
            representation["displayName"] = realm.DisplayName;
        }

        return representation;
    }

    /// <summary>
    /// Builds the client representation sent to the Keycloak Admin REST API.
    /// A client without a secret is mapped as a public client.
    /// </summary>
    /// <param name="client">Client definition to map.</param>
    /// <returns>A <see cref="JsonObject"/> describing an OpenID Connect client.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <c>null</c>.</exception>
    public static JsonObject ToClientRepresentation(KeycloakClientDefinition client)
    {
        ArgumentNullException.ThrowIfNull(client);

        var representation = new JsonObject
        {
            ["clientId"] = client.ClientId,
            ["enabled"] = true,
            ["protocol"] = "openid-connect",
            ["publicClient"] = client.Secret is null,
        };

        if (client.Secret is not null)
        {
            representation["secret"] = client.Secret;
        }

        representation["redirectUris"] = ToJsonArray(client.RedirectUris);
        representation["webOrigins"] = ToJsonArray(client.WebOrigins);
        representation["standardFlowEnabled"] = true;
        representation["directAccessGrantsEnabled"] = false;

        return representation;
    }

    private static JsonArray ToJsonArray(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
        {
            array.Add(value);
        }

        return array;
    }
}
