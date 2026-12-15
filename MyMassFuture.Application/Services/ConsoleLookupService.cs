using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Application.Services;

/// <summary>The console's pick lists and the student picker.</summary>
public sealed class ConsoleLookupService : IConsoleLookupService
{
    public const int StudentLookupMax = 10;
    public const int StudentLookupMinLength = 2;

    private readonly IReferenceRepository _reference;
    private readonly IAccountRepository _accounts;
    private readonly ICurrentUser _currentUser;

    public ConsoleLookupService(IReferenceRepository reference, IAccountRepository accounts, ICurrentUser currentUser)
    {
        _reference = reference;
        _accounts = accounts;
        _currentUser = currentUser;
    }

    public async Task<ServiceResult<ConsoleLookupsDto>> GetLookupsAsync(CancellationToken cancellationToken)
    {
        // Institution users see only their own college.
        var institutions = await _reference.GetInstitutionsAsync(ConsoleCaller.InstitutionScope(_currentUser), cancellationToken);
        var terms = await _reference.GetTermsAsync(cancellationToken);
        var categories = await _reference.GetChoiceCategoriesAsync(cancellationToken);

        // Work items go to DHE staff who can act on them; institution users never assign work.
        var assignable = ConsoleCaller.IsStaff(_currentUser)
            ? await _accounts.GetActiveUsersInRolesAsync(RoleConstants.StaffOperatorRoles, cancellationToken)
            : [];
        return ServiceResult<ConsoleLookupsDto>.Ok(new ConsoleLookupsDto(
            institutions,
            terms,
            categories.Select(c => new ChoiceCategoryDto(c.Code, LookupCategories.DisplayName(c.Code),
                c.Choices.Select(v => new ChoiceDto(v.Code, v.Label)).ToList())).ToList(),
            assignable));
    }

    public async Task<ServiceResult<IReadOnlyList<StudentRef>>> SearchStudentsAsync(string? query, CancellationToken cancellationToken)
    {
        var term = query?.Trim() ?? string.Empty;
        return term.Length < StudentLookupMinLength
            ? ServiceResult<IReadOnlyList<StudentRef>>.Ok([])
            : ServiceResult<IReadOnlyList<StudentRef>>.Ok(await _reference.SearchStudentsAsync(term, StudentLookupMax, cancellationToken));
    }
}
