using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PasswordlessExport;

internal sealed record ExportSummary(
    bool Complete,
    int Users,
    int Credentials,
    int Aliases,
    int AliasesWithPlaintext,
    int SkippedUserIds,
    IReadOnlyList<string> Warnings);

internal sealed class IncompleteExportException(string message) : Exception(message);

internal sealed class Exporter(ApiClient api, ApiSecret secret, Options options)
{
    public const string FormatName = "passwordless.dev-export";
    public const int FormatVersion = 1;

    // The /users/list endpoint returns at most this many users (see EfTenantStorage.GetUsers).
    private const int UsersListCap = 1000;

    public async Task<ExportSummary> RunAsync(SecureFile output, CancellationToken ct)
    {
        var warnings = new List<string>();

        // 1. Work out which users to export.
        Console.Error.WriteLine("Fetching user list…");
        var usersNode = await api.GetAsync("users/list", ct);
        var apiUsers = Values(usersNode);
        var userIds = new SortedSet<string>(StringComparer.Ordinal);
        int withCredentials = 0, withAliases = 0;
        foreach (var u in apiUsers)
        {
            var id = u?["userId"]?.GetValue<string>();
            if (string.IsNullOrEmpty(id)) continue;
            userIds.Add(id);
            if (Int(u?["credentialsCount"]) > 0) withCredentials++;
            if (Int(u?["aliasCount"]) > 0) withAliases++;
        }
        var apiCount = userIds.Count;
        var listTruncated = withCredentials >= UsersListCap || withAliases >= UsersListCap;
        Console.Error.WriteLine($"  The API listed {apiCount:N0} user(s).");

        var fileCount = 0;
        if (options.UserIdsFile is { } path)
        {
            foreach (var id in ReadUserIdsFile(path))
            {
                fileCount++;
                userIds.Add(id);
            }
            Console.Error.WriteLine($"  Read {fileCount:N0} user ID(s) from '{path}'; {userIds.Count:N0} unique user(s) in total.");
        }

        var complete = true;
        if (listTruncated)
        {
            const string msg =
                "The API only lists the first 1,000 users, and this application has at least that many.";
            if (options.UserIdsFile is null)
            {
                if (!options.AllowPartial)
                    throw new IncompleteExportException(
                        msg + " To export everyone, provide your full list of user IDs with --user-ids <file> " +
                        "(one ID per line, from your own user database). To export just the users the API lists, " +
                        "re-run with --allow-partial.");
                complete = false;
                warnings.Add(msg + " Exported with --allow-partial, so some users are probably missing.");
            }
            else
            {
                warnings.Add(msg + " Users were also taken from the --user-ids file; anyone not in that file is missing.");
            }
        }

        // 2. Write the export, streaming users as they arrive so memory use stays flat.
        await using var writer = new Utf8JsonWriter(output.Stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("format", FormatName);
        writer.WriteNumber("formatVersion", FormatVersion);
        writer.WriteString("exportedAt", DateTime.UtcNow.ToString("O"));
        writer.WriteString("tool", $"passwordless-export/{Program.Version}");
        writer.WriteStartObject("source");
        writer.WriteString("apiUrl", options.ApiUrl.ToString());
        writer.WriteString("appId", secret.AppId);
        writer.WriteEndObject();

        Console.Error.WriteLine("Fetching application settings…");
        await WriteSettingsAsync(writer, warnings, ct);

        Console.Error.WriteLine($"Exporting credentials and aliases for {userIds.Count:N0} user(s)…");
        int users = 0, credentials = 0, aliases = 0, plaintext = 0, skipped = 0, processed = 0;
        var writeLock = new SemaphoreSlim(1, 1);
        var progress = Stopwatch.StartNew();

        writer.WriteStartArray("users");
        await Parallel.ForEachAsync(
            userIds,
            new ParallelOptions { MaxDegreeOfParallelism = options.Concurrency, CancellationToken = ct },
            async (userId, token) =>
            {
                var q = Uri.EscapeDataString(userId);
                var creds = Values(await api.GetAsync($"credentials/list?userId={q}", token));
                var userAliases = Values(await api.GetAsync($"alias/list?userId={q}", token));

                if (creds.Count == 0 && userAliases.Count == 0)
                {
                    Interlocked.Increment(ref skipped);
                }
                else
                {
                    var p = userAliases.Count(a => !string.IsNullOrEmpty(a?["plaintext"]?.GetValue<string>()));
                    await writeLock.WaitAsync(token);
                    try
                    {
                        writer.WriteStartObject();
                        writer.WriteString("userId", userId);
                        writer.WritePropertyName("aliases");
                        WriteArray(writer, userAliases, StripTenant);
                        writer.WritePropertyName("credentials");
                        WriteArray(writer, creds, n => n);
                        writer.WriteEndObject();
                        await writer.FlushAsync(token);
                        users++;
                        credentials += creds.Count;
                        aliases += userAliases.Count;
                        plaintext += p;
                    }
                    finally
                    {
                        writeLock.Release();
                    }
                }

                var done = Interlocked.Increment(ref processed);
                if (progress.Elapsed > TimeSpan.FromSeconds(2) || done == userIds.Count)
                {
                    progress.Restart();
                    Console.Error.WriteLine($"  {done:N0} / {userIds.Count:N0} users processed");
                }
            });
        writer.WriteEndArray();

        if (skipped > 0)
            warnings.Add($"{skipped:N0} user ID(s) had no passkeys or aliases and were left out of the export.");
        var hashedOnly = aliases - plaintext;
        if (hashedOnly > 0)
            warnings.Add(
                $"{hashedOnly:N0} alias(es) were stored hashed, so only the hash is exported; the original " +
                "value (e.g. an email address) cannot be recovered from passwordless.dev.");

        writer.WriteStartObject("summary");
        writer.WriteBoolean("complete", complete);
        writer.WriteNumber("users", users);
        writer.WriteNumber("credentials", credentials);
        writer.WriteNumber("aliases", aliases);
        writer.WriteNumber("aliasesWithPlaintext", plaintext);
        writer.WriteNumber("userIdsListedByApi", apiCount);
        writer.WriteBoolean("apiUserListTruncated", listTruncated);
        writer.WriteNumber("userIdsFromFile", fileCount);
        writer.WriteNumber("userIdsSkippedNoData", skipped);
        writer.WriteStartArray("warnings");
        foreach (var w in warnings) writer.WriteStringValue(w);
        writer.WriteEndArray();
        writer.WriteEndObject();

        writer.WriteEndObject();
        await writer.FlushAsync(ct);

        return new ExportSummary(complete, users, credentials, aliases, plaintext, skipped, warnings);
    }

    private async Task WriteSettingsAsync(Utf8JsonWriter writer, List<string> warnings, CancellationToken ct)
    {
        writer.WriteStartObject("settings");

        var configs = await api.GetAsync("auth-configs/list", ct);
        writer.WritePropertyName("authenticationConfigurations");
        (configs?["configurations"] ?? new JsonArray()).WriteTo(writer);

        writer.WritePropertyName("authenticators");
        try
        {
            var allowed = await api.GetAsync("authenticators/list?isAllowed=true", ct);
            var blocked = await api.GetAsync("authenticators/list?isAllowed=false", ct);
            writer.WriteStartObject();
            writer.WritePropertyName("allowed");
            (allowed ?? new JsonArray()).WriteTo(writer);
            writer.WritePropertyName("blocked");
            (blocked ?? new JsonArray()).WriteTo(writer);
            writer.WriteEndObject();
        }
        catch (ApiException ex) when (ex.Status == System.Net.HttpStatusCode.Forbidden)
        {
            // The authenticator allow/block list is a plan feature; nothing to export if it's off.
            writer.WriteNullValue();
        }

        writer.WriteEndObject();
    }

    private static List<JsonNode?> Values(JsonNode? node) => node switch
    {
        JsonArray arr => arr.ToList(),
        JsonObject obj when obj["values"] is JsonArray arr => arr.ToList(),
        null => [],
        _ => throw new ApiException("The API returned a response in an unexpected format."),
    };

    private static long Int(JsonNode? n) => n switch
    {
        JsonValue v when v.TryGetValue<long>(out var l) => l,
        JsonValue v when v.TryGetValue<string>(out var s) && long.TryParse(s, out var l) => l,
        _ => 0,
    };

    // "tenant" is the app ID, already recorded once under "source".
    private static JsonNode? StripTenant(JsonNode? node)
    {
        if (node is JsonObject o) o.Remove("tenant");
        return node;
    }

    private static void WriteArray(Utf8JsonWriter writer, List<JsonNode?> items, Func<JsonNode?, JsonNode?> map)
    {
        writer.WriteStartArray();
        foreach (var item in items)
        {
            var n = map(item);
            if (n is null) writer.WriteNullValue();
            else n.WriteTo(writer);
        }
        writer.WriteEndArray();
    }

    private static IEnumerable<string> ReadUserIdsFile(string path)
    {
        if (!File.Exists(path))
            throw new UsageException($"User ID file '{path}' does not exist.");

        var lineNo = 0;
        foreach (var raw in File.ReadLines(path, Encoding.UTF8))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.Length > 1024)
                throw new UsageException($"Line {lineNo} of '{path}' is longer than 1,024 characters; is this the right file?");
            yield return line;
        }
    }
}
