using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using GerenciamentoMecanicaAtendimento.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NSubstitute;

namespace GerenciamentoMecanicaAtendimento.Tests.Infrastructure;

public class AwsRuntimeSecretsTests
{
    private const string DatabaseId = "/mecanica/hom/database/atendimento";
    private const string JwtId = "/mecanica/hom/base/jwt";
    private const string SigningKey = "local-test-signing-key-only-0000000000";
    private const string DatabasePayload = """
        {"engine":"postgres","host":"atendimento.example.test","port":5432,"dbname":"mecanica_atendimento","username":"mecanica_atendimento_app","password":"local-test;password"}
        """;
    private static readonly string JwtPayload = $$"""{"key":"{{SigningKey}}"}""";

    [Test]
    public async Task ConfiguresApplicationCredentialsAndSigningKeyFromTheirOwnSecrets()
    {
        using var configuration = CreateConfiguration();
        var client = CreateSecrets(DatabasePayload, JwtPayload);

        await AwsRuntimeSecrets.ConfigureAsync(configuration, region =>
        {
            Assert.That(region.SystemName, Is.EqualTo("us-east-1"));
            return client;
        });
        var connection = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));

        Assert.Multiple(() =>
        {
            Assert.That(connection.Host, Is.EqualTo("atendimento.example.test"));
            Assert.That(connection.Port, Is.EqualTo(5432));
            Assert.That(connection.Database, Is.EqualTo("mecanica_atendimento"));
            Assert.That(connection.Username, Is.EqualTo("mecanica_atendimento_app"));
            Assert.That(connection.Password, Is.EqualTo("local-test;password"));
            Assert.That(connection.SslMode, Is.EqualTo(SslMode.VerifyFull));
            Assert.That(connection.RootCertificate, Is.EqualTo(Path.Combine(AppContext.BaseDirectory, "certificates", "rds-ca.pem")));
            Assert.That(configuration["Jwt:Key"], Is.EqualTo(SigningKey));
        });
    }

    [TestCase("Runtime:DatabaseSecretId")]
    [TestCase("Runtime:JwtSecretId")]
    public void RejectsIncompleteAwsConfigurationBeforeCreatingAClient(string missing)
    {
        using var configuration = CreateConfiguration();
        configuration[missing] = null;

        Assert.ThrowsAsync<InvalidOperationException>(() => AwsRuntimeSecrets.ConfigureAsync(configuration,
            _ => throw new AssertionException("The AWS client must not be created.")));
    }

    [TestCase("""{"port":"fake-private-value"}""")]
    [TestCase("""{"host":"atendimento.example.test","port":0}""")]
    [TestCase("""{"host":"atendimento.example.test","port":5432,"dbname":"mecanica_atendimento","username":"test"}""")]
    public void RejectsInvalidDatabasePayloadsWithoutExposingOrApplyingThem(string payload)
    {
        using var configuration = CreateConfiguration();
        var client = CreateSecrets(payload, JwtPayload);

        var error = Assert.ThrowsAsync<InvalidOperationException>(() =>
            AwsRuntimeSecrets.ConfigureAsync(configuration, _ => client));

        Assert.That(error!.ToString(), Does.Not.Contain("fake-private-value"));
        Assert.That(configuration.GetConnectionString("DefaultConnection"), Is.Null);
        Assert.That(configuration["Jwt:Key"], Is.Null);
    }

    [TestCase("{}")]
    [TestCase("""{"key":"local-short-key"}""")]
    public void RejectsMissingOrShortSigningKeysWithoutApplyingTheDatabaseSettings(string payload)
    {
        using var configuration = CreateConfiguration();
        var client = CreateSecrets(DatabasePayload, payload);

        var error = Assert.ThrowsAsync<InvalidOperationException>(() =>
            AwsRuntimeSecrets.ConfigureAsync(configuration, _ => client));

        Assert.That(error!.Message, Does.Contain("signing key"));
        Assert.That(configuration.GetConnectionString("DefaultConnection"), Is.Null);
    }

    private static ConfigurationManager CreateConfiguration() => new()
    {
        ["Runtime:DatabaseSecretId"] = DatabaseId,
        ["Runtime:JwtSecretId"] = JwtId
    };

    private static IAmazonSecretsManager CreateSecrets(string database, string jwt)
    {
        var client = Substitute.For<IAmazonSecretsManager>();
        client.GetSecretValueAsync(Arg.Any<GetSecretValueRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new GetSecretValueResponse
            {
                SecretString = call.Arg<GetSecretValueRequest>().SecretId switch
                {
                    DatabaseId => database,
                    JwtId => jwt,
                    var id => throw new AssertionException($"Unexpected secret ID: {id}")
                }
            }));
        return client;
    }
}
