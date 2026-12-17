using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>What waits on the console caller: the counts behind the side menu badges and the notification bell.</summary>
public interface IAttentionService
{
    /// <summary>
    /// DHE operators: open work items, corrections, unread student messages, failed deliveries and documents to review. Read-only
    /// staff: messages and failed deliveries. College users: their own messages, deliveries not yet acknowledged and documents to review.
    /// </summary>
    Task<ServiceResult<AttentionDto>> GetAsync(CancellationToken cancellationToken);
}
