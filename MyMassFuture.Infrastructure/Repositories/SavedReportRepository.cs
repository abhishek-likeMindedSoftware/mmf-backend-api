using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="ISavedReportRepository"/>
public sealed class SavedReportRepository : ISavedReportRepository
{
    private const char RoleSeparator = ',';

    private readonly MyMassFutureDbContext _db;

    public SavedReportRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<SavedReportView>> ListVisibleAsync(Guid userId, IReadOnlyCollection<string> roles, CancellationToken cancellationToken) =>
        await Views(Visible(userId, roles).OrderBy(r => r.Name)).ToListAsync(cancellationToken);

    public Task<SavedReportView?> GetVisibleAsync(Guid id, Guid userId, IReadOnlyCollection<string> roles, CancellationToken cancellationToken) =>
        Views(Visible(userId, roles).Where(r => r.Id == id)).FirstOrDefaultAsync(cancellationToken);

    public Task<SavedReport?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.SavedReports.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(SavedReport report) => _db.SavedReports.Add(report);

    public void Remove(SavedReport report) => _db.SavedReports.Remove(report);

    private static IQueryable<SavedReportView> Views(IQueryable<SavedReport> reports) =>
        reports.Select(r => new SavedReportView(
            r.Id, r.Name, r.Dataset, r.DefinitionJson, r.OwnerId, r.Owner.DisplayName, r.SharedWithRoles, r.UpdatedAt ?? r.CreatedAt));

    /// <summary>
    /// Owned by the user, or shared with one of their roles: <c>',' + SharedWithRoles + ','</c> holds <c>',Role,'</c>, one
    /// parameter per role (a user has a handful).
    /// </summary>
    private IQueryable<SavedReport> Visible(Guid userId, IReadOnlyCollection<string> roles)
    {
        Expression<Func<SavedReport, bool>> owned = r => r.OwnerId == userId;
        var body = owned.Body;
        foreach (var role in roles.Where(r => !string.IsNullOrWhiteSpace(r) && !r.Contains(RoleSeparator, StringComparison.Ordinal)).Distinct())
        {
            var pattern = $"{RoleSeparator}{role}{RoleSeparator}";
            Expression<Func<SavedReport, bool>> shared = r => ("," + r.SharedWithRoles + ",").Contains(pattern);
            body = Expression.OrElse(body, new Rebinder(shared.Parameters[0], owned.Parameters[0]).Visit(shared.Body));
        }

        return _db.SavedReports.AsNoTracking().Where(Expression.Lambda<Func<SavedReport, bool>>(body, owned.Parameters));
    }

    private sealed class Rebinder(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
