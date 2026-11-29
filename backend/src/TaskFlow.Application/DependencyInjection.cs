using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Ai;
using TaskFlow.Application.Auth;
using TaskFlow.Application.Tasks;

namespace TaskFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<IAiService, AiService>();
        return services;
    }
}
