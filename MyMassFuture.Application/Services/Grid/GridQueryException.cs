namespace MyMassFuture.Application.Services.Grid;

/// <summary>A grid query names an unknown field, an operator the field cannot take or a value that does not convert.</summary>
public sealed class GridQueryException : Exception
{
    public GridQueryException(string field, string message)
        : base(message)
    {
        Field = field;
    }

    public GridQueryException()
        : this("query", "The grid query is not valid.")
    {
    }

    public GridQueryException(string message)
        : this("query", message)
    {
    }

    public GridQueryException(string message, Exception innerException)
        : base(message, innerException)
    {
        Field = "query";
    }

    /// <summary>The field (or query parameter) to name in the 400 VALIDATION_FAILED errors.</summary>
    public string Field { get; } = "query";
}
