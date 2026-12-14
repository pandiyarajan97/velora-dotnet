using Velora.Api.App.Policies;
using Velora.Api.Framework;

namespace Velora.Api.App.Providers;

public sealed class AppServiceProvider : IVeloraServiceProvider
{
    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        // Application-level service bindings can be added here.
    }

    public void Boot(IServiceProvider provider)
    {
        var gate = provider.GetRequiredService<Gate>();
        PostPolicy.Register(gate);
    }
}
