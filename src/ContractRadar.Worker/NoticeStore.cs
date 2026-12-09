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

            CREATE OR REPLACE VIEW contract_observations AS
            SELECT n.source, n.external_id, n.raw_json->>'ocid' AS ocid,
                   n.raw_json->>'date' AS notice_date,
                   c->>'id' AS contract_id, c->>'awardID' AS award_id,
                   COALESCE(c->>'title', a->>'title', n.raw_json->'tender'->>'title') AS title,
                   n.raw_json->'buyer'->>'name' AS buyer,
                   a->'suppliers' AS suppliers,
                   c->>'status' AS contract_status,
                   c->'period'->>'startDate' AS start_date,
                   c->'period'->>'endDate' AS end_date,
                   c->'value'->>'amount' AS contract_value,
                   c->'value'->>'currency' AS currency,
                   EXISTS (
                       SELECT 1 FROM jsonb_array_elements(
                           CASE WHEN jsonb_typeof(n.raw_json->'tender'->'items') = 'array'
                           THEN n.raw_json->'tender'->'items' ELSE '[]'::jsonb END
                       ) AS item
                       WHERE item->'classification'->>'scheme' = 'CPV'
                         AND item->'classification'->>'id' LIKE '9091%'
                   ) AS cleaning_tender_cpv_match,
                   c->'period'->>'maxExtentDate' AS maximum_extent_date,
                   c->>'hasRenewal' AS has_renewal,
                   c->'renewal'->>'description' AS renewal_description,
                   c->'documents' AS contract_documents,
                   EXISTS (
                       SELECT 1
                       FROM jsonb_array_elements(
                           CASE WHEN jsonb_typeof(a->'items') = 'array'
                           THEN a->'items' ELSE '[]'::jsonb END
                       ) AS item
                       CROSS JOIN LATERAL jsonb_array_elements(
                           (CASE WHEN jsonb_typeof(item->'classification') = 'object'
                            THEN jsonb_build_array(item->'classification') ELSE '[]'::jsonb END)
                           ||
                           (CASE WHEN jsonb_typeof(item->'additionalClassifications') = 'array'
                            THEN item->'additionalClassifications' ELSE '[]'::jsonb END)
                       ) AS cpv
                       WHERE cpv->>'scheme' = 'CPV'
                         AND cpv->>'id' LIKE '9091%'
                   ) AS cleaning_award_cpv_match
            FROM raw_notices n
            CROSS JOIN LATERAL jsonb_array_elements(
                CASE WHEN jsonb_typeof(n.raw_json->'contracts') = 'array'
                THEN n.raw_json->'contracts' ELSE '[]'::jsonb END
            ) AS c
            LEFT JOIN LATERAL (
                SELECT award AS a FROM jsonb_array_elements(
                    CASE WHEN jsonb_typeof(n.raw_json->'awards') = 'array'
                    THEN n.raw_json->'awards' ELSE '[]'::jsonb END
                ) AS award
                WHERE award->>'id' = c->>'awardID'
                LIMIT 1
            ) matched ON TRUE;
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
