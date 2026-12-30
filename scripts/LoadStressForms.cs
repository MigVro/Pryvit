#:project ../src/Domain
#:project ../src/Infrastructure

// Replaces the StressForms table with the rows that StressForms.cs wrote.
// dotnet run scripts/LoadStressForms.cs -- <rows.tsv> <connection string>

using System.Data;
using Domain;
using Microsoft.Data.SqlClient;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/LoadStressForms.cs -- <rows.tsv> <connection string>");
    return 1;
}

using var rows = new DataTable();
rows.Columns.Add(nameof(StressForm.Plain));
rows.Columns.Add(nameof(StressForm.Stressed));
foreach (var line in File.ReadLines(args[0]))
{
    var parts = line.Split('\t');
    if (parts.Length != 2)
    {
        throw new InvalidDataException($"Not a row: {line}");
    }

    rows.Rows.Add(parts[0], parts[1]);
}

// An empty or cut-off file must not empty the table.
if (rows.Rows.Count < 100_000)
{
    throw new InvalidDataException($"Only {rows.Rows.Count} rows in {args[0]}");
}

await using var connection = new SqlConnection(args[1]);
await connection.OpenAsync();
Console.WriteLine($"Loading {rows.Rows.Count} rows into {connection.Database} on {connection.DataSource}");

// Disposing without a commit rolls back, so a failed load keeps the old rows.
await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
await using (var truncate = new SqlCommand("TRUNCATE TABLE StressForms", connection, transaction))
{
    await truncate.ExecuteNonQueryAsync();
}

using (var copy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction))
{
    copy.DestinationTableName = "StressForms";
    copy.BulkCopyTimeout = 0;
    copy.ColumnMappings.Add(nameof(StressForm.Plain), nameof(StressForm.Plain));
    copy.ColumnMappings.Add(nameof(StressForm.Stressed), nameof(StressForm.Stressed));
    await copy.WriteToServerAsync(rows);
}

await transaction.CommitAsync();
Console.WriteLine("Done");
return 0;
