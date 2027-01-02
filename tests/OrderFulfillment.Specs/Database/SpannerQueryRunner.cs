using System.Diagnostics;
using System.Text.Json;
using Google.Cloud.Spanner.Data;
using Google.Cloud.Spanner.V1;

namespace OrderFulfillment.Specs.Database;

public sealed class SpannerQueryRunner
{
    /// <summary>Runs a fresh read-only query and maps the result columns to the requested model through JSON.</summary>
    public async Task<List<T>> QueryAsync<T>(string sql, SpannerParameterCollection? parameters = null)
    {
        if (TestConfig.IsLocal)
            AllureLogger.Sql(sql);

        var timer = Stopwatch.StartNew();
        await using var connection = SpannerConnectionFactory.Create();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(
            SpannerTransactionCreationOptions.ReadOnly, transactionOptions: null, cancellationToken: default);
        using var command = connection.CreateSelectCommand(sql, parameters);
        command.Transaction = transaction;

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row.Add(reader.GetName(i), reader.GetValue(i) switch
                {
                    DBNull => null,
                    SpannerNumeric number => number.ToDecimal(LossOfPrecisionHandling.Throw),
                    var value => value
                });
            }
            rows.Add(row);
        }

        AllureLogger.Info($"Spanner {typeof(T).Name} returned {rows.Count} rows in {timer.ElapsedMilliseconds} ms");
        if (TestConfig.IsLocal && rows.Count > 0)
            AllureLogger.Json("Spanner results (first 10 rows)", rows.Take(10));

        return JsonSerializer.Deserialize<List<T>>(JsonSerializer.SerializeToUtf8Bytes(rows))!;
    }
}
