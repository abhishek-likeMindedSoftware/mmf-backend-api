using System.Text.Json;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.DocumentTemplates;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The Published version 1 of each document template in English and Spanish (06-seed-data.md, MASTER_PLAN.md section 10.1).
/// The DOCX files are written by <see cref="IDocumentRenderer.CreateDocxAsync"/> (DevExpress in the app, a stand-in in tests) and
/// kept through <see cref="IFileStorage"/>, so no binary file sits in the repository. Every placeholder used is one the code allows.
/// </summary>
internal static class DocumentTemplateSeed
{
    public const string English = "en";
    public const string Spanish = "es";

    private sealed record SeedTemplate(string Code, string Language, string Title, string[] Paragraphs);

    private static readonly SeedTemplate[] Templates =
    [
        new(DocumentTemplateCodes.ClaimReceipt, English, "Claim receipt",
        [
            "Claim receipt",
            "[Student Full Name]",
            "[Mailing Address]",
            "Dear [Student Preferred Name],",
            "We received your claim [Claim Number] for [Program] at [Institution] for [Term].",
            "Student: [Student Full Name], SASID ending in [SASID Last 4]",
            "Housing interest: [Housing Interest]",
            "Submitted: [Submitted At ET]",
            "Acknowledgments you accepted:",
            "[Acknowledgments]",
            "Consents given:",
            "[Consents]",
            "Follow your claim in the portal: [Portal Link]",
            "Massachusetts Department of Higher Education, Direct Admissions",
        ]),
        new(DocumentTemplateCodes.ClaimReceipt, Spanish, "Recibo de la solicitud",
        [
            "Recibo de la solicitud",
            "[Student Full Name]",
            "[Mailing Address]",
            "Hola, [Student Preferred Name]:",
            "Recibimos tu solicitud [Claim Number] para [Program] en [Institution] para [Term].",
            "Estudiante: [Student Full Name], SASID que termina en [SASID Last 4]",
            "Interés en vivienda: [Housing Interest]",
            "Enviada: [Submitted At ET]",
            "Declaraciones que aceptaste:",
            "[Acknowledgments]",
            "Consentimientos otorgados:",
            "[Consents]",
            "Sigue tu solicitud en el portal: [Portal Link]",
            "Departamento de Educación Superior de Massachusetts, Admisión Directa",
        ]),
        new(DocumentTemplateCodes.OfferLetter, English, "Offer letter",
        [
            "Your offer from [Institution]",
            "[Student Full Name]",
            "[Mailing Address]",
            "Dear [Student Full Name],",
            "[Institution] offers you a place in [Program] for [Term]. Offer type: [Offer Type].",
            "[Additional Step Note]",
            "Estimated cost for one year (every amount is an estimate or a sample figure):",
            "Tuition: [Tuition]",
            "Mandatory fees: [Mandatory Fees]",
            "Housing: [Housing]",
            "Meals: [Meals]",
            "Books and supplies: [Books and Supplies]",
            "Transportation: [Transportation]",
            "Personal: [Personal]",
            "Total cost: [Total Cost]",
            "Grants and scholarships:",
            "[Aid Lines]",
            "Total grants: [Total Grants]",
            "Estimated net cost: [Estimated Net Cost]",
            "Claim your spot by [Claim Deadline ET].",
            "Massachusetts Department of Higher Education, Direct Admissions",
        ]),
        new(DocumentTemplateCodes.OfferLetter, Spanish, "Carta de oferta",
        [
            "Tu oferta de [Institution]",
            "[Student Full Name]",
            "[Mailing Address]",
            "Hola, [Student Full Name]:",
            "[Institution] te ofrece un lugar en [Program] para [Term]. Tipo de oferta: [Offer Type].",
            "[Additional Step Note]",
            "Costo estimado de un año (cada cantidad es un estimado o una cifra de ejemplo):",
            "Matrícula: [Tuition]",
            "Cuotas obligatorias: [Mandatory Fees]",
            "Vivienda: [Housing]",
            "Comidas: [Meals]",
            "Libros y materiales: [Books and Supplies]",
            "Transporte: [Transportation]",
            "Gastos personales: [Personal]",
            "Costo total: [Total Cost]",
            "Becas y subvenciones:",
            "[Aid Lines]",
            "Total de becas: [Total Grants]",
            "Costo neto estimado: [Estimated Net Cost]",
            "Reserva tu lugar antes del [Claim Deadline ET].",
            "Departamento de Educación Superior de Massachusetts, Admisión Directa",
        ]),
        new(DocumentTemplateCodes.WithdrawalConfirmation, English, "Withdrawal confirmation",
        [
            "Withdrawal confirmation",
            "[Student Full Name]",
            "[Mailing Address]",
            "Dear [Student Full Name],",
            "Your claim [Claim Number] at [Institution] was withdrawn on [Withdrawn At ET].",
            "Reason: [Reason]",
            "If this was a mistake, contact the DHE Direct Admissions team.",
            "Massachusetts Department of Higher Education, Direct Admissions",
        ]),
        new(DocumentTemplateCodes.WithdrawalConfirmation, Spanish, "Confirmación de retiro",
        [
            "Confirmación de retiro",
            "[Student Full Name]",
            "[Mailing Address]",
            "Hola, [Student Full Name]:",
            "Tu solicitud [Claim Number] en [Institution] se retiró el [Withdrawn At ET].",
            "Motivo: [Reason]",
            "Si fue un error, comunícate con el equipo de Admisión Directa del DHE.",
            "Departamento de Educación Superior de Massachusetts, Admisión Directa",
        ]),
    ];

    public static async Task AddAsync(
        MyMassFutureDbContext db, IDocumentRenderer renderer, IFileStorage storage, DateTime now, CancellationToken cancellationToken)
    {
        foreach (var seed in Templates)
        {
            var fileName = $"{seed.Code}_{seed.Language}{DocumentTemplateService.Extension}";
            using var content = new MemoryStream(await renderer.CreateDocxAsync(seed.Paragraphs, cancellationToken));
            db.DocumentTemplates.Add(new DocumentTemplate
            {
                Id = Guid.NewGuid(),
                Code = seed.Code,
                Language = seed.Language,
                Title = seed.Title,
                FileName = fileName,
                StorageKey = await storage.SaveAsync(DocumentTemplateService.StorageFolder, fileName, content, cancellationToken),
                PlaceholdersJson = JsonSerializer.Serialize(DocumentPlaceholders.NamesIn(string.Join('\n', seed.Paragraphs))),
                Status = PublishStatus.Published,
                Version = 1,
                PublishedAt = now,
            });
        }
    }
}
