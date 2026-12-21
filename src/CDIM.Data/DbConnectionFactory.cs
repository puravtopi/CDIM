using MySqlConnector;
using System.Data;

namespace CDIM.Data;

/// <summary>
/// Creates open MySqlConnector connections from the configured connection string.
/// Register as Scoped so each HTTP request gets its own connection.
/// </summary>
public interface IDbConnectionFactory
{
    Task<IDbConnection> CreateAsync();
}

public sealed class MySqlConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    public MySqlConnectionFactory(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Connection string cannot be empty.", nameof(connectionString));
        _connectionString = connectionString;
    }

    public async Task<IDbConnection> CreateAsync()
    {
        var conn = new MySqlConnection(_connectionString);
        await conn.OpenAsync();
        return conn;
    }
}
