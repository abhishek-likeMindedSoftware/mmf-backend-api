using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Tests.Claims;

public class AgreementTextTests
{
    private const string GuardianConsent =
        "As a parent or guardian of {{preferred_name}}, I agree that they can claim a spot at {{institution}} for {{term}}, and that DHE can share their profile with the college.";

    private static readonly Claim Claim = new() { ClaimNumber = "MMF-2027-000123", Term = new Term { Name = "Fall 2027" } };

    [Fact]
    public void Merge_fills_the_student_college_and_term()
    {
        var student = new Student { FirstName = "Maya", LastName = "Santos" };

        AgreementText.Merge(GuardianConsent, Claim, student, "Quinsigamond Community College").Should().Be(
            "As a parent or guardian of Maya, I agree that they can claim a spot at Quinsigamond Community College for Fall 2027, and that DHE can share their profile with the college.");
    }

    [Fact]
    public void Merge_uses_the_preferred_name_when_there_is_one()
    {
        var student = new Student { FirstName = "Jordan", LastName = "Pierre", PreferredName = "Jo" };

        AgreementText.Merge("Hi {{preferred_name}}, claim {{claim_number}}.", Claim, student, "Salem State").Should().Be("Hi Jo, claim MMF-2027-000123.");
    }

    [Fact]
    public void Merge_leaves_a_field_it_does_not_know_as_written()
    {
        AgreementText.Merge("Due {{deadline}} at {{institution}}.", "Maya", "Salem State", "Fall 2027", "MMF-1").Should().Be("Due {{deadline}} at Salem State.");
    }
}
