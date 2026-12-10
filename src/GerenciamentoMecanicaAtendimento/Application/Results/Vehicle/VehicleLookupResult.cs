namespace GerenciamentoMecanicaAtendimento.Application.Results.Vehicle;

public sealed record VehiclePlate(Guid Id, string LicensePlate);
public sealed record VehicleLookupResult(IReadOnlyList<VehiclePlate> Vehicles, IReadOnlyList<Guid> MissingVehicleIds);
