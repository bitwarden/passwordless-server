using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;
using Passwordless.Service.Features;
using Passwordless.Service.Models;
using Passwordless.Service.Storage.Ef;

#pragma warning disable CS0618 // ITenantStorageFactory.Create is what the provider calls.

namespace Passwordless.Service.Tests.Features;

public class FeatureContextProviderTests
{
    private const string OtherAppPublicKey = "otherapp:public:22222222222222222222222222222222";

    [Fact]
    public async Task UseContext_WhenAuthenticated_UsesAuthenticatedApp()
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("accountName", "app")], "test"))
        };
        httpContext.Request.Headers["ApiKey"] = OtherAppPublicKey;

        var features = await UseContextAsync(httpContext);

        features.EventLoggingIsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task UseContext_WhenNotAuthenticated_UsesAppFromHeader()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["ApiKey"] = OtherAppPublicKey;

        var features = await UseContextAsync(httpContext);

        features.EventLoggingIsEnabled.Should().BeTrue();
    }

    // Only "otherapp" has event logging enabled.
    private static Task<IFeaturesContext> UseContextAsync(HttpContext httpContext)
    {
        var storageFactory = new Mock<ITenantStorageFactory>();
        storageFactory
            .Setup(x => x.Create(It.IsAny<string>()))
            .Returns((string appId) =>
            {
                var storage = new Mock<ITenantStorage>();
                storage
                    .Setup(x => x.GetAppFeaturesAsync())
                    .ReturnsAsync(new AppFeature { Tenant = appId, EventLoggingIsEnabled = appId == "otherapp" });
                return storage.Object;
            });
        var sut = new FeatureContextProvider(
            Mock.Of<IHttpContextAccessor>(x => x.HttpContext == httpContext),
            storageFactory.Object);

        return sut.UseContext();
    }
}