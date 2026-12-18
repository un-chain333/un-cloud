using Cloud.Core.Devices;
using Microsoft.AspNetCore.Http;

namespace Cloud.Server.Web;

/// <summary>The device credential lives in an HttpOnly cookie that scripts cannot read.</summary>
public static class DeviceAuth
{
    private const string Cookie = "__Host-cloud-device";

    public static void SignIn(HttpContext context, Guid id, string secret) =>
        context.Response.Cookies.Append(Cookie, $"{id:N}.{secret}", new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = TimeSpan.FromDays(365),
        });

    public static Device? Current(HttpContext context, DeviceManager devices)
    {
        var parts = context.Request.Cookies[Cookie]?.Split('.', 2);
        return parts is [var id, var secret] && Guid.TryParseExact(id, "N", out var guid)
            ? devices.Authenticate(guid, secret)
            : null;
    }
}
