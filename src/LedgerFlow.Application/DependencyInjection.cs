using LedgerFlow.Application.Identity.Login;
using LedgerFlow.Application.Identity.Logout;
using LedgerFlow.Application.Identity.Refresh;
using Microsoft.Extensions.DependencyInjection;

namespace LedgerFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<LoginCommandHandler>();
        services.AddScoped<RefreshTokenCommandHandler>();
        services.AddScoped<LogoutCommandHandler>();

        return services;
    }
}
