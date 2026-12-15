using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using MyMassFuture.Api.Controllers;

namespace MyMassFuture.Api.Auth;

/// <summary>
/// Leaves <see cref="DemoAuthController"/> out of the app unless demo sign-in is on (MASTER_PLAN.md section 5.2):
/// in Production its routes do not exist at all. The service checks the same setting again.
/// </summary>
public sealed class DemoControllerFeatureProvider : IApplicationFeatureProvider<ControllerFeature>
{
    private readonly bool _demoEnabled;

    public DemoControllerFeatureProvider(bool demoEnabled)
    {
        _demoEnabled = demoEnabled;
    }

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        if (!_demoEnabled)
        {
            feature.Controllers.Remove(typeof(DemoAuthController).GetTypeInfo());
        }
    }
}
