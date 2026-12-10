using System.Data;

namespace GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.Transactions
{
    public class DbTransactionContext
    {
        public IDbTransaction? Current { get; set; }
    }
}
