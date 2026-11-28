using System.Data;
using GerenciamentoMecanicaAtendimento.Infrastructure.Observability;
using GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.Observability;

using GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.Transactions;

namespace GerenciamentoMecanicaAtendimento.Infrastructure.Persistence.PostgreSql.Repositories
{
    public abstract class BaseRepository(IDbConnection connection, DbTransactionContext? transactionContext = null, IntegrationMetrics? metrics = null)
    {
        protected PostgreSqlOperations Database { get; } = new(connection, metrics);
        protected IDbTransaction? Transaction => transactionContext?.Current;
    }
}
