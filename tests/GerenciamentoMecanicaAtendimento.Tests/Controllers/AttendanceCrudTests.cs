using GerenciamentoMecanicaAtendimento.Application.CustomerAccess;
using GerenciamentoMecanicaAtendimento.Contracts.Requests.Customer;
using GerenciamentoMecanicaAtendimento.Contracts.Requests.Vehicle;
using GerenciamentoMecanicaAtendimento.Contracts.Responses.Customer;
using GerenciamentoMecanicaAtendimento.Contracts.Responses.Vehicle;
using GerenciamentoMecanicaAtendimento.Infrastructure.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using Npgsql;
using NSubstitute;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Testcontainers.PostgreSql;

namespace GerenciamentoMecanicaAtendimento.Tests.Controllers;

[NonParallelizable]
public class AttendanceCrudTests : BaseControllerTests
{
    private PostgreSqlContainer? postgres;
    private string initializerConnectionString = null!;
    private string connectionString = null!;

    [OneTimeSetUp]
    public async Task InitializeAttendanceDatabase()
    {
        var externalConnection = Environment.GetEnvironmentVariable("ATTENDANCE_TEST_DB_CONNECTION");
        if (string.IsNullOrWhiteSpace(externalConnection))
        {
            postgres = new PostgreSqlBuilder("postgres:16.15").WithDatabase("atendimento_tests").Build();
            await postgres.StartAsync();
            initializerConnectionString = postgres.GetConnectionString();
        }
        else
        {
            initializerConnectionString = externalConnection;
        }

        await using var connection = new NpgsqlConnection(initializerConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public';", connection, transaction);
        Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(0L),
            "Os testes precisam de um database PostgreSQL descartável e vazio.");
        command.CommandText = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Init.sql"));
        await command.ExecuteNonQueryAsync();

        var applicationConnection = Environment.GetEnvironmentVariable("ATTENDANCE_TEST_APP_DB_CONNECTION");
        if (postgres is not null)
        {
            command.CommandText = "CREATE ROLE mecanica_atendimento_app NOLOGIN;";
            await command.ExecuteNonQueryAsync();
            applicationConnection = new NpgsqlConnectionStringBuilder(initializerConnectionString)
            {
                Options = "-c role=mecanica_atendimento_app"
            }.ConnectionString;
        }

        connectionString = initializerConnectionString;
        if (!string.IsNullOrWhiteSpace(applicationConnection))
        {
            command.CommandText = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "GrantApplicationAccess.sql"));
            await command.ExecuteNonQueryAsync();
            connectionString = applicationConnection;
        }

        await transaction.CommitAsync();
    }

    [OneTimeTearDown]
    public async Task DisposeAttendanceDatabase()
    {
        if (postgres is not null)
            await postgres.DisposeAsync();
    }

    protected override TestWebApplicationFactory CreateFactory() => new(connectionString);

    [Test]
    public async Task ReadinessSucceedsWithTheInitializedSchemaAndApplicationRole()
    {
        using var client = TestWebAppFactory.CreateClient();
        using var response = await client.GetAsync("/health/ready");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    protected override void MockService() =>
        TestWebAppFactory.Synchronizer.SynchronizeAsync(Arg.Any<CustomerAccessCommand>())
            .Returns(CustomerAccessSyncOutcome.Applied);

    [Test]
    public async Task InternalLookupsReturnFullRecordsAndSeparateMissingVehicleIds()
    {
        const string vehicleIdText = "60ec3776-ac80-47b4-a3a3-dd21e3e15361";
        const string customerIdText = "445b6ba5-523b-426f-9aaa-164754c203ca";
        var knownVehicle = Guid.Parse(vehicleIdText);
        var missing = Guid.NewGuid();
        var reviewerFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(reviewerFile, "test-reviewer-token");
            var token = WorkloadAuthorizationTests.CreateToken("compositor");
            using var configured = TestWebAppFactory.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("WorkloadIdentity:ReviewerTokenFile", reviewerFile);
                builder.ConfigureServices(services => services.AddHttpClient(TokenReviewer.ClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => new WorkloadAuthorizationTests.ReviewEndpoint(token, "compositor", "valid")));
            });
            using var compositor = configured.CreateClient();
            compositor.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var vehicle = (await compositor.GetFromJsonAsync<VehicleResponse[]>($"/Vehicles?id={knownVehicle:D}"))!.Single();
            Assert.Multiple(() =>
            {
                Assert.That(vehicle.Id, Is.EqualTo(knownVehicle));
                Assert.That(vehicle.CustomerDocument, Is.EqualTo("662.119.730-63"));
                Assert.That(vehicle.Brand, Is.EqualTo("Honda"));
                Assert.That(vehicle.Model, Is.EqualTo("Civic"));
                Assert.That(vehicle.Year, Is.EqualTo(2025));
                Assert.That(vehicle.LicensePlate, Is.EqualTo("CVC2025"));
            });

            var customer = (await compositor.GetFromJsonAsync<CustomerResponse[]>($"/Customers?id={customerIdText}"))!.Single();
            Assert.That(customer.Id, Is.EqualTo(Guid.Parse(customerIdText)));
            Assert.That(customer.Status, Is.EqualTo("Active"));
            Assert.That(customer.Phone, Is.Not.Empty);
            Assert.That(customer.Email, Is.Not.Empty);
            var byPlate = (await compositor.GetFromJsonAsync<VehicleResponse[]>("/Vehicles?licensePlate=cvc2025"))!.Single();
            Assert.That(byPlate.Id, Is.EqualTo(knownVehicle));
            Assert.That(await compositor.GetFromJsonAsync<CustomerResponse[]>($"/Customers?id={missing:D}"), Is.Empty);
            Assert.That(await compositor.GetFromJsonAsync<VehicleResponse[]>($"/Vehicles?id={missing:D}"), Is.Empty);
            Assert.That(await compositor.GetFromJsonAsync<VehicleResponse[]>("/Vehicles?licensePlate=ZZZ9Z99"), Is.Empty);

            using var secondRegistration = await TestClient.PostAsJsonAsync("/Vehicles",
                new CreateVehicleRequest(customer.Document, "Fiat", "Uno", 2023, "LKP1B23"));
            Assert.That(secondRegistration.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            var secondVehicle = (await compositor.GetFromJsonAsync<VehicleResponse[]>("/Vehicles?licensePlate=LKP1B23"))!.Single();
            var otherMissing = Guid.NewGuid();

            using var lookup = await compositor.PostAsJsonAsync("/internal/vehicles/lookup",
                new { vehicle_ids = new[] { missing, secondVehicle.Id, knownVehicle, secondVehicle.Id, otherMissing, missing } });
            Assert.That(lookup.StatusCode, Is.EqualTo(HttpStatusCode.OK), await lookup.Content.ReadAsStringAsync());
            var result = await lookup.Content.ReadFromJsonAsync<JsonElement>();
            var plates = result.GetProperty("vehicles").EnumerateArray().ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(plates.Select(plate => (plate.GetProperty("id").GetGuid(), plate.GetProperty("license_plate").GetString())),
                    Is.EquivalentTo(new[] { (knownVehicle, "CVC2025"), (secondVehicle.Id, "LKP1B23") }));
                Assert.That(plates.Select(plate => plate.EnumerateObject().Count()), Is.All.EqualTo(2));
                Assert.That(result.GetProperty("missing_vehicle_ids").EnumerateArray().Select(value => value.GetGuid()),
                    Is.EquivalentTo(new[] { missing, otherMissing }));
            });

            var pageOfMissingIds = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).ToArray();
            using var fullPage = await compositor.PostAsJsonAsync("/internal/vehicles/lookup",
                new { vehicle_ids = pageOfMissingIds });
            Assert.That(fullPage.StatusCode, Is.EqualTo(HttpStatusCode.OK), await fullPage.Content.ReadAsStringAsync());
            var emptyResult = await fullPage.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Multiple(() =>
            {
                Assert.That(emptyResult.GetProperty("vehicles").GetArrayLength(), Is.Zero);
                Assert.That(emptyResult.GetProperty("missing_vehicle_ids").EnumerateArray().Select(value => value.GetGuid()),
                    Is.EquivalentTo(pageOfMissingIds));
            });

            using var invalid = await compositor.PostAsJsonAsync("/internal/vehicles/lookup",
                new { vehicle_ids = new[] { Guid.Empty } });
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using var tooMany = await compositor.PostAsJsonAsync("/internal/vehicles/lookup",
                new { vehicle_ids = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray() });
            Assert.That(tooMany.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using var user = await TestClient.PostAsJsonAsync("/internal/vehicles/lookup",
                new { vehicle_ids = new[] { knownVehicle } });
            Assert.That(user.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }
        finally
        {
            File.Delete(reviewerFile);
        }
    }

    [Test]
    public async Task CustomerAndVehicleCrudPreserveDocumentPlateAndOwnership()
    {
        var customerRequest = new CreateCustomerRequest("Cliente oficina", "52998224725", "11912345678", "oficina@example.invalid");
        using var created = await TestClient.PostAsJsonAsync("/Customers", customerRequest);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var customer = (await TestClient.GetFromJsonAsync<CustomerResponse[]>("/Customers?document=52998224725"))!.Single();

        Assert.Multiple(() =>
        {
            Assert.That(customer.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(customer.Name, Is.EqualTo(customerRequest.Name));
            Assert.That(customer.Document, Is.EqualTo("529.982.247-25"));
            Assert.That(customer.Phone, Is.EqualTo("(11) 91234-5678"));
            Assert.That(customer.Email, Is.EqualTo(customerRequest.Email));
            Assert.That(customer.Status, Is.EqualTo("Active"));
        });

        var vehicleRequest = new CreateVehicleRequest(customer.Document, "Honda", "Civic", 2020, "abc1d23");
        using var registered = await TestClient.PostAsJsonAsync("/Vehicles", vehicleRequest);
        Assert.That(registered.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var vehicle = (await TestClient.GetFromJsonAsync<VehicleResponse[]>("/Vehicles?licensePlate=abc1d23"))!.Single();
        Assert.Multiple(() =>
        {
            Assert.That(vehicle.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(vehicle.CustomerDocument, Is.EqualTo(customer.Document));
            Assert.That(vehicle.Brand, Is.EqualTo("Honda"));
            Assert.That(vehicle.Model, Is.EqualTo("Civic"));
            Assert.That(vehicle.Year, Is.EqualTo(2020));
            Assert.That(vehicle.LicensePlate, Is.EqualTo("ABC1D23"));
        });

        using var changedCustomer = await TestClient.PatchAsJsonAsync($"/Customers/{customer.Id}",
            new CreateCustomerRequest("Cliente atualizado", "11144477735", "11923456789", "atualizado@example.invalid"));
        using var changedVehicle = await TestClient.PatchAsJsonAsync($"/Vehicles/{vehicle.Id}",
            new CreateVehicleRequest("66211973063", "Toyota", "Corolla", 2022, "TST1A23"));
        Assert.That(changedCustomer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(changedVehicle.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var updatedCustomer = (await TestClient.GetFromJsonAsync<CustomerResponse[]>($"/Customers?id={customer.Id}"))!.Single();
        var updatedVehicle = (await TestClient.GetFromJsonAsync<VehicleResponse[]>($"/Vehicles?id={vehicle.Id}"))!.Single();
        Assert.Multiple(() =>
        {
            Assert.That(updatedCustomer.Name, Is.EqualTo("Cliente atualizado"));
            Assert.That(updatedCustomer.Document, Is.EqualTo(customer.Document));
            Assert.That(updatedCustomer.Phone, Is.EqualTo("(11) 92345-6789"));
            Assert.That(updatedCustomer.Email, Is.EqualTo("atualizado@example.invalid"));
            Assert.That(updatedCustomer.Status, Is.EqualTo("Active"));
            Assert.That(updatedVehicle.CustomerDocument, Is.EqualTo(customer.Document));
            Assert.That(updatedVehicle.LicensePlate, Is.EqualTo(vehicle.LicensePlate));
            Assert.That(updatedVehicle.Brand, Is.EqualTo("Toyota"));
            Assert.That(updatedVehicle.Model, Is.EqualTo("Corolla"));
            Assert.That(updatedVehicle.Year, Is.EqualTo(2022));
        });

        using var blocked = await TestClient.DeleteAsync($"/Customers/{customer.Id}");
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(await TestClient.GetFromJsonAsync<CustomerResponse[]>($"/Customers?id={customer.Id}"), Has.Length.EqualTo(1));
        using var deletedVehicle = await TestClient.DeleteAsync($"/Vehicles/{vehicle.Id}");
        using var deletedCustomer = await TestClient.DeleteAsync($"/Customers/{customer.Id}");
        Assert.That(deletedVehicle.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(deletedCustomer.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await TestClient.GetFromJsonAsync<VehicleResponse[]>($"/Vehicles?id={vehicle.Id}"), Is.Empty);
        Assert.That(await TestClient.GetFromJsonAsync<CustomerResponse[]>($"/Customers?id={customer.Id}"), Is.Empty);
        await TestWebAppFactory.Synchronizer.Received(1).SynchronizeAsync(Arg.Is<CustomerAccessCommand>(c =>
            c.CustomerId == customer.Id && c.Revision == 3 && c.Action == "revoke" && c.Access == null));
    }

    [Test]
    public async Task DuplicateRegistrationsReturnConflictAndPreserveExistingRecords()
    {
        using var duplicateCustomer = await TestClient.PostAsJsonAsync("/Customers",
            new CreateCustomerRequest("Outro cliente", "66211973063", "11912345678", "duplicado@example.invalid"));
        using var duplicateVehicle = await TestClient.PostAsJsonAsync("/Vehicles",
            new CreateVehicleRequest("662.119.730-63", "Ford", "Ka", 2024, "cvc2025"));

        Assert.Multiple(() =>
        {
            Assert.That(duplicateCustomer.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(duplicateVehicle.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        });

        var customer = (await TestClient.GetFromJsonAsync<CustomerResponse[]>("/Customers?document=66211973063"))!.Single();
        var vehicle = (await TestClient.GetFromJsonAsync<VehicleResponse[]>("/Vehicles?licensePlate=CVC2025"))!.Single();
        Assert.Multiple(() =>
        {
            Assert.That(customer.Id, Is.EqualTo(Guid.Parse("445b6ba5-523b-426f-9aaa-164754c203ca")));
            Assert.That(customer.Name, Is.EqualTo("Fulano"));
            Assert.That(vehicle.Id, Is.EqualTo(Guid.Parse("60ec3776-ac80-47b4-a3a3-dd21e3e15361")));
            Assert.That(vehicle.Model, Is.EqualTo("Civic"));
            Assert.That(vehicle.CustomerDocument, Is.EqualTo(customer.Document));
        });
        await TestWebAppFactory.Synchronizer.DidNotReceive().SynchronizeAsync(Arg.Any<CustomerAccessCommand>());
    }

    [Test]
    public async Task InactiveCustomerRemainsInactiveAfterPatchAndSynchronization()
    {
        var id = Guid.NewGuid();
        await using (var connection = new NpgsqlConnection(initializerConnectionString))
        {
            await connection.OpenAsync();
            await using var seed = new NpgsqlCommand("""
                INSERT INTO customers(id, name, document, phone, email, status)
                VALUES (@id, 'Cliente inativo', '04.252.011/0001-10', '(11) 91234-5678', 'inativo@example.invalid', 'Inactive');
                """, connection);
            seed.Parameters.AddWithValue("id", id);
            await seed.ExecuteNonQueryAsync();
        }

        using var response = await TestClient.PatchAsJsonAsync($"/Customers/{id}",
            new CreateCustomerRequest("Cliente inativo atualizado", "04252011000110", "11912345678", "novo@example.invalid"));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var updated = (await TestClient.GetFromJsonAsync<CustomerResponse[]>($"/Customers?id={id}"))!.Single();
        Assert.That(updated.Status, Is.EqualTo("Inactive"));
        await TestWebAppFactory.Synchronizer.Received(1).SynchronizeAsync(Arg.Is<CustomerAccessCommand>(c =>
            c.CustomerId == id && c.Access != null && c.Access.Status == "Inactive"));
    }

    [Test]
    public async Task RetryOfPendingRegistrationUsesTheSameCustomerAndRevision()
    {
        TestWebAppFactory.Synchronizer.SynchronizeAsync(Arg.Any<CustomerAccessCommand>())
            .Returns(CustomerAccessSyncOutcome.Pending, CustomerAccessSyncOutcome.Applied);
        var request = new CreateCustomerRequest("Cliente pendente", "11144477735", "11912345678", "pendente@example.invalid");

        using var first = await TestClient.PostAsJsonAsync("/Customers", request);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        using var problem = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo("CUSTOMER_ACCESS_SYNC_PENDING"));
        var id = problem.RootElement.GetProperty("customerId").GetGuid();
        using var retried = await TestClient.PostAsJsonAsync("/Customers", request);
        Assert.That(retried.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var customer = (await TestClient.GetFromJsonAsync<CustomerResponse[]>("/Customers?document=11144477735"))!.Single();
        Assert.That(customer.Id, Is.EqualTo(id));
        await TestWebAppFactory.Synchronizer.Received(2).SynchronizeAsync(Arg.Is<CustomerAccessCommand>(c =>
            c.CustomerId == id && c.Revision == 1 && c.Action == "upsert"));
    }

    [TestCase("""
        INSERT INTO public.customers (id, name, document, phone, email)
        SELECT gen_random_uuid(), name, document, phone, email FROM public.customers
        WHERE id = '445b6ba5-523b-426f-9aaa-164754c203ca';
        """, PostgresErrorCodes.UniqueViolation, "customers_document_key")]
    [TestCase("""
        INSERT INTO public.vehicles (id, customer_document, brand, model, year, license_plate)
        SELECT gen_random_uuid(), customer_document, brand, model, year, license_plate FROM public.vehicles
        WHERE id = '60ec3776-ac80-47b4-a3a3-dd21e3e15361';
        """, PostgresErrorCodes.UniqueViolation, "vehicles_license_plate_key")]
    [TestCase("""
        INSERT INTO public.vehicles (id, customer_document, brand, model, year, license_plate)
        VALUES (gen_random_uuid(), 'cliente-inexistente', 'Honda', 'Civic', 2025, 'TST0001');
        """, PostgresErrorCodes.ForeignKeyViolation, "vehicles_customer_document_fkey")]
    [TestCase("""
        DELETE FROM public.customers WHERE id = '445b6ba5-523b-426f-9aaa-164754c203ca';
        """, PostgresErrorCodes.ForeignKeyViolation, "vehicles_customer_document_fkey")]
    [TestCase("""
        INSERT INTO public.customers (id, name, document, phone, email, status)
        VALUES (gen_random_uuid(), 'Cliente teste', 'documento-teste', '(11) 91234-5678', 'teste@example.invalid', 'Other');
        """, PostgresErrorCodes.CheckViolation, "customers_status_check")]
    public async Task PostgreSqlEnforcesRegistrationConstraints(string sql, string sqlState, string constraint)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);

        var exception = Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync())!;
        Assert.Multiple(() =>
        {
            Assert.That(exception.SqlState, Is.EqualTo(sqlState));
            Assert.That(exception.ConstraintName, Is.EqualTo(constraint));
        });
    }

    [TestCase("/Customers")]
    [TestCase("/Vehicles")]
    public async Task OperationalQueriesRequireMechanicProfile(string route)
    {
        TestClient.DefaultRequestHeaders.Authorization = null;
        TestClient.DefaultRequestHeaders.Remove("X-Mecanica-User-Id");
        TestClient.DefaultRequestHeaders.Remove("X-Mecanica-User-Role");
        using var unauthenticated = await TestClient.GetAsync(route);
        UseToken("Customer");
        using var forbidden = await TestClient.GetAsync(route);
        Assert.That(unauthenticated.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
