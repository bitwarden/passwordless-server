using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Passwordless.AdminConsole.Services.BaseUrl;
using Passwordless.AdminConsole.Services.MagicLinks;
using Xunit;

namespace Passwordless.AdminConsole.Tests.Services;

public class MagicLinkBuilderTests
{
    private readonly Mock<IBaseUrlProvider> _baseUrlProviderMock = new();

    private readonly MagicLinkBuilder _sut;

    public MagicLinkBuilderTests()
    {
        _baseUrlProviderMock.Setup(x => x.GetBaseUrl()).Returns("https://admin.passwordless.dev");
        _sut = new MagicLinkBuilder(
            null!,
            new Mock<IPasswordlessClient>().Object,
            _baseUrlProviderMock.Object,
            NullLogger<MagicLinkBuilder>.Instance);
    }

    [Fact]
    public void GetUrlTemplate_UsesBaseUrlProvider()
    {
        var actual = _sut.GetUrlTemplate("/Organization/Overview");

        Assert.Equal("https://admin.passwordless.dev/Account/Magic?token=$TOKEN&returnUrl=%2fOrganization%2fOverview", actual);
    }

    [Fact]
    public void GetUrlTemplate_WithoutReturnUrl_UsesBaseUrlProvider()
    {
        var actual = _sut.GetUrlTemplate();

        Assert.Equal("https://admin.passwordless.dev/Account/Magic?token=$TOKEN", actual);
    }
}