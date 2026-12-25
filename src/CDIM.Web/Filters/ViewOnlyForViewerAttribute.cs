using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CDIM.Web.Filters;

/// <summary>
/// The Viewer role may open the Package Config screens ("View only" in the permissions chart) but cannot change anything:
/// every request other than a plain read is refused, and so is opening the New Package form.
/// </summary>
public class ViewOnlyForViewerAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated == true && user.IsInRole("Viewer") && !user.IsInRole("Admin") && !user.IsInRole("PackageManager"))
        {
            var method = context.HttpContext.Request.Method;
            var action = context.RouteData.Values["action"]?.ToString() ?? "";
            bool read = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
            if (!read || action.Equals("NewPackage", StringComparison.OrdinalIgnoreCase))
            {
                bool ajax = context.HttpContext.Request.Headers.XRequestedWith == "XMLHttpRequest"
                            || (context.HttpContext.Request.Headers.Accept.ToString().Contains("json", StringComparison.OrdinalIgnoreCase));
                context.Result = ajax
                    ? new JsonResult(new { success = false, message = "Your role has view-only access to Package Config." }) { StatusCode = 403 }
                    : new ForbidResult();
            }
        }
        base.OnActionExecuting(context);
    }
}
