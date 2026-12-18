using MyMassFuture.Application.Services.Students;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Tests.Users;

public class StudentAccountNameTests
{
    [Fact]
    public void Apply_copies_the_legal_names_and_shows_the_preferred_name()
    {
        var user = new AppUser { FirstName = "Jordan", LastName = "Peirre", DisplayName = "Jordan Peirre" };
        var student = new Student { FirstName = "Jordan", LastName = "Pierre", PreferredName = "Jo" };

        StudentAccountName.Apply(student, user);

        user.FirstName.Should().Be("Jordan");
        user.LastName.Should().Be("Pierre");
        user.DisplayName.Should().Be("Jo Pierre");
    }

    [Fact]
    public void Apply_uses_the_first_name_when_there_is_no_preferred_name_and_ignores_a_student_with_no_account()
    {
        var user = new AppUser { FirstName = "Lin", LastName = "Chen", DisplayName = "Lin Chen" };

        StudentAccountName.Apply(new Student { FirstName = "Lin", LastName = "Chen-Wu", PreferredName = " " }, user);
        user.DisplayName.Should().Be("Lin Chen-Wu");

        var act = () => StudentAccountName.Apply(new Student { FirstName = "A", LastName = "B" }, null);
        act.Should().NotThrow();
    }
}
