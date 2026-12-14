using Microsoft.AspNetCore.Components;

namespace Passwordless.AdminConsole.Components.Pages.Organization;

/// <summary>
/// Former self-service sign-up page. Creating new organizations is no longer supported,
/// so this page only informs visitors that sign-ups are closed. The routes are kept so
/// existing links (e.g. /signup) don't 404.
/// </summary>
public partial class Create : ComponentBase
{
    protected override void OnInitialized()
    {
        if (HttpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true)
        {
            NavigationManager.NavigateTo("/organization/overview");
        }
    }
}