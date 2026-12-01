using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SmartClinic.Web.Services;

namespace SmartClinic.Web.ViewComponents;

public class BillingOverviewViewComponent : ViewComponent
{
    private readonly IBillingService _billing;
    public BillingOverviewViewComponent(IBillingService billing) => _billing = billing;

    public async Task<IViewComponentResult> InvokeAsync() => View(await _billing.GetOverviewAsync());
}

public class UnpaidInvoicesViewComponent : ViewComponent
{
    private readonly IBillingService _billing;
    public UnpaidInvoicesViewComponent(IBillingService billing) => _billing = billing;

    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await _billing.UnpaidForPatientAsync(UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier)!));
}
