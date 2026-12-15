using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Hubs;

/// <summary>
/// The live channel for messages. A connection joins exactly the groups its own token allows, decided here on the server: a student joins
/// only their own, DHE staff join "staff", a college user joins their college's group. The hub only says "something changed in thread X";
/// the page then asks the API for it, so every read still goes through the usual scope checks.
/// </summary>
[Authorize]
public sealed class MessagesHub : Hub
{
    public const string Path = "/hubs/messages";
    public const string ThreadChanged = "ThreadChanged";

    public static string StudentGroup(Guid studentId) => $"student:{studentId:N}";

    public static string StaffGroup => "staff";

    public static string InstitutionGroup(Guid institutionId) => $"institution:{institutionId:N}";

    private readonly ICurrentUser _user;

    public MessagesHub(ICurrentUser user)
    {
        _user = user;
    }

    public override async Task OnConnectedAsync()
    {
        if (_user.StudentId is { } studentId && !_user.IsInRole(RoleConstants.InstitutionUser))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, StudentGroup(studentId));
        }
        else if (RoleConstants.StaffRoles.Any(_user.IsInRole))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, StaffGroup);
        }
        else if (_user.IsInRole(RoleConstants.InstitutionUser) && _user.InstitutionId is { } institutionId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, InstitutionGroup(institutionId));
        }

        await base.OnConnectedAsync();
    }
}

/// <inheritdoc cref="IMessageNotifier"/>
public sealed class SignalRMessageNotifier : IMessageNotifier
{
    private readonly IHubContext<MessagesHub> _hub;

    public SignalRMessageNotifier(IHubContext<MessagesHub> hub)
    {
        _hub = hub;
    }

    public Task StudentAsync(Guid studentId, Guid threadId, CancellationToken cancellationToken) =>
        _hub.Clients.Group(MessagesHub.StudentGroup(studentId)).SendAsync(MessagesHub.ThreadChanged, threadId, cancellationToken);

    public async Task StaffAsync(Guid? institutionId, Guid threadId, CancellationToken cancellationToken)
    {
        await _hub.Clients.Group(MessagesHub.StaffGroup).SendAsync(MessagesHub.ThreadChanged, threadId, cancellationToken);
        if (institutionId is { } id) await _hub.Clients.Group(MessagesHub.InstitutionGroup(id)).SendAsync(MessagesHub.ThreadChanged, threadId, cancellationToken);
    }
}
