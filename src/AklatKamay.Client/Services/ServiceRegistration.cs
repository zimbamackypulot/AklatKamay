using AklatKamay.Shared.Text;
using Microsoft.AspNetCore.Components.Authorization;

namespace AklatKamay.Client.Services;

public sealed record ClientSettings(Uri ApiBase, string Web3FormsAccessKey);

public static class ServiceRegistration
{
    public static IServiceCollection AddClientServices(this IServiceCollection services, ClientSettings settings)
    {
        services.AddSingleton(settings);
        services.AddScoped(_ => new HttpClient { BaseAddress = settings.ApiBase, Timeout = TimeSpan.FromMinutes(3) });
        services.AddScoped<IAklatApi, AklatApi>();
        services.AddScoped<IAccountApi, AccountApi>();
        services.AddAuthorizationCore();
        services.AddCascadingAuthenticationState();
        services.AddScoped<AccountStateProvider>();
        services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AccountStateProvider>());
        services.AddScoped<IJobHubClient, JobHubClient>();
        services.AddScoped<IAdminHubClient, AdminHubClient>();
        services.AddScoped<IFeedbackSender, FeedbackSender>();
        services.AddScoped<IBrowser, Browser>();
        services.AddSingleton<ICitationService, CitationService>();
        return services;
    }
}
