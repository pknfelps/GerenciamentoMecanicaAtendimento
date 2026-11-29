using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace GerenciamentoMecanicaAtendimento.Infrastructure.Authentication;

internal static class WorkloadAuthorization
{
    internal const string Audience = "mecanica:atendimento";
    private const string WorkloadScheme = WorkloadAuthenticationHandler.SchemeName;
    internal const string CustomerLookup = "CustomerLookup";
    internal const string VehicleLookup = "VehicleLookup";
    internal const string BatchVehicleLookup = "BatchVehicleLookup";
    private const string Orders = "system:serviceaccount:os:os";
    private const string Compositor = "system:serviceaccount:compositor:compositor";
    private const string Payment = "system:serviceaccount:pagamento:pagamento";

    internal static void AddWorkloadAuthorization(this IServiceCollection services)
    {
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, WorkloadAuthenticationHandler>(WorkloadScheme, _ => { });
        services.AddSingleton<TokenReviewer>();
        services.AddHttpClient(TokenReviewer.ClientName, client =>
        {
            client.BaseAddress = new Uri("https://kubernetes.default.svc/");
            client.Timeout = TimeSpan.FromSeconds(2);
            client.MaxResponseContentBufferSize = 64 * 1024;
        }).RedactLoggedHeaders(_ => true)
            .ConfigurePrimaryHttpMessageHandler(provider => TokenReviewer.CreateHandler(provider.GetRequiredService<IConfiguration>()));

        services.AddAuthorization(options =>
        {
            AddLookupPolicy(options, CustomerLookup, isVehicle: false);
            AddLookupPolicy(options, VehicleLookup, isVehicle: true);
            AddWorkloadPolicy(options, BatchVehicleLookup, Compositor);
        });
    }

    private static void AddWorkloadPolicy(AuthorizationOptions options, string name, params string[] callers) =>
        options.AddPolicy(name, policy => policy
            .AddAuthenticationSchemes(WorkloadScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.User.Identities.Any(identity =>
                identity.AuthenticationType == WorkloadScheme && identity.Name is { } account &&
                callers.Contains(account, StringComparer.Ordinal))));

    private static void AddLookupPolicy(AuthorizationOptions options, string name, bool isVehicle) =>
        options.AddPolicy(name, policy => policy
            .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, WorkloadScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.User.Identities.Any(identity =>
                identity.AuthenticationType != WorkloadScheme && identity.HasClaim(identity.RoleClaimType, "Mechanic") ||
                identity.AuthenticationType == WorkloadScheme && context.Resource is HttpContext http &&
                CanLookup(identity.Name, http.Request.Query, isVehicle))));

    private static bool CanLookup(string? account, IQueryCollection query, bool isVehicle)
    {
        if (query.Count != 1 || account != Orders && account != Compositor && (isVehicle || account != Payment))
            return false;

        if (query.TryGetValue("id", out var ids))
            return ids.Count == 1 && Guid.TryParse(ids[0], out var id) && id != Guid.Empty;

        return isVehicle && account == Compositor && query.TryGetValue("licensePlate", out var plates) &&
            plates.Count == 1 && !string.IsNullOrWhiteSpace(plates[0]);
    }
}
