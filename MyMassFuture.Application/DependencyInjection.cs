using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application;

/// <summary>Registers the Application layer (the axcces-manager <c>AddApplication()</c> pattern).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // AutoMapper profiles live in this assembly (Mappers folder).
        services.AddAutoMapper(_ => { }, typeof(DependencyInjection).Assembly);

        // Auth (B3). The settings classes are bound and validated by the host.
        services.TryAddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
        services.TryAddSingleton<ITokenService, TokenService>();
        services.AddScoped<AccountSessionFactory>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IDemoAuthService, DemoAuthService>();
        services.AddScoped<IImpersonationService, ImpersonationService>();
        services.AddScoped<IEmailComposer, EmailComposer>();
        services.AddScoped<IStudentEmails, StudentEmails>();
        services.AddScoped<IInvitationService, Services.Students.InvitationService>();
        services.AddScoped<IStudentImportService, Services.Students.StudentImportService>();
        services.AddScoped<IInstitutionImportService, Services.Reference.InstitutionImportService>();

        // Profile templates (B7a).
        services.AddScoped<IProfileTemplateService, Services.Profiles.ProfileTemplateService>();
        services.AddScoped<IProfileLibraryService, Services.Profiles.ProfileLibraryService>();
        services.AddScoped<IConsoleLookupService, ConsoleLookupService>();
        services.AddScoped<IOverviewService, Services.Overview.OverviewService>();
        services.AddScoped<IAttentionService, Services.Overview.AttentionService>();
        services.AddScoped<IGridService, Services.Grid.GridService>();
        services.AddScoped<IStudentGridService, Services.Students.StudentGridService>();
        services.AddScoped<IUserGridService, Services.Users.UserGridService>();
        services.AddScoped<IUserService, Services.Users.UserService>();
        services.AddScoped<IRoleService, Services.Users.RoleService>();

        // Offer files, work queue and record linking (B5, B6).
        services.AddScoped<Services.WorkItems.WorkItemFactory>();
        services.AddScoped<IOfferFileService, Services.OfferFiles.OfferFileService>();
        services.AddScoped<IWorkItemService, Services.WorkItems.WorkItemService>();
        services.AddScoped<IPublicService, Services.Public.PublicService>();
        services.AddScoped<IOfferService, Services.Offers.OfferService>();
        services.AddScoped<IClaimService, Services.Claims.ClaimService>();
        services.AddScoped<IClaimCollegeFormService, Services.Claims.ClaimCollegeFormService>();
        services.AddScoped<IConsoleClaimService, Services.Claims.ConsoleClaimService>();

        // Deliveries to the colleges (B11/C6): queued with the claim and sent right after it saves (no background worker yet).
        services.AddScoped<IDeliveryDispatcher, Services.Deliveries.DeliveryDispatcher>();
        services.AddScoped<IDeliveryService, Services.Deliveries.DeliveryService>();
        services.AddScoped<IDataSourceRunner, Services.DataSources.InstitutionDeliveryRunner>();
        services.AddScoped<IDataSourceService, Services.DataSources.DataSourceService>();
        services.AddScoped<IGuardianAccessService, Services.Family.GuardianAccessService>();
        services.AddScoped<IFamilyService, Services.Family.FamilyService>();
        services.AddScoped<IClaimFormService, Services.ClaimForms.ClaimFormService>();
        services.AddScoped<ILinkingService, Services.Linking.LinkingService>();
        services.AddScoped<IStudentRecordService, Services.Students.StudentRecordService>();
        services.AddScoped<IStudentManageService, Services.Students.StudentManageService>();
        services.AddScoped<IStudentActionService, Services.Students.StudentActionService>();
        services.AddScoped<IAuditService, Services.Audit.AuditService>();
        services.AddScoped<IReportService, Services.Reports.ReportService>();
        services.AddScoped<Services.Reports.Builder.ReportDatasetCatalog>();
        services.AddScoped<IReportBuilderService, Services.Reports.Builder.ReportBuilderService>();
        services.AddScoped<ISavedReportService, Services.Reports.Builder.SavedReportService>();
        services.AddScoped<IStudent360Service, Services.Students.Student360Service>();
        services.AddScoped<ICorrectionService, Services.Students.CorrectionService>();
        services.AddScoped<IConsoleOfferService, Services.Offers.ConsoleOfferService>();

        // The student's own records: home, checklist, documents, messages, notifications and profile.
        services.AddScoped<IPortalHomeService, Services.Records.PortalHomeService>();
        services.AddScoped<ITaskService, Services.Records.TaskService>();
        services.AddScoped<IDocumentService, Services.Records.DocumentService>();
        services.AddScoped<IStudentLetterService, Services.Records.StudentLetterService>();
        services.AddScoped<IMessageService, Services.Records.MessageService>();
        services.AddScoped<IConsoleMessageService, Services.Records.ConsoleMessageService>();
        services.AddScoped<IConsoleDocumentService, Services.Records.ConsoleDocumentService>();
        services.AddScoped<IDemoService, Services.Demo.DemoService>();
        services.AddScoped<ISystemContentService, Services.Content.SystemContentService>();
        services.TryAddSingleton<IMessageNotifier, NullMessageNotifier>();
        services.AddScoped<INotificationService, Services.Records.NotificationService>();
        services.AddScoped<IProfileService, Services.Records.ProfileService>();
        services.AddScoped<IProfileFormService, Services.Records.ProfileFormService>();

        // Reference data (C8).
        services.AddScoped<IReferenceDataService, Services.Reference.ReferenceDataService>();
        services.AddScoped<IInstitutionDetailService, Services.Reference.InstitutionDetailService>();
        services.AddScoped<IProgramSettingsService, Services.Reference.ProgramSettingsService>();
        services.AddScoped<IDeadlineReminderService, Services.Reference.DeadlineReminderService>();

        // Document templates (DOCX letters rendered with DevExpress behind IDocumentRenderer).
        services.AddScoped<IDocumentTemplateService, Services.DocumentTemplates.DocumentTemplateService>();

        // Content blocks, acknowledgments, consents and email templates (C8 content).
        services.AddScoped<IContentService, Services.Content.ContentService>();

        return services;
    }
}
