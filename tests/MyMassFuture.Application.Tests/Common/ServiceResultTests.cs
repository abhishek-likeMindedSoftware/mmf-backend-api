using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Application.Tests.Common;

public class ServiceResultTests
{
    [Fact]
    public void Ok_carries_data_and_succeeds()
    {
        var result = ServiceResult<int>.Ok(42);

        result.Success.Should().BeTrue();
        result.Kind.Should().Be(ServiceResultKind.Ok);
        result.Data.Should().Be(42);
        result.ErrorCode.Should().BeNull();
    }

    [Fact]
    public void Invalid_carries_the_error_code()
    {
        var result = ServiceResult<int>.Invalid("CLAIM_WINDOW_CLOSED", "The claim window is closed.");

        result.Success.Should().BeFalse();
        result.Kind.Should().Be(ServiceResultKind.Invalid);
        result.ErrorCode.Should().Be("CLAIM_WINDOW_CLOSED");
        result.Data.Should().Be(default);
    }

    [Fact]
    public void ValidationFailed_carries_field_errors()
    {
        var errors = new Dictionary<string, string[]> { ["email"] = ["Enter an email address."] };

        var result = ServiceResult.ValidationFailed(errors);

        result.Kind.Should().Be(ServiceResultKind.Invalid);
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKey("email");
    }

    [Fact]
    public void NotFound_defaults_to_NOT_FOUND()
    {
        var result = ServiceResult<string>.NotFound();

        result.Kind.Should().Be(ServiceResultKind.NotFound);
        result.ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public void Forbidden_and_Conflict_set_their_kinds()
    {
        ServiceResult.Forbidden().Kind.Should().Be(ServiceResultKind.Forbidden);
        ServiceResult.Conflict("CLAIM_ACTIVE_EXISTS", "You already have a claimed spot.").Kind.Should().Be(ServiceResultKind.Conflict);
    }
}
