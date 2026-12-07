using GerenciamentoMecanicaAtendimento.Infrastructure.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.HealthChecks
{
    public sealed class PostgreSqlHealthCheck(IConfiguration configuration, IntegrationMetrics? metrics = null) : IHealthCheck
    {
        private const string ConnectionStringName = "DefaultConnection";
        private const int ConnectionTimeoutSeconds = 2;
        private const string CheckSchemaSql = "SELECT 1 FROM public.customers, public.vehicles, public.customer_access_sync LIMIT 0";

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var connectionString = configuration.GetConnectionString(ConnectionStringName);

            if (string.IsNullOrWhiteSpace(connectionString))
                return HealthCheckResult.Unhealthy("PostgreSQL connection string is not configured.");

            try
            {
                var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString)
                {
                    Timeout = ConnectionTimeoutSeconds,
                    CommandTimeout = ConnectionTimeoutSeconds
                };

                await using var connection = new NpgsqlConnection(connectionStringBuilder.ConnectionString);
                await IntegrationMetrics.MeasureAsync(metrics, "postgresql", "connection.open", "readiness",
                    async () => { await connection.OpenAsync(cancellationToken); return true; }, cancellationToken);
                await using var command = new NpgsqlCommand(CheckSchemaSql, connection);
                await command.ExecuteNonQueryAsync(cancellationToken);

                return HealthCheckResult.Healthy();
            }
            catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                return HealthCheckResult.Unhealthy("PostgreSQL or the Atendimento schema is unavailable.");
            }
        }
    }
}
