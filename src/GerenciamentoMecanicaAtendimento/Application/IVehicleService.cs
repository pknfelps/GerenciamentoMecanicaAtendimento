using GerenciamentoMecanicaAtendimento.Application.Commands.Vehicle;
using GerenciamentoMecanicaAtendimento.Application.Results.Vehicle;

namespace GerenciamentoMecanicaAtendimento.Application
{
    public interface IVehicleService
    {
        Task RegisterVehicle(CreateVehicleCommand vehicle);
        Task<IEnumerable<VehicleResult>> GetVehicles(Guid? id = null, string licensePlate = "");
        Task<VehicleLookupResult> LookupPlatesAsync(IReadOnlyList<Guid> vehicleIds, CancellationToken cancellationToken);
        Task<VehicleResult?> GetVehicle(Guid? id = null, string licensePlate = "");
        Task UpdateVehicle(Guid id, CreateVehicleCommand vehicle);
        Task DeleteVehicle(Guid id);
    }
}
