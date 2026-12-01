using GerenciamentoMecanicaAtendimento.Application.Results.Vehicle;
using GerenciamentoMecanicaAtendimento.Domain.Vehicle;

namespace GerenciamentoMecanicaAtendimento.Application.Persistence
{
    public interface IVehicleRepository
    {
        Task<int> RegisterVehicle(IVehicle vehicle);
        Task<IEnumerable<IVehicle>> GetVehicles(Guid? id = null, string license_plate = "");
        Task<IEnumerable<VehiclePlate>> GetVehiclePlatesAsync(Guid[] vehicleIds, CancellationToken cancellationToken);
        Task<IVehicle?> GetVehicle(Guid? id = null, string license_plate = "");
        Task<int> UpdateVehicle(IVehicle vehicle);
        Task<int> DeleteVehicle(Guid vehicleId);
    }
}
