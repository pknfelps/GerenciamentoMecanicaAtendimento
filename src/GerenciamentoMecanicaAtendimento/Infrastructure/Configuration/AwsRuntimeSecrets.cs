using Amazon;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Npgsql;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GerenciamentoMecanicaAtendimento.Infrastructure.Configuration;

internal static class AwsRuntimeSecrets
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static Task ConfigureAsync(ConfigurationManager configuration) =>
        ConfigureAsync(configuration, region => new AmazonSecretsManagerClient(region));

    internal static async Task ConfigureAsync(ConfigurationManager configuration,
        Func<RegionEndpoint, IAmazonSecretsManager> createClient)
    {
        var databaseSecretId = configuration["Runtime:DatabaseSecretId"];
        var jwtSecretId = configuration["Runtime:JwtSecretId"];
        if (databaseSecretId is null && jwtSecretId is null)
            return;

        if (string.IsNullOrWhiteSpace(databaseSecretId) || string.IsNullOrWhiteSpace(jwtSecretId))
            throw new InvalidOperationException("Configure both runtime secret IDs.");

        var regionName = configuration["AWS_REGION"] ?? "us-east-1";
        using var client = createClient(RegionEndpoint.GetBySystemName(regionName));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        var values = await ReadAsync(client, databaseSecretId, jwtSecretId, timeout.Token);
        configuration.AddInMemoryCollection(values);
    }

    private static async Task<Dictionary<string, string?>> ReadAsync(
        IAmazonSecretsManager client, string databaseSecretId, string jwtSecretId, CancellationToken cancellationToken)
    {
        var databaseTask = ReadSecretAsync<DatabaseSecret>(client, databaseSecretId, cancellationToken);
        var jwtTask = ReadSecretAsync<JwtSecret>(client, jwtSecretId, cancellationToken);
        await Task.WhenAll(databaseTask, jwtTask);
        var database = await databaseTask;
        var jwt = await jwtTask;

        if (string.IsNullOrWhiteSpace(database.Host) || database.Port is < 1 or > 65535
            || string.IsNullOrWhiteSpace(database.Database) || string.IsNullOrWhiteSpace(database.Username)
            || string.IsNullOrWhiteSpace(database.Password))
            throw new InvalidOperationException("The PostgreSQL runtime secret is incomplete.");

        if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
            throw new InvalidOperationException("The JWT runtime secret does not contain a valid signing key.");

        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = database.Host,
            Port = database.Port,
            Database = database.Database,
            Username = database.Username,
            Password = database.Password,
            SslMode = SslMode.VerifyFull,
            RootCertificate = Path.Combine(AppContext.BaseDirectory, "certificates", "rds-ca.pem")
        };

        return new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection.ConnectionString,
            ["Jwt:Key"] = jwt.Key
        };
    }

    private static async Task<T> ReadSecretAsync<T>(
        IAmazonSecretsManager client, string secretId, CancellationToken cancellationToken) where T : class
    {
        var response = await client.GetSecretValueAsync(new GetSecretValueRequest { SecretId = secretId }, cancellationToken);

        try
        {
            if (response.SecretString is { Length: > 0 } payload
                && JsonSerializer.Deserialize<T>(payload, JsonOptions) is { } secret)
                return secret;
        }
        catch (JsonException)
        {
            // Mensagens do deserializador podem incluir conteúdo do secret.
        }

        throw new InvalidOperationException($"Invalid JSON in the {typeof(T).Name} runtime secret.");
    }

    private sealed record DatabaseSecret(
        string? Host, int Port, [property: JsonPropertyName("dbname")] string? Database, string? Username, string? Password);

    private sealed record JwtSecret(string? Key);
}
