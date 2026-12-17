using Microsoft.Extensions.Options;
using Passwordless.Common.Extensions;

namespace Passwordless.AdminConsole.Services.BaseUrl;

public class BaseUrlProvider(
    IOptions<AdminConsoleOptions> options,
    IHttpContextAccessor httpContextAccessor,
    ILogger<BaseUrlProvider> logger) : IBaseUrlProvider
{
    public string GetBaseUrl()
    {
        var publicUrl = options.Value.PublicUrl;
        if (!string.IsNullOrWhiteSpace(publicUrl))
        {
            return publicUrl.TrimEnd('/');
        }

        logger.LogWarning(
            "AdminConsole:PublicUrl is not configured. Falling back to the request Host header to build links, which is client-controlled.");

        return httpContextAccessor.HttpContext!.Request.GetBaseUrl();
    }
}