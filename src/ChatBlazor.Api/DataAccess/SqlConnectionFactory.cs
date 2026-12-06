using ChatBlazor.Api.Options;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace ChatBlazor.Api.DataAccess;

internal sealed class SqlConnectionFactory(IOptions<DbOptions> dbOptions) : IDbConnectionFactory
{
    public async ValueTask<SqlConnection> CreateAsync(CancellationToken ct = default)
    {
        var connection = new SqlConnection(dbOptions.Value.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
