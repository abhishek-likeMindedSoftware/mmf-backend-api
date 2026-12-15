namespace MyMassFuture.Application.Tests.Data.SqlServer;

/// <summary>
/// A test that needs a real SQL Server (constraint, migration and trigger tests, CLAUDE.md "Tests"). It runs when the
/// <c>MMF_TEST_SQLSERVER</c> environment variable holds a server connection string without a database, for example
/// <c>Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True</c>; otherwise it is skipped.
/// Each test class creates and drops its own database.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "MMF_TEST_SQLSERVER";

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"Set {ConnectionVariable} to a SQL Server connection string to run the SQL Server tests.";
        }
    }
}
