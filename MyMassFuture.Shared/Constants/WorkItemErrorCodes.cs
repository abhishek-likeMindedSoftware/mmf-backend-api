namespace MyMassFuture.Shared.Constants;

/// <summary><c>errorCode</c> values of the console Work queue endpoints (DHE_CONSOLE_PLAN.md sections 8.3 and 8.5).</summary>
public static class WorkItemErrorCodes
{
    /// <summary>Assign or resolve on an item that is already resolved.</summary>
    public const string Resolved = "WORK_ITEM_RESOLVED";

    /// <summary>The assignee is not an active Program Administrator, Super Administrator or Operations Analyst.</summary>
    public const string UserNotAssignable = "USER_NOT_ASSIGNABLE";
}
