using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MyMassFuture.Infrastructure.Data.Conventions;

/// <summary>
/// Stores DateTime values as UTC and reads them back with <see cref="DateTimeKind.Utc"/>, so the API
/// always sends ISO 8601 with <c>Z</c>. A local time is converted; an unspecified one is taken as UTC.
/// </summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}
