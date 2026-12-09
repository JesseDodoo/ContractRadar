using Npgsql;

namespace ContractRadar.Worker;

public sealed class NoticeStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("Database")
        ?? throw new InvalidOperationException("ConnectionStrings:Database is required.");

    public async Task InitialiseAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            CREATE TABLE IF NOT EXISTS raw_notices (
                source TEXT NOT NULL,
                external_id TEXT NOT NULL,
                raw_json JSONB NOT NULL,
                retrieved_at TIMESTAMPTZ NOT NULL,
                PRIMARY KEY (source, external_id)
            );
            """, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task UpsertAsync(IEnumerable<SourceNotice> notices, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        foreach (var notice in notices)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO raw_notices (source, external_id, raw_json, retrieved_at)
                VALUES ('find-a-tender', @id, CAST(@raw AS jsonb), @retrieved)
                ON CONFLICT (source, external_id) DO UPDATE
                SET raw_json = EXCLUDED.raw_json, retrieved_at = EXCLUDED.retrieved_at;
                """, connection, transaction);
            command.Parameters.AddWithValue("id", notice.ExternalId);
            command.Parameters.AddWithValue("raw", notice.RawJson);
            command.Parameters.AddWithValue("retrieved", notice.RetrievedAt);
            await command.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }
}
