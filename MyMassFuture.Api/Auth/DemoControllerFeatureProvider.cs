using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using MyMassFuture.Api.Controllers;

namespace MyMassFuture.Api.Auth;

/// <summary>
/// Leaves <see cref="DemoAuthController"/> out of the app unless demo sign-in is on (MASTER_PLAN.md section 5.2), and
/// <see cref="FakeInstitutionController"/> out unless the environment is Development or Demo: in Production their routes
/// do not exist at all. The services check the same settings again.
/// </summary>
public sealed class DemoControllerFeatureProvider : IApplicationFeatureProvider<ControllerFeature>
{
    private readonly bool _demoEnabled;
    private readonly bool _fakeInstitutionEnabled;

    public DemoControllerFeatureProvider(bool demoEnabled, bool fakeInstitutionEnabled = false)
    {
        _demoEnabled = demoEnabled;
        _fakeInstitutionEnabled = fakeInstitutionEnabled;
    }

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        if (!_demoEnabled)
        {
            feature.Controllers.Remove(typeof(DemoAuthController).GetTypeInfo());
        }

        if (!_fakeInstitutionEnabled)
        {
            feature.Controllers.Remove(typeof(FakeInstitutionController).GetTypeInfo());
        }
    }
}
