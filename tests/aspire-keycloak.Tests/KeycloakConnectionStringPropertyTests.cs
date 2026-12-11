using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakConnectionStringPropertyTests
{
    private const int Iterations = 2000;
    private const int Seed = 12345;

    private static readonly string[] FixedTokens =
    [
        "Endpoint", "endpoint", "Realm", "ClientId", "=", ";", " ", "\t",
        "http://localhost:8080", "https://kc.example.com/auth/", "/relative", "ftp://x", "",
        "\u00E9", "\u00A0", "\u2028", "\uD83D\uDE00", "\uD800", "\uDC00",
    ];

    private static readonly string[] Endpoints =
    [
        "http://localhost:8080",
        "http://localhost:8080/",
        "http://127.0.0.1:8080/auth",
        "https://kc.example.com",
        "https://kc.example.com/",
        "https://kc.example.com/auth",
        "https://kc.example.com/auth/",
    ];

    private static readonly string[] Urls =
    [
        "http://localhost:8080",
        "https://kc.example.com/auth/",
        "http://user@host",
        "ftp://x",
        "/relative",
        "https://kc.example.com",
    ];

    private const string SafeChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-";

    [Fact]
    public void TryParse_NeverThrows()
    {
        var nullException = Record.Exception(() => KeycloakConnectionString.TryParse(null, out _));
        Assert.True(nullException is null, $"TryParse(null) threw {nullException}");

        var random = new Random(Seed);
        for (var i = 0; i < Iterations; i++)
        {
            var input = GenerateInput(random);
            var exception = Record.Exception(() => KeycloakConnectionString.TryParse(input, out _));

            Assert.True(exception is null, $"{Describe(i, input)}: TryParse threw {exception}");
        }
    }

    [Fact]
    public void TryParse_TrueImpliesUsableResult()
    {
        var random = new Random(Seed);
        var accepted = 0;
        for (var i = 0; i < Iterations; i++)
        {
            var input = GenerateInput(random);
            var description = Describe(i, input);
            var ok = KeycloakConnectionString.TryParse(input, out var result);

            if (!ok)
            {
                Assert.True(result is null, $"{description}: result must be null when TryParse returns false");
                continue;
            }

            accepted++;

            Assert.True(result is not null, $"{description}: TryParse returned true with a null result");
            Assert.True(result!.Endpoint.IsAbsoluteUri, $"{description}: Endpoint is not absolute");
            Assert.True(!result.Endpoint.IsFile, $"{description}: Endpoint is a file URI");
            Assert.True(!string.IsNullOrWhiteSpace(result.Realm), $"{description}: Realm is null or whitespace");
            Assert.True(
                result.ClientId is null || !string.IsNullOrWhiteSpace(result.ClientId),
                $"{description}: ClientId is whitespace");
        }

        Assert.True(
            accepted >= Iterations / 10,
            $"only {accepted} of {Iterations} inputs were accepted; the generator no longer reaches the accepting branch");
    }

    [Fact]
    public void Parse_AgreesWithTryParse()
    {
        var random = new Random(Seed);
        for (var i = 0; i < Iterations; i++)
        {
            var input = GenerateInput(random);
            var description = Describe(i, input);

            var ok = KeycloakConnectionString.TryParse(input, out var fromTryParse);
            KeycloakConnectionString? fromParse = null;
            var exception = Record.Exception(() => fromParse = KeycloakConnectionString.Parse(input));

            if (exception is null)
            {
                Assert.True(ok, $"{description}: Parse succeeded but TryParse returned false");
                Assert.True(fromTryParse == fromParse, $"{description}: Parse and TryParse returned different records");
            }
            else
            {
                Assert.True(exception is FormatException, $"{description}: Parse threw {exception.GetType()} instead of FormatException");
                Assert.True(!ok, $"{description}: Parse threw FormatException but TryParse returned true");
            }
        }
    }

    [Fact]
    public void ToString_RoundTrips_ForSafeValues()
    {
        var random = new Random(Seed);
        for (var i = 0; i < Iterations; i++)
        {
            var endpoint = Endpoints[random.Next(Endpoints.Length)];
            var realm = SafeValue(random);
            var clientId = random.Next(2) == 0 ? null : SafeValue(random);
            var original = new KeycloakConnectionString(new Uri(endpoint), realm, clientId);
            var description = $"iteration {i}, value \"{original}\"";

            var first = KeycloakConnectionString.Parse(original.ToString());
            var second = KeycloakConnectionString.Parse(first.ToString());

            Assert.True(first == second, $"{description}: Parse(ToString) is not stable under a second round trip");
            Assert.True(first.Realm == realm, $"{description}: Realm changed to '{first.Realm}'");
            Assert.True(first.ClientId == clientId, $"{description}: ClientId changed to '{first.ClientId}'");
        }
    }

    [Fact]
    public void Parse_IsInsensitiveToKeyCaseAndSegmentOrder()
    {
        var random = new Random(Seed);
        for (var i = 0; i < Iterations; i++)
        {
            var endpoint = Endpoints[random.Next(Endpoints.Length)];
            var realm = SafeValue(random);
            var clientId = random.Next(2) == 0 ? null : SafeValue(random);

            var canonical = $"Endpoint={endpoint};Realm={realm}" + (clientId is null ? string.Empty : $";ClientId={clientId}");
            var expected = KeycloakConnectionString.Parse(canonical);

            var segments = new List<string>
            {
                Segment("Endpoint", endpoint, random),
                Segment("Realm", realm, random),
            };
            if (clientId is not null)
            {
                segments.Add(Segment("ClientId", clientId, random));
            }

            for (var j = segments.Count - 1; j > 0; j--)
            {
                var k = random.Next(j + 1);
                (segments[j], segments[k]) = (segments[k], segments[j]);
            }

            var input = string.Join(";", segments);
            var actual = KeycloakConnectionString.Parse(input);

            Assert.True(actual == expected, $"{Describe(i, input)}: expected {expected} but got {actual}");
        }
    }

    // Alternates between flat token concatenation and segment-shaped input. Flat concatenation almost never forms a
    // valid "Endpoint=...;Realm=..." string on its own, so the segment mode keeps the accepting branch exercised.
    private static string GenerateInput(Random random)
    {
        return random.Next(2) == 0 ? GenerateFlat(random) : GenerateSegments(random);
    }

    private static string GenerateSegments(Random random)
    {
        var segments = new List<string>();
        if (random.Next(5) != 0)
        {
            segments.Add(Segment("Endpoint", Urls[random.Next(Urls.Length)], random));
        }

        if (random.Next(5) != 0)
        {
            segments.Add(Segment("Realm", random.Next(4) == 0 ? RandomAscii(random) : SafeValue(random), random));
        }

        if (random.Next(2) == 0)
        {
            segments.Add(Segment("ClientId", random.Next(4) == 0 ? RandomAscii(random) : SafeValue(random), random));
        }

        if (random.Next(3) == 0)
        {
            segments.Insert(random.Next(segments.Count + 1), FixedTokens[random.Next(FixedTokens.Length)]);
        }

        return string.Join(";", segments);
    }

    private static string GenerateFlat(Random random)
    {
        var tokenCount = random.Next(0, 13);
        var builder = new StringBuilder();
        for (var i = 0; i < tokenCount; i++)
        {
            var choice = random.Next(FixedTokens.Length + 1);
            builder.Append(choice < FixedTokens.Length ? FixedTokens[choice] : RandomAscii(random));
        }

        return builder.ToString();
    }

    private static string RandomAscii(Random random)
    {
        var length = random.Next(0, 9);
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = (char)random.Next(0x20, 0x7F);
        }

        return new string(chars);
    }

    private static string SafeValue(Random random)
    {
        var length = random.Next(1, 41);
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = SafeChars[random.Next(SafeChars.Length)];
        }

        return new string(chars);
    }

    private static string Segment(string key, string value, Random random)
    {
        var cased = new char[key.Length];
        for (var i = 0; i < key.Length; i++)
        {
            cased[i] = random.Next(2) == 0 ? char.ToUpperInvariant(key[i]) : char.ToLowerInvariant(key[i]);
        }

        return Padding(random) + new string(cased) + Padding(random) + "=" + Padding(random) + value + Padding(random);
    }

    private static string Padding(Random random)
    {
        var length = random.Next(0, 3);
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = random.Next(2) == 0 ? ' ' : '\t';
        }

        return new string(chars);
    }

    private static string Describe(int iteration, string input)
    {
        return $"iteration {iteration}, input \"{input}\"";
    }
}
