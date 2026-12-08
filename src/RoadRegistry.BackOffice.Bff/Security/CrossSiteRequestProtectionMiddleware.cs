namespace RoadRegistry.BackOffice.Bff.Security;

using System;
using System.Threading.Tasks;
using Authentication;
using Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

/// <summary>
/// Refuses calls that another site makes a browser do. The session cookie is already kept from those by
/// SameSite=Strict; this is a second lock that does not depend on the browser getting that right.
/// </summary>
/// <remarks>
/// Every call must carry the <c>X-Requested-With</c> header. A page of another site cannot add a header of its own to
/// a request without the browser first asking the BFF whether that site may (the CORS preflight), and the BFF only
/// says yes to the portal. A call that says where it comes from (<c>Origin</c>) must come from the portal.
/// The two pages a browser navigates to - the start of a login and the way back from ACM/IDM - are the exception:
/// a navigation cannot carry a header, and neither of them does anything with an existing session.
/// </remarks>
public sealed class CrossSiteRequestProtectionMiddleware
{
    public const string RequiredHeader = "X-Requested-With";

    private readonly RequestDelegate _next;
    private readonly string _portalOrigin;

    public CrossSiteRequestProtectionMiddleware(RequestDelegate next, IOptions<PortalOptions> portalOptions)
    {
        _next = next;
        _portalOrigin = portalOptions.Value.Origin;
    }

    public Task InvokeAsync(HttpContext httpContext)
    {
        var request = httpContext.Request;
        if (IsNavigation(request) || IsFromPortal(request))
        {
            return _next(httpContext);
        }

        httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    private static bool IsNavigation(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return false;
        }

        return request.Path.Equals(BffAuthenticationDefaults.LoginPath, StringComparison.OrdinalIgnoreCase)
               || request.Path.Equals(BffAuthenticationDefaults.CallbackPath, StringComparison.OrdinalIgnoreCase)
               || request.Path.Equals(BffAuthenticationDefaults.HealthPath, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsFromPortal(HttpRequest request)
    {
        if (!request.Headers.ContainsKey(RequiredHeader))
        {
            return false;
        }

        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0)
        {
            return string.Equals(origin, _portalOrigin, StringComparison.OrdinalIgnoreCase);
        }

        // Browsers leave Origin out of a GET to the same origin, which is what the portal does when the BFF is put
        // behind the same host. For anything that changes something they always send it.
        return HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
    }
}
