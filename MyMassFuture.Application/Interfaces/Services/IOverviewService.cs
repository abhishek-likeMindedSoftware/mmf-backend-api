using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The console Overview (DHE_CONSOLE_PLAN.md section 11, C10): program figures for DHE staff, one college's for its users.</summary>
public interface IOverviewService
{
    /// <summary>The figures for the term with code <paramref name="termCode"/>, or the current term when it is empty.</summary>
    Task<ServiceResult<OverviewDto>> GetAsync(string? termCode, CancellationToken cancellationToken);
}
