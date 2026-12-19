using GerenciamentoMecanica.Observability;
using GerenciamentoMecanica.OpenApi;
using GerenciamentoMecanicaAtendimento.Application;
using GerenciamentoMecanicaAtendimento.Application.CustomerAccess;
using GerenciamentoMecanicaAtendimento.Application.Persistence;
using GerenciamentoMecanicaAtendimento.Infrastructure.Authentication;
using GerenciamentoMecanicaAtendimento.Infrastructure.Configuration;
using GerenciamentoMecanicaAtendimento.Infrastructure.Observability;
using GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.HealthChecks;
using GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.Repositories;
using GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.Transactions;
using GerenciamentoMecanicaAtendimento.Middleware;
using GerenciamentoMecanica.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using System.Data;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;
builder.AddServiceObservability("mecanica-atendimento");
await AwsRuntimeSecrets.ConfigureAsync(configuration);
var connectionString = configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
var issuer = configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("JWT issuer not configured.");
var audience = configuration["Jwt:Audience"] ?? throw new InvalidOperationException("JWT audience not configured.");
var key = configuration["Jwt:Key"];
if (key is null || key.Length < 32)
    throw new InvalidOperationException("JWT signing key must contain at least 32 characters.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Events = new JwtBearerEvents { OnTokenValidated = GatewayUserIdentity.ApplyAsync };
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = issuer,
        ValidAudience = audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ClockSkew = TimeSpan.Zero
    };
});
builder.Services.AddWorkloadAuthorization();
builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IntegrationMetrics>();
builder.Services.AddScoped<IDbConnection>(provider =>
{
    var connection = new NpgsqlConnection(connectionString);
    try
    {
        IntegrationMetrics.Measure(provider.GetRequiredService<IntegrationMetrics>(),
            "postgresql", "connection.open", "application", () => { connection.Open(); return true; });
        return connection;
    }
    catch
    {
        connection.Dispose();
        throw;
    }
});
builder.Services.AddScoped<DbTransactionContext>();
builder.Services.AddScoped<ITransactionManager, TransactionManager>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<IVehicleRepository, VehicleRepository>();
builder.Services.AddScoped<ICustomerAccessSyncRepository, CustomerAccessSyncRepository>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IVehicleService, VehicleService>();
builder.Services.AddScoped<ICustomerAccessSynchronizer>(provider =>
    LambdaCustomerAccessSynchronizer.Create(
        configuration,
        configuration["Runtime:Environment"] is not null,
        () => provider.GetRequiredService<IHttpContextAccessor>().HttpContext?.RequestAborted ?? default,
        provider.GetRequiredService<IntegrationMetrics>()));
builder.Services.AddHealthChecks().AddCheck<PostgreSqlHealthCheck>("postgresql", tags: ["ready"], timeout: TimeSpan.FromSeconds(2));

builder.Services.AddPublicOpenApi();

var app = builder.Build();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health/startup", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).DisableHttpMetrics();
app.Run();

public partial class Program { }
