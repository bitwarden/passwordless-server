using System.Net;
using System.Text.Json.Nodes;

namespace PasswordlessExport;

internal sealed class ApiException(string message, HttpStatusCode? status = null, string? errorCode = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
    public string? ErrorCode { get; } = errorCode;
}

internal sealed class AuthenticationFailedException(string message) : Exception(message);

/// <summary>
/// Minimal read-only client for the passwordless.dev API. Only issues GET requests.
/// </summary>
internal sealed class ApiClient : IDisposable
{
    private const int MaxAttempts = 6;
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;

    public ApiClient(Uri baseUrl, ApiSecret secret, int maxConnections)
    {
        var handler = new SocketsHttpHandler
        {
            // Never follow redirects: HttpClient would forward the custom ApiSecret header to
            // whatever host the redirect points at.
            AllowAutoRedirect = false,
            MaxConnectionsPerServer = maxConnections,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            UseProxy = true,
        };

        _http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = baseUrl,
            Timeout = TimeSpan.FromMinutes(3),
        };
        _http.DefaultRequestHeaders.Add("ApiSecret", secret.Value);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"passwordless-export/{Program.Version}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<JsonNode?> GetAsync(string relativePath, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            TimeSpan? retryAfter = null;
            try
            {
                using var response = await _http.GetAsync(relativePath, HttpCompletionOption.ResponseHeadersRead, ct);

                if (response.IsSuccessStatusCode)
                {
                    if (response.StatusCode == HttpStatusCode.NoContent) return null;
                    await using var stream = await response.Content.ReadAsStreamAsync(ct);
                    return await JsonNode.ParseAsync(stream, cancellationToken: ct);
                }

                var (detail, errorCode) = await ReadProblemAsync(response, ct);

                // 401 = bad/missing secret. A 403 *without* an errorCode is the auth layer refusing the key;
                // a 403 *with* one is a business rule (e.g. a feature not on the plan) for the caller to handle.
                if (response.StatusCode == HttpStatusCode.Unauthorized ||
                    (response.StatusCode == HttpStatusCode.Forbidden && errorCode is null))
                    throw new AuthenticationFailedException(
                        "The API rejected the secret" + (detail is null ? "." : $": {detail}") +
                        " Check you copied the full API secret for the right application, and that it hasn't been locked or deleted.");

                if ((int)response.StatusCode is >= 300 and < 400)
                    throw new ApiException(
                        $"The API responded with a redirect ({(int)response.StatusCode}) which this tool refuses to follow. " +
                        "Check --api-url is correct.", response.StatusCode);

                if (!IsTransient(response.StatusCode) || attempt == MaxAttempts)
                    throw new ApiException(
                        $"GET /{relativePath} failed with HTTP {(int)response.StatusCode}" + (detail is null ? "." : $": {detail}"),
                        response.StatusCode, errorCode);

                retryAfter = response.Headers.RetryAfter?.Delta
                             ?? (response.Headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
                Console.Error.WriteLine($"  Server returned HTTP {(int)response.StatusCode}; retrying…");
            }
            catch (HttpRequestException ex) when (ex.InnerException is System.Security.Authentication.AuthenticationException tls)
            {
                // Certificate/TLS failures are never transient, and must never be bypassed.
                throw new ApiException(
                    $"Could not establish a secure connection to {_http.BaseAddress}: {tls.Message} " +
                    "The server's HTTPS certificate isn't trusted by this computer. If you're on a corporate network, " +
                    "your IT team's inspection proxy may be the cause.");
            }
            catch (HttpRequestException ex) when (attempt < MaxAttempts)
            {
                Console.Error.WriteLine($"  Network error ({Describe(ex)}); retrying…");
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested && attempt < MaxAttempts)
            {
                Console.Error.WriteLine("  Request timed out; retrying…");
            }
            catch (HttpRequestException ex)
            {
                throw new ApiException($"Could not reach {_http.BaseAddress}: {Describe(ex)}");
            }

            var backoff = TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)) + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 500));
            var delay = retryAfter is { } ra && ra > TimeSpan.Zero ? ra : backoff;
            if (delay > MaxRetryDelay) delay = MaxRetryDelay;
            await Task.Delay(delay, ct);
        }
    }

    private static bool IsTransient(HttpStatusCode status) => status is
        HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or
        HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private static async Task<(string? Detail, string? ErrorCode)> ReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(body)) return (null, null);
            var node = JsonNode.Parse(body);
            var title = node?["title"]?.GetValue<string>();
            var detail = node?["detail"]?.GetValue<string>();
            var code = node?["errorCode"]?.GetValue<string>();
            var text = string.Join(" — ", new[] { title, detail }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return (text.Length == 0 ? null : Truncate(text), code);
        }
        catch
        {
            return (null, null);
        }
    }

    // HttpRequestException messages are often just "see inner exception"; surface the useful part.
    private static string Describe(HttpRequestException ex) =>
        ex.InnerException is { } inner ? $"{ex.Message.TrimEnd('.')}: {inner.Message}" : ex.Message;

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "…";

    public void Dispose() => _http.Dispose();
}
