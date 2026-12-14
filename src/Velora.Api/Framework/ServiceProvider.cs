namespace Velora.Api.Framework;

/// <summary>Laravel-inspired modular ServiceProvider contract for DI registration and boot hooks.</summary>
public interface IVeloraServiceProvider
{
    void Register(IServiceCollection services, IConfiguration configuration);
    void Boot(IServiceProvider provider);
}

public static class ServiceProviderExtensions
{
    public static IServiceCollection AddVeloraProvider<TProvider>(
        this IServiceCollection services,
        IConfiguration configuration,
        List<IVeloraServiceProvider> registry)
        where TProvider : IVeloraServiceProvider, new()
    {
        var instance = new TProvider();
        instance.Register(services, configuration);
        registry.Add(instance);
        return services;
    }
}
