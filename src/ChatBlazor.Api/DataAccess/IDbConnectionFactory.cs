using Microsoft.Data.SqlClient;

namespace ChatBlazor.Api.DataAccess;

internal interface IDbConnectionFactory
{
    // Zwraca nowe, juz otwarte polaczenie — wywolujacy odpowiada za await using
    ValueTask<SqlConnection> CreateAsync(CancellationToken ct = default);
}
