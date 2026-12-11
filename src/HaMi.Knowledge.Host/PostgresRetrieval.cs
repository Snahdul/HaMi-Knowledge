using System.Collections.Immutable;
using System.Text.Json;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using HaMi.Knowledge.Contracts;
using Npgsql;
using NpgsqlTypes;

/// <summary>Bounded read-only retrieval from the admitted synthetic PostgreSQL fixture.</summary>
/// <remarks>The trusted host supplies metadata and exact revision pairs. No query
/// constructed from model data, no private schema discovery, no source modification.</remarks>
internal static class PostgresRetrieval
{
    // One statement snapshot, including existence/uniqueness verification independently
    // of lexical matches. The LEFT JOIN supplies a status row even for zero hits.
    private const string Sql = """
        WITH allowed(source_id, revision) AS (
            SELECT * FROM unnest($2::text[], $3::text[])
        ), admitted AS MATERIALIZED (
            SELECT s.source_id, s.revision, s.body, s.search_text
            FROM knowledge_probe.sources AS s
            JOIN allowed AS a ON s.source_id COLLATE "C" = a.source_id COLLATE "C"
                             AND s.revision COLLATE "C" = a.revision COLLATE "C"
        ), integrity AS (
            SELECT count(*) = cardinality($2::text[])
               AND count(DISTINCT (source_id COLLATE "C", revision COLLATE "C")) = cardinality($2::text[])
               AND coalesce(bool_and(body IS NOT NULL AND search_text IS NOT NULL), true) AS valid
            FROM admitted
        ), q AS (
            SELECT websearch_to_tsquery('pg_catalog.german', $1) AS query
        ), hits AS (
            SELECT a.source_id, a.revision, a.body, ts_rank_cd(a.search_text, q.query) AS score
            FROM admitted AS a CROSS JOIN q CROSS JOIN integrity AS i
            WHERE i.valid AND a.search_text @@ q.query
            ORDER BY score DESC, a.source_id COLLATE "C", a.revision COLLATE "C"
            LIMIT 3
        )
        SELECT i.valid, h.source_id, h.revision, h.body
        FROM integrity AS i LEFT JOIN hits AS h ON i.valid
        ORDER BY h.score DESC, h.source_id COLLATE "C", h.revision COLLATE "C"
        """;

    // Construction has no network effect. The positional arrays are derived from
    // the same ordered pair list (not independent source/revision filters).
    internal static NpgsqlCommand CreateCommand(ImmutableArray<SourceReference> allowed, string query)
    {
        var command = new NpgsqlCommand(Sql) { CommandTimeout = 10 };
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = query });
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text,
            Value = allowed.Select(r => r.SourceId).ToArray() });
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text,
            Value = allowed.Select(r => r.Revision).ToArray() });
        return command;
    }

    internal static async Task<ContextProvisionResult> ProvideAsync(string connectionString,
        ImmutableArray<SourceReference> allowed, DateTimeOffset referenceTime, string query, CancellationToken token)
    {
        if (token.IsCancellationRequested) return new ContextProvisionCancelled();
        if (allowed.IsDefault || allowed.Any(r => r is null || string.IsNullOrWhiteSpace(r.SourceId) ||
            string.IsNullOrWhiteSpace(r.Revision) || string.IsNullOrWhiteSpace(r.Locator)) ||
            allowed.Select(r => (r.SourceId, r.Revision)).Distinct().Count() != allowed.Length)
            return new ContextProvisionFailed();
        if (allowed.IsEmpty) return ContextProvided.Create(JsonSerializer.Serialize(new KnowledgeScope([], referenceTime)));
        try
        {
            var references = allowed.ToDictionary(r => (r.SourceId, r.Revision));
            await using var connection = new NpgsqlConnection(connectionString);
            await using var command = CreateCommand(allowed, query);
            command.Connection = connection;
            await connection.OpenAsync(token);
            await using var reader = await command.ExecuteReaderAsync(token);
            var sources = ImmutableArray.CreateBuilder<KnowledgeSource>();
            var seen = new HashSet<(string, string)>();
            var rows = 0;
            var noHit = false;
            while (await reader.ReadAsync(token))
            {
                rows++;
                if (!reader.GetBoolean(0) || noHit) return new ContextProvisionFailed();
                if (reader.IsDBNull(1))
                {
                    if (rows != 1 || !reader.IsDBNull(2) || !reader.IsDBNull(3)) return new ContextProvisionFailed();
                    noHit = true;
                    continue;
                }
                if (reader.IsDBNull(2) || reader.IsDBNull(3) || sources.Count >= 3)
                    return new ContextProvisionFailed();
                var key = (reader.GetString(1), reader.GetString(2));
                if (!references.TryGetValue(key, out var reference) || !seen.Add(key))
                    return new ContextProvisionFailed();
                sources.Add(new(reference, reader.GetString(3)));
            }
            if (token.IsCancellationRequested) return new ContextProvisionCancelled();
            if (rows == 0) return new ContextProvisionFailed();
            return ContextProvided.Create(JsonSerializer.Serialize(new KnowledgeScope(sources.ToImmutable(), referenceTime)));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return new ContextProvisionCancelled();
        }
        catch (NpgsqlException) { return new ContextProvisionFailed(); }
        catch (InvalidOperationException) { return new ContextProvisionFailed(); }
    }
}
