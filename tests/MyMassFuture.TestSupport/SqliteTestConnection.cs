using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace MyMassFuture.TestSupport;

/// <summary>
/// An open SQLite in-memory connection for tests. SQLite has no <c>ISJSON</c>, so the connection gets one: the JSON
/// check constraints hold in tests as in SQL Server. Keep the connection open for the test's life; the schema lives in it.
/// </summary>
public static class SqliteTestConnection
{
    public static SqliteConnection OpenInMemory()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        connection.CreateFunction<string?, int?>("ISJSON", IsJson, isDeterministic: true);
        return connection;
    }

    /// <summary>SQL Server <c>ISJSON</c>: 1 for valid JSON, 0 otherwise, null for null.</summary>
    private static int? IsJson(string? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            using var _ = JsonDocument.Parse(value);
            return 1;
        }
        catch (JsonException)
        {
            return 0;
        }
    }
}
