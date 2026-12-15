namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// Tells whoever is connected that a conversation changed, so the page refreshes without a reload (SignalR in the app, nothing in tests).
/// The message itself is never pushed: the other side asks the API for it, so every read still goes through the scope checks.
/// </summary>
public interface IMessageNotifier
{
    /// <summary>The student has something new in a conversation (staff replied, or it was closed).</summary>
    Task StudentAsync(Guid studentId, Guid threadId, CancellationToken cancellationToken);

    /// <summary>Staff (and the college the conversation is with, when there is one) have something new.</summary>
    Task StaffAsync(Guid? institutionId, Guid threadId, CancellationToken cancellationToken);
}

/// <summary>Used where nothing listens live (tests, jobs).</summary>
public sealed class NullMessageNotifier : IMessageNotifier
{
    public Task StudentAsync(Guid studentId, Guid threadId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StaffAsync(Guid? institutionId, Guid threadId, CancellationToken cancellationToken) => Task.CompletedTask;
}
