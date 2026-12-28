using GerenciamentoMecanicaAtendimento.Application;
using GerenciamentoMecanicaAtendimento.Application.CustomerAccess;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace GerenciamentoMecanicaAtendimento.Tests.Controllers;

public sealed class TestWebApplicationFactory(string? connection = null) : WebApplicationFactory<Program>
{
    internal const string JwtKey = "attendance-tests-only-key-with-at-least-32-characters";
    internal const string JwtIssuer = "attendance-tests";
    internal const string JwtAudience = "attendance-tests";

    internal ICustomerService CustomerServiceMock { get; } = Substitute.For<ICustomerService>();
    internal IVehicleService VehicleServiceMock { get; } = Substitute.For<IVehicleService>();
    internal ICustomerAccessSynchronizer Synchronizer { get; } = Substitute.For<ICustomerAccessSynchronizer>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
            builder.ConfigureServices(services => services.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter, GerenciamentoMecanica.GatewayTesting.GatewayTestListener>());
        builder.UseSetting("ConnectionStrings:DefaultConnection",
            connection ?? "Host=localhost;Database=atendimento_tests;Username=tests");
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Jwt:Issuer", JwtIssuer);
        builder.UseSetting("Jwt:Audience", JwtAudience);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ICustomerAccessSynchronizer>();
            services.AddSingleton(Synchronizer);
            if (connection is null)
            {
                services.RemoveAll<ICustomerService>();
                services.RemoveAll<IVehicleService>();
                services.AddSingleton(CustomerServiceMock);
                services.AddSingleton(VehicleServiceMock);
            }
        });
    }
}
