using System.Reflection;
using CDIM.Core.Interfaces.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CDIM.Web.Filters;

/// <summary>
/// Blocks any request that points at a client, package or file run the signed-in user has no client access to
/// (ids from the route, query string, form or the bound action arguments). Users with "All" clients are not affected.
/// </summary>
public class ClientAccessFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var user = http.User;
        if (user.Identity?.IsAuthenticated != true || ClientScope.Allowed(user) == null)
        {
            await next();
            return;
        }

        var ctrl   = context.RouteData.Values["controller"]?.ToString() ?? "";
        var action = context.RouteData.Values["action"]?.ToString() ?? "";

        var clientIds  = new HashSet<int>();
        var packageIds = new HashSet<int>();
        var runIds     = new HashSet<int>();

        void Add(string name, int value)
        {
            if (value <= 0) return;
            switch (name.ToLowerInvariant())
            {
                case "clientid":
                case "selectedclientid":
                    // the Dashboard falls back to a permitted client on its own
                    if (!(ctrl.Equals("Dashboard", StringComparison.OrdinalIgnoreCase)
                          && action.Equals("Index", StringComparison.OrdinalIgnoreCase)))
                        clientIds.Add(value);
                    break;
                case "clientpackageid":
                case "packageid":
                case "selectedpackageid":
                    packageIds.Add(value); break;
                case "filerunid":
                case "review":
                    runIds.Add(value); break;
                case "id":
                    if (ctrl.Equals("Clients", StringComparison.OrdinalIgnoreCase)) clientIds.Add(value);
                    else if (ctrl.Equals("Dashboard", StringComparison.OrdinalIgnoreCase)
                             && !action.Equals("AllNotifications", StringComparison.OrdinalIgnoreCase)
                             && !action.Equals("MarkNotificationsRead", StringComparison.OrdinalIgnoreCase))
                        runIds.Add(value);
                    break;
            }
        }

        void AddRaw(string name, string? text)
        {
            if (int.TryParse(text, out var v)) Add(name, v);
        }

        foreach (var kv in context.RouteData.Values) AddRaw(kv.Key, kv.Value?.ToString());
        foreach (var kv in http.Request.Query)       AddRaw(kv.Key, kv.Value.ToString());
        if (http.Request.HasFormContentType)
            foreach (var kv in http.Request.Form)    AddRaw(kv.Key, kv.Value.ToString());

        foreach (var arg in context.ActionArguments)
        {
            var val = arg.Value;
            if (val == null) continue;
            if (val is int i) { Add(arg.Key, i); continue; }
            var t = val.GetType();
            if (t.IsPrimitive || t == typeof(string) || val is System.Collections.IEnumerable) continue;
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                var n = p.Name;
                if (n is "ClientId" or "SelectedClientId" or "ClientPackageId" or "PackageId" or "SelectedPackageId" or "FileRunId")
                {
                    var pv = p.GetValue(val);
                    if (pv is int pi) Add(n, pi);
                }
            }
        }

        if (clientIds.Count + packageIds.Count + runIds.Count == 0) { await next(); return; }

        var sp       = http.RequestServices;
        var clients  = sp.GetRequiredService<IClientService>();
        var packages = sp.GetRequiredService<IClientPackageService>();
        var runs     = sp.GetRequiredService<IFileRunService>();

        async Task<bool> ClientOk(int clientId)
        {
            var c = await clients.GetClientAsync(clientId);
            return c == null || ClientScope.Has(user, c.Name);   // unknown ids are left to the action to report
        }

        foreach (var id in clientIds)
            if (!await ClientOk(id)) { context.Result = new ForbidResult(); return; }

        foreach (var id in packageIds)
        {
            var p = await packages.GetPackageAsync(id);
            if (p != null && !await ClientOk(p.ClientId)) { context.Result = new ForbidResult(); return; }
        }

        foreach (var id in runIds)
        {
            var r = await runs.GetRunAsync(id);
            if (r != null && !await ClientOk(r.ClientId)) { context.Result = new ForbidResult(); return; }
        }

        await next();
    }
}
