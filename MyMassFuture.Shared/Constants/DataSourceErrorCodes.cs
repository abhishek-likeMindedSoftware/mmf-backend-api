namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Data Sources endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class DataSourceErrorCodes
{
    /// <summary>Run now while an earlier run of the same source has not finished.</summary>
    public const string Running = "DATA_SOURCE_RUNNING";

    /// <summary>Run now on a source that is turned off.</summary>
    public const string Inactive = "DATA_SOURCE_INACTIVE";

    /// <summary>Run now on a FileUpload source: its files are uploaded on the Offer Files page.</summary>
    public const string UploadOnly = "DATA_SOURCE_UPLOAD_ONLY";

    /// <summary>Run now on a source that has no connection built yet (the DESE SFTP pickup).</summary>
    public const string NotConfigured = "DATA_SOURCE_NOT_CONFIGURED";
}
