namespace Passwordless.AdminConsole.Services.BaseUrl;

public static class BaseUrlBootstrap
{
    public static void AddBaseUrlProvider(this WebApplicationBuilder builder)
    {
        builder.Services
            .AddOptions<AdminConsoleOptions>()
            .BindConfiguration("AdminConsole")
            .Validate(
                o => string.IsNullOrWhiteSpace(o.PublicUrl) || IsValidPublicUrl(o.PublicUrl),
                "AdminConsole:PublicUrl must be an absolute http(s) URL without a query or fragment.")
            .ValidateOnStart();

        builder.Services.AddSingleton<IBaseUrlProvider, BaseUrlProvider>();
    }

    private static bool IsValidPublicUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment);
}