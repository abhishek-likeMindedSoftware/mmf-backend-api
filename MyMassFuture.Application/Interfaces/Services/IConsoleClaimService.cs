using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The console Claims pages: DHE staff see every submitted claim, a college user only their own college's (another college's claim is "not found").
/// The college acknowledges a claim it received.
/// </summary>
public interface IConsoleClaimService
{
    Task<ServiceResult<GridResult<ClaimListRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<ConsoleClaimDetailDto>> GetAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>The claim's own college confirms it has the claim: the claim becomes Acknowledged and the student's tracker reads "Received by college".</summary>
    Task<ServiceResult<ConsoleClaimDetailDto>> AcknowledgeAsync(string claimNumber, CancellationToken cancellationToken);

    /// <summary>
    /// A Program Administrator withdraws a submitted claim for the student (03-business-rules.md section 4.4): the offer is freed, the student is told,
    /// the college gets a withdrawal record, and the reason is audited.
    /// </summary>
    Task<ServiceResult<ConsoleClaimDetailDto>> WithdrawAsync(string claimNumber, WithdrawOnBehalfRequest request, CancellationToken cancellationToken);
}
