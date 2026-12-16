namespace MyMassFuture.Infrastructure.Services;

/// <summary>
/// The key of a stored file, the same for every storage: <c>{folder}/{yyyy}/{MM}/{guid}{extension}</c>. The uploaded name
/// never becomes part of it.
/// </summary>
internal static class StorageKeys
{
    public static string Create(string folder, string fileName, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (folder.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
        {
            throw new ArgumentException("A storage folder is letters, digits and hyphens only.", nameof(folder));
        }

        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (extension.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.'))
        {
            extension = string.Empty;
        }

        return $"{folder}/{now:yyyy}/{now:MM}/{Guid.NewGuid():N}{extension}";
    }
}
