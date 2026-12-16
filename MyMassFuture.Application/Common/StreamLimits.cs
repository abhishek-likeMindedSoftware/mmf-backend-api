namespace MyMassFuture.Application.Common;

/// <summary>Reads uploads without trusting their declared length.</summary>
public static class StreamLimits
{
    private const int ChunkSize = 81920;

    /// <summary>
    /// Copies at most <paramref name="limit"/> bytes. Pass the size limit plus one: a destination longer than the size limit
    /// then means the source was too large, even when its declared length said otherwise.
    /// </summary>
    public static async Task CopyLimitedAsync(Stream source, Stream destination, long limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        var chunk = new byte[ChunkSize];
        long total = 0;
        int read;
        while (total < limit && (read = await source.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, limit - total)), cancellationToken)) > 0)
        {
            await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            total += read;
        }
    }
}
