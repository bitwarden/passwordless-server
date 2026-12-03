namespace Passwordless.AdminConsole.Services.BaseUrl;

public interface IBaseUrlProvider
{
    /// <summary>
    /// Returns the Admin Console origin without a trailing slash.
    /// </summary>
    string GetBaseUrl();
}