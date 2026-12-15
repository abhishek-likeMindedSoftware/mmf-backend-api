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
        services.AddScoped<IEmailComposer, EmailComposer>();

        // Profile templates (B7a).
        services.AddScoped<IProfileTemplateService, Services.Profiles.ProfileTemplateService>();
        services.AddScoped<IProfileLibraryService, Services.Profiles.ProfileLibraryService>();
        services.AddScoped<IConsoleLookupService, ConsoleLookupService>();
        services.AddScoped<IGridService, Services.Grid.GridService>();
        services.AddScoped<IStudentGridService, Services.Students.StudentGridService>();
        services.AddScoped<IUserGridService, Services.Users.UserGridService>();
        services.AddScoped<IUserService, Services.Users.UserService>();
        services.AddScoped<IRoleService, Services.Users.RoleService>();

        // Offer files, work queue and record linking (B5, B6).
        services.AddScoped<Services.WorkItems.WorkItemFactory>();
        services.AddScoped<IOfferFileService, Services.OfferFiles.OfferFileService>();
        services.AddScoped<IWorkItemService, Services.WorkItems.WorkItemService>();
        services.AddScoped<ILinkingService, Services.Linking.LinkingService>();
        services.AddScoped<IStudentRecordService, Services.Students.StudentRecordService>();
        services.AddScoped<IStudent360Service, Services.Students.Student360Service>();

        // Reference data (C8).
        services.AddScoped<IReferenceDataService, Services.Reference.ReferenceDataService>();

        return services;
    }
}
