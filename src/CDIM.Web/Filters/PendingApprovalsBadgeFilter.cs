using CDIM.Core.Interfaces.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CDIM.Web.Filters;

/// <summary>
/// Puts the number of activities awaiting approval into ViewData["PendingApprovals"]
/// for every full-page view, so the sidebar badge shows on all screens.
/// A screen that already set its own value keeps it.
/// </summary>
public class PendingApprovalsBadgeFilter : IAsyncResultFilter
{
    private readonly IDashboardService _dashboard;

    public PendingApprovalsBadgeFilter(IDashboardService dashboard) => _dashboard = dashboard;

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult view
            && context.HttpContext.User.Identity?.IsAuthenticated == true
            && view.ViewData["PendingApprovals"] == null
            && context.HttpContext.Request.Headers["X-Requested-With"] != "XMLHttpRequest")
        {
            try
            {
                // users limited to some clients only see the count for those clients
                if (ClientScope.Allowed(context.HttpContext.User) != null)
                {
                    var queue = await _dashboard.GetApprovalQueueAsync();
                    view.ViewData["PendingApprovals"] = queue.Count(i => ClientScope.Has(context.HttpContext.User, i.ClientName));
                }
                else
                    view.ViewData["PendingApprovals"] = await _dashboard.GetPendingApprovalCountAsync();
            }
            catch { /* badge is cosmetic - never break a page */ }
        }
        await next();
    }
}
