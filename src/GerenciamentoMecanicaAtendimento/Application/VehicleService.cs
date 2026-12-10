using GerenciamentoMecanicaAtendimento.Domain.Vehicle;
using GerenciamentoMecanicaAtendimento.Application.Persistence;
using GerenciamentoMecanicaAtendimento.Application;
using GerenciamentoMecanicaAtendimento.Application.Exceptions;
using GerenciamentoMecanicaAtendimento.Application.Commands.Vehicle;
using GerenciamentoMecanicaAtendimento.Application.Results.Vehicle;

namespace GerenciamentoMecanicaAtendimento.Application
{
    public class VehicleService(IVehicleRepository repository) : IVehicleService
    {
        private IVehicleRepository Repository { get; set; } = repository;

        public async Task RegisterVehicle(CreateVehicleCommand vehicle)
        {
            if (await Repository.GetVehicle(license_plate: LicensePlateWrapper.CreateLicensePlate(vehicle.LicensePlate).License) != null)
                throw new ConflictException("Veículo já registrado no sistema");

            var registry = await Repository.RegisterVehicle(CreateDomain(vehicle));

            if (registry == 0)
                throw new ApplicationFailureException("Falha ao registrar o veículo");
        }

        public async Task<IEnumerable<VehicleResult>> GetVehicles(Guid? id = null, string licensePlate = "")
        {
            if (!string.IsNullOrEmpty(licensePlate))
                licensePlate = LicensePlateWrapper.CreateLicensePlate(licensePlate).License;

            var vehicles = await Repository.GetVehicles(id, licensePlate);

            return vehicles.Select(VehicleResult.Create);
        }

        public async Task<VehicleLookupResult> LookupPlatesAsync(IReadOnlyList<Guid> vehicleIds, CancellationToken cancellationToken)
        {
            if (vehicleIds.Count == 0)
                return new([], []);

            var ids = vehicleIds.Distinct().ToArray();
            var found = (await Repository.GetVehiclePlatesAsync(ids, cancellationToken)).ToDictionary(vehicle => vehicle.Id);
            var vehicles = ids.Where(found.ContainsKey).Select(id => found[id]).ToArray();
            var missing = ids.Where(id => !found.ContainsKey(id)).ToArray();
            return new(vehicles, missing);
        }

        public async Task<VehicleResult?> GetVehicle(Guid? id = null, string licensePlate = "")
        {
            if (!string.IsNullOrEmpty(licensePlate))
                licensePlate = LicensePlateWrapper.CreateLicensePlate(licensePlate).License;

            var vehicle = await Repository.GetVehicle(id, licensePlate);

            if (vehicle == null)
                return null;

            return VehicleResult.Create(vehicle);
        }

        public async Task UpdateVehicle(Guid id, CreateVehicleCommand vehicle)
        {
            var vehicleToUpdate = await Repository.GetVehicle(id: id) ?? throw new NotFoundException("Veículo não encontrado");

            vehicleToUpdate.UpdateDetails(vehicle.Brand, vehicle.Model, vehicle.Year);

            var registry = await Repository.UpdateVehicle(vehicleToUpdate);

            if (registry == 0)
                throw new ApplicationFailureException("Falha ao atualizar o veículo");
        }

        public async Task DeleteVehicle(Guid id)
        {
            _ = await Repository.GetVehicle(id: id) ?? throw new NotFoundException("Veículo não encontrado");

            var registry = await Repository.DeleteVehicle(id);

            if (registry == 0)
                throw new ApplicationFailureException("Falha ao excluir o veículo");
        }

        private static GerenciamentoMecanicaAtendimento.Domain.Vehicle.Vehicle CreateDomain(CreateVehicleCommand vehicle) => new(vehicle.CustomerDocument, vehicle.Brand, vehicle.Model, vehicle.Year, vehicle.LicensePlate);
    }
}
