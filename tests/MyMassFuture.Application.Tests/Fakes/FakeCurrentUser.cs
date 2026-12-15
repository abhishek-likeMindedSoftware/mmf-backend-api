using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Fakes;

/// <summary>A caller the test sets. Defaults to <c>system</c>.</summary>
public sealed class FakeCurrentUser : ICurrentUser
{
    public bool IsAuthenticated { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string? Email { get; set; }
    public IReadOnlyCollection<string> Roles { get; set; } = [];
    public string? App { get; set; }
    public Guid? SessionId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? GuardianId { get; set; }
    public Guid? GuardianAccessId { get; set; }
    public Guid? InstitutionId { get; set; }
    public bool IsPreview { get; set; }
    public ActorType ActorType { get; set; } = ActorType.System;
    public string ActorId { get; set; } = "system";
    public string? CorrelationId { get; set; }
    public string? IpAddress { get; set; }

    public bool IsInRole(string role) => Roles.Contains(role);

    public static FakeCurrentUser Student(Guid studentId) => new()
    {
        IsAuthenticated = true,
        UserId = Guid.NewGuid(),
        Roles = [RoleConstants.Student],
        App = AppNames.Portal,
        StudentId = studentId,
        ActorType = ActorType.Student,
        ActorId = $"student:{studentId}",
    };

    public static FakeCurrentUser Staff(string userName, string role = RoleConstants.OperationsAnalyst) => new()
    {
        IsAuthenticated = true,
        UserId = Guid.NewGuid(),
        UserName = userName,
        Roles = [role],
        App = AppNames.Console,
        ActorType = ActorType.Staff,
        ActorId = $"staff:{userName}",
    };
}
