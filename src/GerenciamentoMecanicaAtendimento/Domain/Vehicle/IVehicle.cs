using GerenciamentoMecanicaAtendimento.Domain.Customer;

namespace GerenciamentoMecanicaAtendimento.Domain.Vehicle
{
    public interface IVehicle : IEntity
    {
        IDocument CustomerDocument { get; }
        string Brand { get; }
        string Model { get; }
        int Year { get; }
        ILicensePlate LicensePlate { get; }

        void UpdateDetails(string brand, string model, int year);
    }
}
