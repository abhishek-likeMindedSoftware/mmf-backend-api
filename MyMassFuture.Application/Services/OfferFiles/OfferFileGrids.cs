using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.OfferFiles;

namespace MyMassFuture.Application.Services.OfferFiles;

/// <summary>The grids of the Offer files pages (DHE_CONSOLE_PLAN.md section 8.1): files, a file's rows and the offers it loaded.</summary>
public static class OfferFileGrids
{
    /// <summary>Every version of every term, newest first.</summary>
    public static readonly GridDefinition<OfferFileGridSource, OfferFileRowDto> Files =
        new GridDefinition<OfferFileGridSource, OfferFileRowDto>("offer-files", f => f.Id, ToFileRow)
            .Field("version", "Version", f => f.Version)
            .Field("fileName", "File name", f => f.FileName)
            .Field("term.code", "Term", f => f.TermCode)
            .Field("status", "Status", f => f.Status)
            .Field("isCurrent", "Current", f => f.IsCurrent)
            .Field("totalRows", "Total rows", f => f.TotalRows)
            .Field("validRows", "Valid rows", f => f.ValidRows)
            .Field("errorRows", "Error rows", f => f.ErrorRows)
            .Field("duplicateRows", "Duplicate rows", f => f.DuplicateRows)
            .Field("uploadedBy", "Uploaded by", f => f.UploadedBy)
            .Field("receivedAt", "Uploaded on", f => f.ReceivedAt)
            .Field("validatedAt", "Validated on", f => f.ValidatedAt)
            .Field("publishedAt", "Published on", f => f.PublishedAt)
            .Search(f => f.FileName, f => f.TermCode, f => f.UploadedBy)
            .SortBy("receivedAt", descending: true);

    /// <summary>A file's rows in file order. The Errors tab filters <c>status:in:Error|Duplicate</c>.</summary>
    public static readonly GridDefinition<OfferFileRecordGridSource, OfferFileRecordDto> Records =
        new GridDefinition<OfferFileRecordGridSource, OfferFileRecordDto>("offer-file-records", r => r.Id, ToRecord)
            .Field("rowNumber", "Row", r => r.RowNumber)
            .Field("sasid", "SASID", r => r.Sasid)
            .Field("studentName", "Student", r => r.StudentName)
            .Field("institutionCode", "Institution code", r => r.InstitutionCode)
            .Field("programCode", "Program code", r => r.ProgramCode)
            .Field("offerType", "Offer type", r => r.OfferType)
            .Field("status", "Status", r => r.Status)
            .Field("errorMessages", "Reasons", r => r.ErrorMessages)
            .Search(r => r.Sasid, r => r.StudentName, r => r.InstitutionCode, r => r.ProgramCode, r => r.ErrorMessages)
            .SortBy("rowNumber");

    /// <summary>Offers with their student, college and figures; the Offers created tab narrows it to one file.</summary>
    public static readonly GridDefinition<ConsoleOfferGridSource, ConsoleOfferRowDto> Offers =
        new GridDefinition<ConsoleOfferGridSource, ConsoleOfferRowDto>("offers", o => o.Id, ToOffer)
            .Field("student.lastName", "Last name", o => o.StudentLastName)
            .Field("student.firstName", "First name", o => o.StudentFirstName)
            .Field("student.sasidLast4", "SASID (last 4)", o => o.SasidLast4)
            .Field("institution.code", "Institution", o => o.InstitutionCode)
            .Field("institution.segment", "Segment", o => o.InstitutionSegment)
            .Field("programName", "Program", o => o.ProgramName)
            .Field("term.code", "Term", o => o.TermCode)
            .Field("offerType", "Offer type", o => o.OfferType)
            .Field("status", "Status", o => o.Status)
            .Field("estimatedNetCost", "Estimated net cost (sample figure)", o => o.EstimatedNetCost)
            .Field("fileVersion", "File version", o => o.FileVersion)
            .Field("issuedAt", "Issued", o => o.IssuedAt)
            .Search(o => o.StudentLastName, o => o.StudentFirstName, o => o.StudentPreferredName, o => o.Sasid,
                o => o.InstitutionCode, o => o.InstitutionShortName, o => o.ProgramName)
            .SortBy("student.lastName")
            .SortBy("student.firstName")
            .SortBy("institution.code");

    public static OfferFileRowDto ToFileRow(OfferFileGridSource f) => new()
    {
        Id = f.Id,
        FileName = f.FileName,
        Version = f.Version,
        Term = new TermRef(f.TermCode, f.TermName),
        Status = f.Status,
        IsCurrent = f.IsCurrent,
        TotalRows = f.TotalRows,
        ValidRows = f.ValidRows,
        ErrorRows = f.ErrorRows,
        DuplicateRows = f.DuplicateRows,
        UploadedBy = f.UploadedBy,
        ReceivedAt = f.ReceivedAt,
        ValidatedAt = f.ValidatedAt,
        PublishedAt = f.PublishedAt,
    };

    public static OfferFileRecordDto ToRecord(OfferFileRecordGridSource r) => new()
    {
        Id = r.Id,
        RowNumber = r.RowNumber,
        Status = r.Status,
        Sasid = r.Sasid,
        StudentName = r.StudentName,
        InstitutionCode = r.InstitutionCode,
        ProgramCode = r.ProgramCode,
        OfferType = r.OfferType,
        ErrorMessages = OfferFileValidator.ErrorsOf(r.ErrorMessages),
        RawData = OfferFileValidator.ReadRaw(r.RawData),
        OfferId = r.OfferId,
    };

    public static ConsoleOfferRowDto ToOffer(ConsoleOfferGridSource o) => new()
    {
        Id = o.Id,
        Student = new StudentRef(
            o.StudentId, $"{o.StudentPreferredName ?? o.StudentFirstName} {o.StudentLastName}", o.StudentLastName, o.StudentFirstName,
            o.SasidLast4),
        Institution = new InstitutionRef(o.InstitutionCode, o.InstitutionShortName, o.InstitutionSlug, o.InstitutionSegment),
        ProgramName = o.ProgramName,
        Term = new TermRef(o.TermCode, o.TermName),
        OfferType = o.OfferType,
        Status = o.Status,
        EstimatedNetCost = o.EstimatedNetCost,
        FileVersion = o.FileVersion,
        IssuedAt = o.IssuedAt,
    };
}
