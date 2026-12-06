using Npgsql;

namespace StockWatch.Api.Data;

internal static class DatabaseStartup
{
    public static async Task<bool> WaitAsync(string connectionString, TimeSpan timeout, ILogger logger)
    {
        using var deadline = new CancellationTokenSource(timeout);
        var retrying = false;
        try
        {
            while (true)
            {
                try
                {
                    await using var connection = new NpgsqlConnection(connectionString);
                    await connection.OpenAsync(deadline.Token);
                    return true;
                }
                catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.InvalidCatalogName)
                {
                    // The server is up. EF's migrator can create the configured database.
                    return true;
                }
                catch (NpgsqlException exception) when (exception.IsTransient)
                {
                    if (!retrying)
                    {
                        logger.LogWarning("Waiting for PostgreSQL before applying database migrations.");
                        retrying = true;
                    }
                    await Task.Delay(TimeSpan.FromSeconds(2), deadline.Token);
                }
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            logger.LogError(
                "PostgreSQL was unreachable for {Seconds} seconds. Start PostgreSQL and check the host and port in " +
                "ConnectionStrings:StockWatch. For local development, run 'docker compose up -d --wait db' from the repository root.",
                timeout.TotalSeconds);
        }
        catch (PostgresException exception)
        {
            logger.LogError(
                "PostgreSQL rejected the connection (SQLSTATE {SqlState}). Check the database credentials and access in ConnectionStrings:StockWatch.",
                exception.SqlState);
        }
        catch (NpgsqlException)
        {
            logger.LogError("PostgreSQL could not establish a connection. Check ConnectionStrings:StockWatch and the server's connection settings.");
        }

        return false;
    }
}
