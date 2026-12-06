using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using GerenciamentoMecanicaAtendimento.Infrastructure.Configuration;
using Npgsql;
using NSubstitute;

namespace GerenciamentoMecanicaAtendimento.Tests.Infrastructure;

public class AwsRuntimeSecretsTests
{
    [Test]
    public async Task ReadsApplicationCredentialsAndSigningKeyFromTheirOwnSecrets()
    {
        const string databaseId = "/mecanica/hom/database/atendimento";
        const string jwtId = "/mecanica/hom/base/jwt";
        const string signingKey = "local-test-signing-key-only-0000000000";
        var client = Substitute.For<IAmazonSecretsManager>();
        client.GetSecretValueAsync(Arg.Is<GetSecretValueRequest>(request => request.SecretId == databaseId),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetSecretValueResponse
            {
                SecretString = """{"engine":"postgres","host":"atendimento.example.test","port":5432,"dbname":"mecanica_atendimento","username":"mecanica_atendimento_app","password":"local-test;password"}"""
            }));
        client.GetSecretValueAsync(Arg.Is<GetSecretValueRequest>(request => request.SecretId == jwtId),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetSecretValueResponse { SecretString = $$"""{"key":"{{signingKey}}"}""" }));

        var settings = await AwsRuntimeSecrets.ReadAsync(client, databaseId, jwtId, CancellationToken.None);
        var connection = new NpgsqlConnectionStringBuilder(settings["ConnectionStrings:DefaultConnection"]);

        Assert.Multiple(() =>
        {
            Assert.That(connection.Host, Is.EqualTo("atendimento.example.test"));
            Assert.That(connection.Port, Is.EqualTo(5432));
            Assert.That(connection.Database, Is.EqualTo("mecanica_atendimento"));
            Assert.That(connection.Username, Is.EqualTo("mecanica_atendimento_app"));
            Assert.That(connection.Password, Is.EqualTo("local-test;password"));
            Assert.That(connection.SslMode, Is.EqualTo(SslMode.VerifyFull));
            Assert.That(connection.RootCertificate, Is.EqualTo(Path.Combine(AppContext.BaseDirectory, "certificates", "rds-ca.pem")));
            Assert.That(settings["Jwt:Key"], Is.EqualTo(signingKey));
        });
    }
}
