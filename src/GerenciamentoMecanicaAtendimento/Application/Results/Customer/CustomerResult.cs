using GerenciamentoMecanicaAtendimento.Domain.Customer;

namespace GerenciamentoMecanicaAtendimento.Application.Results.Customer
{
    public record CustomerResult(Guid Id, string Name, string Document, string Phone, string Email, CustomerStatus Status);
}
