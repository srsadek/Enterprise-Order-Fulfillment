using Google.Cloud.Spanner.Data;

namespace Shared.Data.Spanner;

public interface ISpannerDbExecutor
{
    /// <summary>Runs a query and maps each returned row with the supplied function.</summary>
    Task<List<T>> QueryAsync<T>(string sql, Func<SpannerDataReader, T> map, SpannerParameterCollection? parameters = null,
        SpannerTransaction? transaction = null, CancellationToken ct = default);

    /// <summary>Returns the first mapped row, or the default value when the query finds no rows.</summary>
    Task<T?> QuerySingleOrDefaultAsync<T>(string sql, Func<SpannerDataReader, T> map, SpannerParameterCollection? parameters = null,
        SpannerTransaction? transaction = null, CancellationToken ct = default);

    /// <summary>Executes a DML statement and returns the number of affected rows.</summary>
    Task<int> ExecuteDmlAsync(string dml, SpannerParameterCollection? parameters = null, SpannerTransaction? transaction = null, CancellationToken ct = default);

    /// <summary>Inserts a row using the supplied column names and values.</summary>
    Task InsertAsync(string tableName, SpannerParameterCollection columns, SpannerTransaction? transaction = null, CancellationToken ct = default);

    /// <summary>Updates a row identified by the primary key in the supplied columns.</summary>
    Task UpdateAsync(string tableName, SpannerParameterCollection columns, SpannerTransaction? transaction = null, CancellationToken ct = default);

    /// <summary>Runs the callback in a Spanner transaction. Spanner may retry the callback on contention.</summary>
    Task ExecuteInTransactionAsync(Func<SpannerTransaction, Task> work, CancellationToken ct = default);

    /// <summary>Runs the callback in a Spanner transaction. Spanner may retry the callback on contention.</summary>
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<SpannerTransaction, Task<TResult>> work, CancellationToken ct = default);
}
