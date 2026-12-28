using GerenciamentoMecanica.GatewayTesting;
using GerenciamentoMecanicaAtendimento.Infrastructure.Authentication;
using GerenciamentoMecanicaAtendimento.Application;
using GerenciamentoMecanicaAtendimento.Application.Results.Vehicle;
using GerenciamentoMecanicaAtendimento.Controllers;
using GerenciamentoMecanica.Authentication;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GerenciamentoMecanicaAtendimento.Tests;

public sealed class WorkloadAuthorizationTests
{
    [TestCase("GET", "/Customers?id=e10dd962-329c-4cbd-84a0-bff38a5ec894", "os", HttpStatusCode.OK)]
    [TestCase("GET", "/Customers?id=e10dd962-329c-4cbd-84a0-bff38a5ec894", "pagamento", HttpStatusCode.OK)]
    [TestCase("GET", "/Customers", "compositor", HttpStatusCode.Forbidden)]
    [TestCase("GET", "/Vehicles?licensePlate=ABC1D23", "compositor", HttpStatusCode.OK)]
    [TestCase("GET", "/Vehicles?licensePlate=ABC1D23", "os", HttpStatusCode.Forbidden)]
    [TestCase("GET", "/Vehicles?id=e10dd962-329c-4cbd-84a0-bff38a5ec894", "pagamento", HttpStatusCode.Forbidden)]
    [TestCase("POST", "/Customers", "compositor", HttpStatusCode.Unauthorized)]
    [TestCase("POST", "/internal/vehicles/lookup", "compositor", HttpStatusCode.OK)]
    [TestCase("POST", "/internal/vehicles/lookup", "os", HttpStatusCode.Forbidden)]
    public async Task EvaluatesVerifiedServiceAccountPerOperation(string method, string path, string caller, HttpStatusCode expected)
    {
        // The subject is only used to identify the token type. It is not the verified caller.
        var (status, _) = await RequestAsync(method, path, CreateToken("unverified"), caller);
        Assert.That(status, Is.EqualTo(expected));
    }

    [TestCase("expired", HttpStatusCode.Unauthorized)]
    [TestCase("wrong-audience", HttpStatusCode.Unauthorized)]
    [TestCase("missing-audience", HttpStatusCode.Unauthorized)]
    [TestCase("unauthorized-namespace", HttpStatusCode.Forbidden)]
    [TestCase("unavailable", HttpStatusCode.ServiceUnavailable)]
    [TestCase("invalid-response", HttpStatusCode.ServiceUnavailable)]
    public async Task FailsClosedWhenReviewDoesNotProvePermission(string scenario, HttpStatusCode expected)
    {
        var expiresAt = scenario == "expired" ? DateTimeOffset.UtcNow.AddMinutes(-1) : DateTimeOffset.UtcNow.AddMinutes(5);
        var (status, reviewCount) = await RequestAsync("GET", "/Customers?id=e10dd962-329c-4cbd-84a0-bff38a5ec894",
            CreateToken("os", expiresAt), "os", scenario);
        Assert.That(status, Is.EqualTo(expected));
        Assert.That(reviewCount, Is.EqualTo(1));
    }

