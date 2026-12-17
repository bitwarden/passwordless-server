using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Passwordless.Api.Authorization;
using Passwordless.Api.Middleware;
using Passwordless.Service.EventLog.Models;
using Passwordless.Service.Features;

namespace Passwordless.Api.Tests.Middleware;

public class EventLogContextMiddlewareTests
{
    private const string AppSecret = "app:secret:11111111111111111111111111111111";
    private const string OtherAppPublicKey = "otherapp:public:22222222222222222222222222222222";

    [Fact]
    public async Task InvokeAsync_WhenAuthenticatedWithSecretKey_UsesAuthenticatedAppAndKey()
    {
        var context = CreateContext(new Claim(CustomClaimTypes.AccountName, "app"), new Claim(CustomClaimTypes.KeyType, Constants.SecretKeyType));
        context.Request.Headers[Constants.SecretKeyHeaderName] = AppSecret;
        context.Request.Headers[Constants.PublicKeyHeaderName] = OtherAppPublicKey;

        var eventLogContext = await InvokeAsync(context);

        eventLogContext.TenantId.Should().Be("app");
        eventLogContext.AbbreviatedKey.Should().Be("1111");
        eventLogContext.IsAuthenticated.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_WhenNotAuthenticated_UsesAppFromHeader()
    {
        var context = CreateContext();
        context.Request.Headers[Constants.PublicKeyHeaderName] = OtherAppPublicKey;

        var eventLogContext = await InvokeAsync(context);

        eventLogContext.TenantId.Should().Be("otherapp");
        eventLogContext.AbbreviatedKey.Should().Be("2222");
        eventLogContext.IsAuthenticated.Should().BeFalse();
    }

    private static DefaultHttpContext CreateContext(params Claim[] claims)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(null, null, "test"));
        if (claims.Length > 0)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        }

        return context;
    }

    private static async Task<EventLogContext> InvokeAsync(HttpContext context)
    {
        var featureContextProvider = new Mock<IFeatureContextProvider>();
        featureContextProvider.Setup(x => x.UseContext()).ReturnsAsync(new NullFeaturesContext());
        var eventLogContext = new EventLogContext(Mock.Of<ISystemClock>());
        var middleware = new EventLogContextMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context, eventLogContext, featureContextProvider.Object);

        return eventLogContext;
    }
}