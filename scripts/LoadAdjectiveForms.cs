#:project ../src/Domain
#:project ../src/Infrastructure

// Replaces the AdjectiveForms table with the rows that AdjectiveForms.cs wrote.
// dotnet run scripts/LoadAdjectiveForms.cs -- <rows.tsv> <connection string>

using System.Data;
using Domain;
using Microsoft.Data.SqlClient;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/LoadAdjectiveForms.cs -- <rows.tsv> <connection string>");
    return 1;
}

using var rows = new DataTable();
rows.Columns.Add(nameof(AdjectiveForm.Lemma));
rows.Columns.Add(nameof(AdjectiveForm.Case), typeof(int));
rows.Columns.Add(nameof(AdjectiveForm.Gender), typeof(int));
rows.Columns.Add(nameof(AdjectiveForm.Form));
rows.Columns.Add(nameof(AdjectiveForm.IsAlternative), typeof(bool));
foreach (var line in File.ReadLines(args[0]))
{
    var parts = line.Split('\t');
    if (parts.Length != 5)
    {
        throw new InvalidDataException($"Not a row: {line}");
    }

    rows.Rows.Add(parts[0], (int)Enum.Parse<GrammaticalCase>(parts[1], ignoreCase: true),
        (int)Enum.Parse<AdjectiveGender>(parts[2], ignoreCase: true), parts[3], parts[4] == "1");
}

// An empty or cut-off file must not empty the table.
if (rows.Rows.Count < 10_000)
{
    throw new InvalidDataException($"Only {rows.Rows.Count} rows in {args[0]}");
}

await using var connection = new SqlConnection(args[1]);
await connection.OpenAsync();
Console.WriteLine($"Loading {rows.Rows.Count} rows into {connection.Database} on {connection.DataSource}");

// Disposing without a commit rolls back, so a failed load keeps the old rows.
await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
await using (var truncate = new SqlCommand("TRUNCATE TABLE AdjectiveForms", connection, transaction))
{
    await truncate.ExecuteNonQueryAsync();
}

using (var copy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction))
{
    copy.DestinationTableName = "AdjectiveForms";
    copy.BulkCopyTimeout = 0;
    foreach (DataColumn column in rows.Columns)
    {
        copy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
    }

    await copy.WriteToServerAsync(rows);
}

await transaction.CommitAsync();
Console.WriteLine("Done");
return 0;
