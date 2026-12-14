using System.Security.Claims;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Passwordless.AdminConsole.Components.Pages.Organization;
using Xunit;

namespace Passwordless.AdminConsole.Tests.Components.Pages.Organization;

public class CreateTests : BunitContext
{
    private readonly Mock<IHttpContextAccessor> _httpContextAccessorMock = new();

    public CreateTests()
    {
        Services.AddSingleton(_httpContextAccessorMock.Object);
    }

    [Fact]
    public void Render_ShowsSignupsClosedMessage_AndNoSignupForm_WhenAnonymous()
    {
        // Arrange
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) };
        _httpContextAccessorMock.SetupGet(x => x.HttpContext).Returns(httpContext);

        // Act
        var cut = Render<Create>();

        // Assert
        Assert.NotNull(cut.Find("#signups-closed"));
        Assert.NotNull(cut.Find("#sign-in-link"));
        Assert.Empty(cut.FindAll("form"));
        Assert.Empty(cut.FindAll("#admin-email"));
    }

    [Fact]
    public void Render_ShowsSignupsClosedMessage_WhenHttpContextIsNull()
    {
        // Arrange
        _httpContextAccessorMock.SetupGet(x => x.HttpContext).Returns((HttpContext?)null);

        // Act
        var cut = Render<Create>();

        // Assert
        Assert.NotNull(cut.Find("#signups-closed"));
        var navigationManager = Services.GetRequiredService<NavigationManager>();
        Assert.DoesNotContain("/organization/overview", navigationManager.Uri);
    }

    [Fact]
    public void Render_ShowsSignupsClosedMessage_WhenUserHasNoIdentity()
    {
        // Arrange
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal() };
        _httpContextAccessorMock.SetupGet(x => x.HttpContext).Returns(httpContext);

        // Act
        var cut = Render<Create>();

        // Assert
        Assert.NotNull(cut.Find("#signups-closed"));
        var navigationManager = Services.GetRequiredService<NavigationManager>();
        Assert.DoesNotContain("/organization/overview", navigationManager.Uri);
    }

    [Fact]
    public void Render_RedirectsToOverview_WhenAuthenticated()
    {
        // Arrange
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin@example.com")], "test");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        _httpContextAccessorMock.SetupGet(x => x.HttpContext).Returns(httpContext);

        // Act
        Render<Create>();

        // Assert
        var navigationManager = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/organization/overview", navigationManager.Uri);
    }
}