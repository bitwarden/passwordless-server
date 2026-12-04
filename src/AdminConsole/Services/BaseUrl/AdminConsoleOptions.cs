namespace Passwordless.AdminConsole.Services.BaseUrl;

public class AdminConsoleOptions
{
    /// <summary>
    /// The externally reachable origin of the Admin Console (e.g. https://admin.passwordless.dev).
    /// Used to build links that leave the request, such as magic links, invites and billing return URLs,
    /// so they can't be redirected by a spoofed Host header.
    /// </summary>
    public string? PublicUrl { get; set; }
}