using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Services.Public;

/// <inheritdoc cref="IPublicService"/>
public sealed class PublicService : IPublicService
{
    private const string English = "en";
    private const string LandingFaqKey = "landing_faq";

    /// <summary>The five portal languages. A language with no Published version of a block falls back to English.</summary>
    private static readonly IReadOnlyList<string> Languages = StudentManageLimits.Languages;

    private readonly IPublicRepository _repository;

    public PublicService(IPublicRepository repository)
    {
        _repository = repository;
    }

    public async Task<ServiceResult<LandingDto>> GetLandingAsync(string? language, CancellationToken cancellationToken)
    {
        var term = await _repository.GetCurrentTermAsync(cancellationToken);
        var faq = await FindBlockAsync(LandingFaqKey, language, cancellationToken);
        if (term is null || faq is null)
        {
            return ServiceResult<LandingDto>.NotFound("The landing page is not set up yet.");
        }

        var segments = await _repository.GetLandingSegmentsAsync(cancellationToken);
        return ServiceResult<LandingDto>.Ok(new LandingDto(term, faq, segments));
    }

    public async Task<ServiceResult<SupportDto>> GetSupportAsync(CancellationToken cancellationToken)
    {
        var support = await _repository.GetSupportAsync(cancellationToken);
        return support is null ? ServiceResult<SupportDto>.NotFound() : ServiceResult<SupportDto>.Ok(support);
    }

    public async Task<ServiceResult<ContentBlockDto>> GetContentAsync(string key, string? language, CancellationToken cancellationToken)
    {
        var block = await FindBlockAsync(key, language, cancellationToken);
        return block is null ? ServiceResult<ContentBlockDto>.NotFound() : ServiceResult<ContentBlockDto>.Ok(block);
    }

    private async Task<ContentBlockDto?> FindBlockAsync(string key, string? language, CancellationToken cancellationToken)
    {
        var wanted = Normalize(language);
        var block = await _repository.GetPublishedBlockAsync(key, wanted, cancellationToken);
        if (block is null && wanted != English)
        {
            block = await _repository.GetPublishedBlockAsync(key, English, cancellationToken);
        }

        return block;
    }

    /// <summary>"es-MX" and "ES" both mean "es"; anything unsupported is English.</summary>
    private static string Normalize(string? language)
    {
        var code = (language ?? English).Trim().ToLowerInvariant();
        var dash = code.IndexOf('-');
        if (dash > 0)
        {
            code = code[..dash];
        }

        return Languages.Contains(code) ? code : English;
    }
}
