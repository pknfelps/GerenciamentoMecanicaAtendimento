using GerenciamentoMecanicaAtendimento.Application;
using GerenciamentoMecanicaAtendimento.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;

namespace GerenciamentoMecanicaAtendimento.Controllers;

[ApiController]
[Route("internal/vehicles")]
public sealed class InternalVehiclesController(IVehicleService vehicles) : ControllerBase
{
    [HttpPost("lookup")]
    [Authorize(Policy = WorkloadAuthorization.BatchVehicleLookup)]
    public async Task<IActionResult> Lookup(VehicleLookupRequest request, CancellationToken cancellationToken)
    {
        if (request.VehicleIds is null || request.VehicleIds.Length > 100 || request.VehicleIds.Contains(Guid.Empty))
            return Problem(statusCode: 400, detail: "Informe uma lista com até 100 UUIDs de veículos válidos.");

        var result = await vehicles.LookupPlatesAsync(request.VehicleIds, cancellationToken);
        return Ok(new
        {
            vehicles = result.Vehicles.Select(vehicle => new { id = vehicle.Id, license_plate = vehicle.LicensePlate }),
            missing_vehicle_ids = result.MissingVehicleIds
        });
    }

    public sealed record VehicleLookupRequest([property: JsonPropertyName("vehicle_ids")] Guid[]? VehicleIds);
}