    [TestCase(null)]
    [TestCase("invalid-bearer")]
    public async Task RejectsMissingOrMalformedTokenBeforeReview(string? token)
    {
        var (status, reviewCount) = await RequestAsync("GET", "/Customers?id=e10dd962-329c-4cbd-84a0-bff38a5ec894", token, "os");
        Assert.That(status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(reviewCount, Is.Zero);
    }

    [Test]
    public async Task MechanicKeepsExistingCustomerListingWithoutSendingItsJwtToKubernetes()
    {
        var jwt = new JwtSecurityToken(claims: [new Claim(ClaimTypes.Role, "Mechanic")],
            expires: DateTime.UtcNow.AddHours(1), signingCredentials: new SigningCredentials(UserKey, "HS256"));
        var token = new JwtSecurityTokenHandler().WriteToken(jwt);
        var (status, reviewCount) = await RequestAsync("GET", "/Customers", token, "os", gatewayUser: true);
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(reviewCount, Is.Zero);
    }

    private static readonly SymmetricSecurityKey UserKey = new(Encoding.UTF8.GetBytes(
        "local-test-key-for-user-jwts-atendimento-only"));

    private static async Task<(HttpStatusCode Status, int Reviews)> RequestAsync(
        string method, string path, string? token, string caller, string scenario = "valid", bool gatewayUser = false)
    {
        var reviewerTokenFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(reviewerTokenFile, "test-reviewer-token");
            var review = new ReviewEndpoint(token, caller, scenario);
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Configuration["WorkloadIdentity:ReviewerTokenFile"] = reviewerTokenFile;
            builder.Services.AddWorkloadAuthorization();
            builder.Services.AddHttpClient(TokenReviewer.ClientName).ConfigurePrimaryHttpMessageHandler(() => review);
            builder.Services.AddGatewayUserIdentity();
            builder.Services.AddControllers().AddApplicationPart(typeof(CustomersController).Assembly);
            builder.Services.AddSingleton(Substitute.For<ICustomerService>());
            var vehicles = Substitute.For<IVehicleService>();
            vehicles.LookupPlatesAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
                .Returns(new VehicleLookupResult([], []));
            builder.Services.AddSingleton(vehicles);
            await using var app = builder.Build();
            app.UseGatewayTestListener();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            using var client = app.GetTestClient();
            if (!gatewayUser)
            {
                client.BaseAddress = new Uri("https://localhost:8443");
                client.SetGatewayUser("Mechanic", Guid.Parse("d6221a66-8114-4d0b-b088-397b8d0d5393"));
            }
            if (gatewayUser) client.SetGatewayUser("Mechanic", Guid.Parse("d6221a66-8114-4d0b-b088-397b8d0d5393"));
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (token is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (path == "/internal/vehicles/lookup")
                request.Content = JsonContent.Create(new { vehicle_ids = Array.Empty<Guid>() });
            using var response = await client.SendAsync(request);
            return (response.StatusCode, review.Requests);
        }
        finally
        {
            File.Delete(reviewerTokenFile);
        }
    }

    internal static string CreateToken(string caller, DateTimeOffset? expiresAt = null)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = $"system:serviceaccount:{caller}:{caller}",
            exp = (expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(5)).ToUnixTimeSeconds()
        });
        return $"eyJhbGciOiJSUzI1NiJ9.{WebEncoders.Base64UrlEncode(payload)}.test-signature";
    }

    internal sealed class ReviewEndpoint(string? token, string caller, string scenario) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var root = body.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
                Assert.That(request.RequestUri!.AbsoluteUri,
                    Is.EqualTo("https://kubernetes.default.svc/apis/authentication.k8s.io/v1/tokenreviews"));
                Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer test-reviewer-token"));
                Assert.That(root.GetProperty("apiVersion").GetString(), Is.EqualTo("authentication.k8s.io/v1"));
                Assert.That(root.GetProperty("kind").GetString(), Is.EqualTo("TokenReview"));
                Assert.That(root.GetProperty("spec").GetProperty("audiences")[0].GetString(), Is.EqualTo("mecanica:atendimento"));
                Assert.That(root.GetProperty("spec").GetProperty("token").GetString(), Is.EqualTo(token));
            });
            if (scenario == "unavailable")
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            if (scenario == "invalid-response")
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("invalid-json") };

            var audiences = scenario switch
            {
                "missing-audience" => null,
                "wrong-audience" => new[] { "mecanica:other" },
                _ => new[] { "mecanica:atendimento" }
            };
            var accountNamespace = scenario == "unauthorized-namespace" ? "other" : caller;
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new
                {
                    status = new
                    {
                        authenticated = scenario != "expired",
                        audiences,
                        user = new { username = $"system:serviceaccount:{accountNamespace}:{caller}" }
                    }
                })
            };
        }
    }
}
