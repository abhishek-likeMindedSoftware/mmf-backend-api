using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Auth;

/// <summary>
/// The refresh token cookie (MASTER_PLAN.md section 5.2): HttpOnly, Secure, SameSite=Strict, path <c>/api/auth</c>,
/// one per app so the portal and the console keep separate sessions in the same browser.
/// </summary>
public static class RefreshCookies
{
    public const string PortalName = "mmf_rt_portal";
    public const string ConsoleName = "mmf_rt_console";
    public const string Path = "/api/auth";

    public static string NameFor(string app) => app == AppNames.Console ? ConsoleName : PortalName;

    public static string? Read(HttpRequest request, string app) =>
        request.Cookies.TryGetValue(NameFor(app), out var value) ? value : null;

    public static void Set(HttpResponse response, string app, string token, DateTime expiresAt) =>
        response.Cookies.Append(NameFor(app), token, Options(expiresAt));

    public static void Clear(HttpResponse response, string app) =>
        response.Cookies.Delete(NameFor(app), Options(expiresAt: null));

    private static CookieOptions Options(DateTime? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expiresAt is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)) : null,
        IsEssential = true,
    };
}
