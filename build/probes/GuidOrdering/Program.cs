using System.Data;
using Microsoft.Data.SqlClient;
using SmartERP.Common.Guids;

// ---------------------------------------------------------------------------
// Verifies the central claim in SequentialGuid: that the Guids it produces sort
// in ascending order *according to SQL Server*, which does not compare
// uniqueidentifier bytes left-to-right.
//
// The test inserts N guids tagged with their creation ordinal, then asks SQL
// Server to ORDER BY the guid. If the generator is correct, the ordinals come
// back as 0,1,2,...,N-1 with zero inversions. Guid.NewGuid() is run as a
// control and should be thoroughly shuffled.
//
//   dotnet run --project build/probes/GuidOrdering
// ---------------------------------------------------------------------------

const int SampleSize = 2000;
const string ConnectionString =
    @"Server=.\SQLEXPRESS;Integrated Security=true;TrustServerCertificate=true;Database=tempdb";

var sequential = new Guid[SampleSize];
for (var i = 0; i < SampleSize; i++)
{
    sequential[i] = SequentialGuid.NewGuid();
}

var random = new Guid[SampleSize];
for (var i = 0; i < SampleSize; i++)
{
    random[i] = Guid.NewGuid();
}

await using var connection = new SqlConnection(ConnectionString);
await connection.OpenAsync();

var sequentialInversions = await CountInversionsAsync(connection, "##seq_guid_probe", sequential);
var randomInversions = await CountInversionsAsync(connection, "##rnd_guid_probe", random);

Console.WriteLine($"Sample size                      : {SampleSize}");
Console.WriteLine($"SequentialGuid.NewGuid() out of order : {sequentialInversions} / {SampleSize}");
Console.WriteLine($"Guid.NewGuid()          out of order : {randomInversions} / {SampleSize}");
Console.WriteLine();

var roundTrip = SequentialGuid.NewGuid();
var recovered = SequentialGuid.GetTimestamp(roundTrip);
var skew = (DateTimeOffset.UtcNow - recovered).Duration();
Console.WriteLine($"GetTimestamp round-trip skew     : {skew.TotalMilliseconds:F0} ms");

var ok = sequentialInversions == 0 && randomInversions > 0 && skew < TimeSpan.FromSeconds(2);
Console.WriteLine();
Console.WriteLine(ok ? "PASS" : "FAIL");
return ok ? 0 : 1;

static async Task<int> CountInversionsAsync(SqlConnection connection, string table, Guid[] values)
{
    await using (var create = connection.CreateCommand())
    {
        create.CommandText = $"""
            IF OBJECT_ID('tempdb..{table}') IS NOT NULL DROP TABLE {table};
            CREATE TABLE {table} (Ordinal INT NOT NULL, Val UNIQUEIDENTIFIER NOT NULL);
            """;
        await create.ExecuteNonQueryAsync();
    }

    var rows = new DataTable();
    rows.Columns.Add("Ordinal", typeof(int));
    rows.Columns.Add("Val", typeof(Guid));
    for (var i = 0; i < values.Length; i++)
    {
        rows.Rows.Add(i, values[i]);
    }

    using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = table })
    {
        await bulk.WriteToServerAsync(rows);
    }

    // ROW_NUMBER over the guid ordering should reproduce the insertion ordinal exactly.
    await using var check = connection.CreateCommand();
    check.CommandText = $"""
        SELECT COUNT(*)
        FROM (
            SELECT Ordinal, ROW_NUMBER() OVER (ORDER BY Val) - 1 AS Rn
            FROM {table}
        ) t
        WHERE t.Ordinal <> t.Rn;
        """;
    return (int)(await check.ExecuteScalarAsync())!;
}
