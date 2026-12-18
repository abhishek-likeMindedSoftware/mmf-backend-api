namespace MyMassFuture.Shared.DTOs.Reference;

// Deadline reminders (DHE_CONSOLE_PLAN.md section 8.3, GET /console/settings/reminders and POST /console/settings/reminders/send).

/// <summary>Where the deadline reminders stand today, shown on Program Settings.</summary>
public sealed class ReminderStatusDto
{
    /// <summary>The "Send deadline reminders" setting.</summary>
    public bool Enabled { get; set; }

    /// <summary>The reminder days from Program Settings, largest first.</summary>
    public int[] ReminderDays { get; set; } = [];

    public string? TermName { get; set; }

    /// <summary>UTC. When the current term's claim window opens; null when there is no term.</summary>
    public DateTime? OpensAt { get; set; }

    /// <summary>UTC. The current term's claim deadline; null when there is no term.</summary>
    public DateTime? DeadlineAt { get; set; }

    /// <summary>UTC. The last moment a student can withdraw or change a claim (the term's change-selection deadline, else the claim deadline).</summary>
    public DateTime? WithdrawDeadlineAt { get; set; }

    /// <summary>Whole days from today (Eastern Time) to the deadline day; null when there is no term or the claim window is closed.</summary>
    public int? DaysLeft { get; set; }

    /// <summary>True when today is a reminder day and the claim window is open.</summary>
    public bool DueToday { get; set; }

    /// <summary>Students who would get today's reminder if it were sent now (zero when none is due).</summary>
    public int PendingCount { get; set; }

    /// <summary>UTC. When a reminder was last sent; null when none was.</summary>
    public DateTime? LastSentAt { get; set; }
}

/// <summary>The result of sending the reminders that are due.</summary>
public sealed class ReminderRunDto
{
    public int Sent { get; set; }

    /// <summary>Students still waiting for today's reminder after this run (a run sends at most one batch).</summary>
    public int Remaining { get; set; }
}
