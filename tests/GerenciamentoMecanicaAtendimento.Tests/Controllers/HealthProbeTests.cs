using System.Net;

namespace GerenciamentoMecanicaAtendimento.Tests.Controllers;

public class HealthProbeTests
{
    [TestCase("/health/startup", HttpStatusCode.OK)]
    [TestCase("/health/live", HttpStatusCode.OK)]
    [TestCase("/health/ready", HttpStatusCode.ServiceUnavailable)]
    public async Task ProbesDistinguishProcessHealthFromDatabaseAvailability(string path, HttpStatusCode expected)
    {
        using var factory = new TestWebApplicationFactory("Host=127.0.0.1;Port=1;Database=atendimento_tests;Username=tests");
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }
}
