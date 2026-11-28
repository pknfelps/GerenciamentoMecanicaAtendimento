using GerenciamentoMecanicaAtendimento.Domain.Customer.Documents;

namespace GerenciamentoMecanicaAtendimento.Domain.Customer
{
    public class Cnpj(string id) : Document(id, CnpjRules.Normalize, "CNPJ")
    {
        public const int DigitCount = CnpjRules.DigitCount;
    }
}
