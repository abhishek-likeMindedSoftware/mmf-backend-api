using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Public;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The signed-out pages and page text: language fallback, only Published blocks, the landing payload.</summary>
public sealed class PublicServiceTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private async Task<T> Service<T>(Func<PublicService, Task<T>> act)
    {
        await using var context = _host.Db.NewContext();
        return await act(new PublicService(new PublicRepository(context)));
    }

    [Fact]
    public async Task A_block_comes_back_in_the_language_asked_for()
    {
        await _host.SeedAsync();

        var spanish = await Service(s => s.GetContentAsync("help_faq", "es-MX", default));

        spanish.Success.Should().BeTrue(spanish.Message);
        spanish.Data!.Language.Should().Be("es");
        spanish.Data.Key.Should().Be("help_faq");
    }

    [Fact]
    public async Task A_block_with_no_translation_falls_back_to_English()
    {
        await _host.SeedAsync();

        var result = await Service(s => s.GetContentAsync("claim_next_steps", "es", default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Language.Should().Be("en");
    }

    [Fact]
    public async Task An_unknown_key_is_404_and_an_unsupported_language_is_English()
    {
        await _host.SeedAsync();

        (await Service(s => s.GetContentAsync("no_such_block", "en", default))).Success.Should().BeFalse();
        var french = await Service(s => s.GetContentAsync("help_faq", "fr", default));
        french.Data!.Language.Should().Be("en");
    }

    [Fact]
    public async Task A_published_translation_in_any_portal_language_is_served_and_the_rest_fall_back_to_English()
    {
        await _host.SeedAsync();
        await using (var context = _host.Db.NewContext())
        {
            context.ContentBlocks.Add(new ContentBlock
            {
                Key = "help_faq", Page = "help", Language = "zh", Title = "常见问题", BodyMarkdown = "### 问题\n\n回答", Status = PublishStatus.Published,
            });
            await context.SaveChangesAsync();
        }

        (await Service(s => s.GetContentAsync("help_faq", "zh", default))).Data!.Language.Should().Be("zh");
        (await Service(s => s.GetContentAsync("help_faq", "zh-CN", default))).Data!.Language.Should().Be("zh");
        (await Service(s => s.GetContentAsync("help_faq", "ru", default))).Data!.Language.Should().Be("en");
    }

    [Fact]
    public async Task A_block_that_is_not_published_is_never_served()
    {
        await _host.SeedAsync();
        await using (var context = _host.Db.NewContext())
        {
            await context.ContentBlocks.Where(b => b.Key == "welcome_intro").ExecuteUpdateAsync(u => u.SetProperty(b => b.Status, PublishStatus.Draft));
        }

        var result = await Service(s => s.GetContentAsync("welcome_intro", "en", default));

        result.Success.Should().BeFalse();
    }

    [Fact]
    public async Task The_landing_page_has_the_term_the_common_questions_and_the_colleges_by_segment()
    {
        await _host.SeedAsync();

        var result = await Service(s => s.GetLandingAsync("en", default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Term.Code.Should().Be("FA2027");
        result.Data.Faq.Key.Should().Be("landing_faq");
        result.Data.Segments.Should().NotBeEmpty();
        result.Data.Segments.SelectMany(g => g.Institutions).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Support_contacts_come_from_the_program_settings()
    {
        await _host.SeedAsync();

        var result = await Service(s => s.GetSupportAsync(default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.SupportEmail.Should().NotBeNullOrWhiteSpace();
    }
}
