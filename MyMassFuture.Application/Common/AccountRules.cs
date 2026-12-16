using System.Net.Mail;
using System.Text.RegularExpressions;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Application.Common;

/// <summary>
/// Account rules shared by registration, console user management, sign-in, reset and change password
/// (MASTER_PLAN.md section 5.1).
/// </summary>
public static partial class AccountRules
{
    public const int MinPasswordLength = 10;

    /// <summary>Matches <c>AppUser.DisplayName</c> string(100).</summary>
    public const int DisplayNameMaxLength = 100;

    /// <summary>Emails are stored trimmed and lower case, so lookups are exact.</summary>
    public static string NormalizeEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToLowerInvariant();
    }

    /// <summary>Usernames are stored trimmed and lower case, so lookups are exact.</summary>
    public static string NormalizeUserName(string userName)
    {
        ArgumentNullException.ThrowIfNull(userName);
        return userName.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// 3 to 50 letters, digits, dots, hyphens or underscores, starting with a letter or digit. Never "@", so
    /// <see cref="IsEmailLogin"/> can tell a username from an email.
    /// </summary>
    public static bool IsValidUserName(string normalizedUserName) =>
        normalizedUserName.Length is >= AuthFieldLimits.UserNameMin and <= AuthFieldLimits.UserName
        && UserNameRegex().IsMatch(normalizedUserName);

    /// <summary>A sign-in name with "@" is an email; anything else is a username.</summary>
    public static bool IsEmailLogin(string normalizedLogin) => normalizedLogin.Contains('@', StringComparison.Ordinal);

    /// <summary>An optional phone number: trimmed, or null when blank.</summary>
    public static string? NormalizePhone(string? phoneNumber) =>
        string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();

    /// <summary>An address with a user and a dotted host, no longer than <paramref name="maxLength"/>, as <see cref="MailAddress"/> reads it.</summary>
    public static bool IsEmail(string value, int maxLength) =>
        value.Length <= maxLength && MailAddress.TryCreate(value, out var address) && address.Address == value
        && address.Host.Contains('.', StringComparison.Ordinal);

    /// <summary>"First Last", cut to the column length.</summary>
    public static string DisplayName(string firstName, string lastName)
    {
        var name = $"{firstName.Trim()} {lastName.Trim()}".Trim();
        return name.Length <= DisplayNameMaxLength ? name : name[..DisplayNameMaxLength];
    }

    /// <summary>At least 10 characters with a letter and a number, and not equal to the email or the username.</summary>
    public static bool IsStrongPassword(string password, string email, string? userName = null)
    {
        ArgumentNullException.ThrowIfNull(password);

        var trimmed = password.Trim();
        return password.Length >= MinPasswordLength
            && password.Any(char.IsLetter)
            && password.Any(char.IsDigit)
            && !string.Equals(trimmed, email?.Trim(), StringComparison.OrdinalIgnoreCase)
            && !string.Equals(trimmed, userName?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex UserNameRegex();
}
