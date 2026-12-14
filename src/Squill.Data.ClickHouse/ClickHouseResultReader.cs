using System.Data.Common;
using ClickHouse.Client.ADO;
using Squill.Core;

namespace Squill.Data.ClickHouse;

/// <summary>Streams the rows of one executed ClickHouse command in batches; ClickHouse returns one result set per statement.</summary>
internal sealed class ClickHouseResultReader : IResultReader
{
    private readonly DbCommand _command;
    private readonly DbDataReader _reader;
    private bool _finished;

    /// <summary>Takes ownership of an executed command and its open reader, and captures the column metadata.</summary>
    /// <param name="command">Command that produced <paramref name="reader"/>; disposed with this instance.</param>
    /// <param name="reader">Open reader positioned before the first row.</param>
    public ClickHouseResultReader(DbCommand command, DbDataReader reader)
    {
        _command = command;
        _reader = reader;
        var columns = new ColumnInfo[reader.FieldCount];
        for (var i = 0; i < columns.Length; i++)
        {
            var typeName = reader.GetDataTypeName(i);
            columns[i] = new ColumnInfo(reader.GetName(i), typeName, ClickHouseValues.CellType(reader.GetFieldType(i)), typeName.Contains("Nullable(", StringComparison.Ordinal), i);
        }

        Columns = columns;
    }

    /// <inheritdoc />
    public IReadOnlyList<ColumnInfo> Columns { get; }

    /// <inheritdoc />
    // ClickHouse.Client 7.14.0 leaves DbDataReader.RecordsAffected at 0; the server's summary header (QueryStats) carries written_rows.
    public long RecordsAffected => _finished ? (_command as ClickHouseCommand)?.QueryStats?.WrittenRows ?? _reader.RecordsAffected : -1;

    /// <inheritdoc />
    public async ValueTask<object?[][]?> ReadBatchAsync(int maxRows, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);
        var (rows, finished) = await ResultRows.ReadAsync(_reader, Columns.Count, maxRows, _finished, (r, i) => ClickHouseValues.Convert(r.GetValue(i)), cancellationToken);
        _finished = finished;
        return rows;
    }

    /// <inheritdoc />
    public ValueTask<bool> NextResultAsync(CancellationToken cancellationToken)
    {
        // One statement per call and one result set per statement: nothing follows.
        _finished = true;
        return ValueTask.FromResult(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Disposing an unfinished reader would drain the HTTP body: abort the request instead.
        if (!_finished)
            _command.Cancel();
        await _reader.DisposeAsync();
        await _command.DisposeAsync();
    }
}
