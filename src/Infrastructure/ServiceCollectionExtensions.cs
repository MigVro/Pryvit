using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Application;

namespace Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWordStore(this IServiceCollection services)
    {
        // The (services, options) overload reads the connection string when the context is first created, so test overrides apply.
        services.AddDbContext<PryvitDbContext>((provider, options) =>
            options.UseSqlServer(provider.GetRequiredService<IConfiguration>().GetConnectionString("Pryvit")));
        services.AddScoped<IWordRepository, WordRepository>();
        return services;
    }
}
