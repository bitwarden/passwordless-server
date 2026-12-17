using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Passwordless.AdminConsole.Services.BaseUrl;
using Xunit;

namespace Passwordless.AdminConsole.Tests.Services;

public class BaseUrlProviderTests
{
    private readonly Mock<IHttpContextAccessor> _httpContextAccessorMock = new();

    public BaseUrlProviderTests()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("attacker.example");
        _httpContextAccessorMock.Setup(x => x.HttpContext).Returns(httpContext);
    }

    [Theory]
    [InlineData("https://admin.passwordless.dev")]
    [InlineData("https://admin.passwordless.dev/")]
    public void GetBaseUrl_WhenPublicUrlConfigured_IgnoresRequestHost(string publicUrl)
    {
        var sut = CreateSut(publicUrl);

        var actual = sut.GetBaseUrl();

        Assert.Equal("https://admin.passwordless.dev", actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void GetBaseUrl_WhenPublicUrlNotConfigured_FallsBackToRequest(string? publicUrl)
    {
        var sut = CreateSut(publicUrl);

        var actual = sut.GetBaseUrl();

        Assert.Equal("https://attacker.example", actual);
    }

    private BaseUrlProvider CreateSut(string? publicUrl) =>
        new(
            Options.Create(new AdminConsoleOptions { PublicUrl = publicUrl }),
            _httpContextAccessorMock.Object,
            NullLogger<BaseUrlProvider>.Instance);
}