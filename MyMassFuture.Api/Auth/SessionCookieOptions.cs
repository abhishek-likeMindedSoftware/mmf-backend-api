using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Api.Auth;

/// <summary>
/// The attributes every session cookie shares (<see cref="RefreshCookies"/> and the <see cref="FamilyAuth"/> session):
/// HttpOnly, Secure, one path, SameSite=Strict. With <see cref="AuthSettings.CrossSiteCookies"/> on, SameSite=None and
/// Partitioned instead: the browser keeps the cookie per front-end site and sends it only with requests made from that
/// site, so another site still cannot use it.
/// </summary>
public static class SessionCookieOptions
{
    /// <summary>CHIPS: the cookie is stored per top-level site and works where unpartitioned third-party cookies are blocked.</summary>
    private const string PartitionedAttribute = "Partitioned";

    /// <summary>Options for writing a session cookie that expires at <paramref name="expiresAt"/> (UTC).</summary>
    public static CookieOptions Create(string path, DateTime expiresAt, bool crossSite)
    {
        var options = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = crossSite ? SameSiteMode.None : SameSiteMode.Strict,
            Path = path,
            Expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc)),
            IsEssential = true,
        };

        if (crossSite)
        {
            options.Extensions.Add(PartitionedAttribute);
        }

        return options;
    }

    /// <summary>
    /// Removes a session cookie: an empty value that has already expired, with the same attributes, so a partitioned
    /// cookie is removed from its own partition.
    /// </summary>
    public static void Clear(HttpResponse response, string name, string path, bool crossSite) =>
        response.Cookies.Append(name, string.Empty, Create(path, DateTime.UnixEpoch, crossSite));
}
