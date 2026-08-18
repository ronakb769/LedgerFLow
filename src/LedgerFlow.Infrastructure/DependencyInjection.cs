using LedgerFlow.Application.Common.Interfaces;
using LedgerFlow.Infrastructure.Identity;
using LedgerFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LedgerFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<LedgerFlowDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("LedgerFlowDb")));

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<LedgerFlowDbContext>());

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));

        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();

        services.AddMemoryCache();
        services.AddSingleton<IRotationGraceCache, InMemoryRotationGraceCache>();

        return services;
    }
}
