using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Services.Profiles;

/// <summary>The Profile Templates grid (DHE_CONSOLE_PLAN.md section 8.3). Opens sorted by code, newest version first.</summary>
public static class ProfileTemplateGrid
{
    public const string GridName = "profile-templates";

    public static readonly GridDefinition<ProfileTemplateRowDto, ProfileTemplateRowDto> Grid =
        new GridDefinition<ProfileTemplateRowDto, ProfileTemplateRowDto>(GridName, t => t.Id, t => t)
            .Field("code", "Code", t => t.Code)
            .Field("name", "Name", t => t.Name)
            .Field("purpose", "Purpose", t => t.Purpose)
            .Field("audience", "Audience", t => t.Audience)
            .Field("termCode", "Term", t => t.TermCode)
            .Field("institutionCode", "Institution", t => t.InstitutionCode)
            .Field("version", "Version", t => t.Version)
            .Field("status", "Status", t => t.Status)
            .Field("sectionCount", "Sections", t => t.SectionCount)
            .Field("questionCount", "Questions", t => t.QuestionCount)
            .Field("submissionCount", "Submissions", t => t.SubmissionCount)
            .Field("publishedAt", "Published", t => t.PublishedAt)
            .Field("publishedBy", "Published by", t => t.PublishedBy)
            .Search(t => t.Code, t => t.Name, t => t.TermCode, t => t.InstitutionCode)
            .SortBy("code")
            .SortBy("version", descending: true);
}
