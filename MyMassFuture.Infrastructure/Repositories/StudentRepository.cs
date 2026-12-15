using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IStudentRepository"/>
public sealed class StudentRepository : IStudentRepository
{
    private const int SasidSuffixLength = 4;

    private readonly MyMassFutureDbContext _db;

    public StudentRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public IQueryable<StudentGridSource> GridRows()
    {
        // Scalar subqueries (not APPLY), so SQLite translates them too. The claim subqueries name the active statuses (not "<> Withdrawn") so SQL Server can use the filtered
        // index UX_Claims_Student_Active; there is at most one such claim per student.
        var activity = _db.Students.AsNoTracking().Select(s => new
        {
            Student = s,
            s.HighSchool,
            ClaimNumber = _db.Claims
                .Where(c => c.StudentId == s.Id &&
                    (c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Submitted ||
                     c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => c.ClaimNumber)
                .FirstOrDefault(),
            ClaimStatus = _db.Claims
                .Where(c => c.StudentId == s.Id &&
                    (c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Submitted ||
                     c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => (ClaimStatus?)c.Status)
                .FirstOrDefault(),
            LastEventAt = _db.ClaimEvents
                .Where(e => e.StudentId == s.Id)
                .OrderByDescending(e => e.OccurredAt)
                .Select(e => (DateTime?)e.OccurredAt)
                .FirstOrDefault(),
        });

        return activity.Select(r => new StudentGridSource
        {
            Id = r.Student.Id,
            LastName = r.Student.LastName,
            FirstName = r.Student.FirstName,
            PreferredName = r.Student.PreferredName,
            Sasid = r.Student.Sasid,
            SasidLast4 = r.Student.Sasid.Length > SasidSuffixLength
                ? r.Student.Sasid.Substring(r.Student.Sasid.Length - SasidSuffixLength)
                : r.Student.Sasid,
            Email = r.Student.Email,
            HighSchool = r.HighSchool.Name,
            District = r.HighSchool.District,
            ClassYear = r.Student.GraduationYear,
            LinkStatus = r.Student.LinkStatus,
            OfferCount = _db.Offers.Count(o => o.StudentId == r.Student.Id),
            ClaimNumber = r.ClaimNumber,
            ClaimStatus = r.ClaimStatus,
            LastActivityAt = r.LastEventAt == null || (r.Student.LinkedAt != null && r.Student.LinkedAt > r.LastEventAt)
                ? r.Student.LinkedAt
                : r.LastEventAt,
        });
    }

    public Task<Student360View?> Get360Async(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new Student360View
            {
                Id = s.Id,
                FirstName = s.FirstName,
                MiddleName = s.MiddleName,
                LastName = s.LastName,
                PreferredName = s.PreferredName,
                Sasid = s.Sasid,
                DateOfBirth = s.DateOfBirth,
                HighSchool = s.HighSchool.Name,
                District = s.HighSchool.District,
                ClassYear = s.GraduationYear,
                LinkStatus = s.LinkStatus,
                UserId = s.UserId,
                LinkedAccountEmail = s.User == null ? null : s.User.Email,
                LinkedAt = s.LinkedAt,
                CompletenessPercent = s.ProfileCompletenessPercent,
                Counts = new StudentCountsDto(
                    _db.Offers.Count(o => o.StudentId == s.Id),
                    _db.Claims.Count(c => c.StudentId == s.Id),
                    _db.StudentTasks.Count(t => t.StudentId == s.Id && t.Status != StudentTaskStatus.Done),
                    _db.StudentDocuments.Count(d => d.StudentId == s.Id),
                    _db.MessageThreads.Count(t => t.StudentId == s.Id && t.Status == ThreadStatus.Open),
                    _db.ProfileChangeRequests.Count(r => r.StudentId == s.Id &&
                        (r.Status == ChangeRequestStatus.Submitted || r.Status == ChangeRequestStatus.InReview))),
            })
            .FirstOrDefaultAsync(cancellationToken);

    public Task<StudentCardView?> GetCardAsync(Guid studentId, CancellationToken cancellationToken) =>
        _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new StudentCardView
            {
                Id = s.Id,
                FirstName = s.FirstName,
                LastName = s.LastName,
                PreferredName = s.PreferredName,
                Sasid = s.Sasid,
                DateOfBirth = s.DateOfBirth,
                HighSchool = s.HighSchool.Name,
                ClassYear = s.GraduationYear,
                LinkStatus = s.LinkStatus,
                OfferCount = _db.Offers.Count(o => o.StudentId == s.Id),
                ClaimNumber = _db.Claims
                    .Where(c => c.StudentId == s.Id && c.Status != ClaimStatus.Withdrawn)
                    .OrderByDescending(c => c.CreatedAt)
                    .Select(c => c.ClaimNumber)
                    .FirstOrDefault(),
                ClaimStatus = _db.Claims
                    .Where(c => c.StudentId == s.Id && c.Status != ClaimStatus.Withdrawn)
                    .OrderByDescending(c => c.CreatedAt)
                    .Select(c => (ClaimStatus?)c.Status)
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
}
