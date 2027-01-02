#:project ../src/Infrastructure
// EF Core can't build its model or migrate under AOT, which file-based apps default to.
#:property PublishAot=false

// One-time copy of the Azure database into an empty one on another SQL Server: migrates it, then copies every table.
// dotnet run scripts/CopyDatabase.cs -- <source connection string> <target server> <target database>
// Asks for a target login that may create tables; the password is never on a command line.

using Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/CopyDatabase.cs -- <source connection string> <server> <database>");
    return 1;
}

Console.Write("SQL admin login: ");
var user = Console.ReadLine();
Console.Write("Password: ");
var password = "";
for (var key = Console.ReadKey(true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(true))
{
    password = key.Key == ConsoleKey.Backspace ? password[..Math.Max(password.Length - 1, 0)] : password + key.KeyChar;
}

Console.WriteLine();
var targetString = new SqlConnectionStringBuilder
{
    DataSource = args[1], InitialCatalog = args[2], UserID = user, Password = password, TrustServerCertificate = true,
}.ConnectionString;

await using var source = new SqlConnection(args[0]);
for (var attempt = 1; ; attempt++)
{
    try { await source.OpenAsync(); break; }
    // The serverless database refuses the first connection while it resumes.
    catch (SqlException) when (attempt < 3) { await Task.Delay(30_000); }
}

await using (var db = new PryvitDbContext(new DbContextOptionsBuilder<PryvitDbContext>().UseSqlServer(targetString).Options))
{
    await db.Database.MigrateAsync();
}

await using var target = new SqlConnection(targetString);
await target.OpenAsync();

async Task<object?> Scalar(SqlConnection connection, string sql, SqlTransaction? transaction = null)
{
    await using var command = new SqlCommand(sql, connection, transaction);
    return await command.ExecuteScalarAsync();
}

// A different collation could treat two of the dictionary's keys as one.
const string Collation = "SELECT DATABASEPROPERTYEX(DB_NAME(), 'Collation')";
var (from, to) = (await Scalar(source, Collation), await Scalar(target, Collation));
if (!Equals(from, to))
{
    Console.Error.WriteLine($"Collations differ: source {from}, target {to}. Nothing copied.");
    return 1;
}

var tables = new List<string>();
await using (var command = new SqlCommand(
    "SELECT QUOTENAME(name) FROM sys.tables WHERE name <> '__EFMigrationsHistory' ORDER BY name", target))
await using (var reader = await command.ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
    {
        tables.Add(reader.GetString(0));
    }
}

// Disposing without a commit rolls back: the copy is all or nothing.
await using var copyTransaction = (SqlTransaction)await target.BeginTransactionAsync();
foreach (var table in tables)
{
    // Never writes over data: a second run, or the wrong target, stops here.
    if ((int)(await Scalar(target, $"SELECT COUNT(*) FROM {table}", copyTransaction))! > 0)
    {
        Console.Error.WriteLine($"{table} in the target already has rows. Nothing copied.");
        return 1;
    }
}

foreach (var table in tables)
{
    await using var select = new SqlCommand($"SELECT * FROM {table}", source) { CommandTimeout = 0 };
    await using var rows = await select.ExecuteReaderAsync();
    // Foreign keys aren't checked during the load, so the order of the tables doesn't matter.
    using var copy = new SqlBulkCopy(target, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, copyTransaction)
    {
        DestinationTableName = table, BulkCopyTimeout = 0, EnableStreaming = true,
    };
    for (var i = 0; i < rows.FieldCount; i++)
    {
        copy.ColumnMappings.Add(rows.GetName(i), rows.GetName(i));
    }

    await copy.WriteToServerAsync(rows);
    Console.WriteLine($"{table}: {copy.RowsCopied} rows");
}

// Checks them now; a broken reference rolls everything back.
foreach (var table in tables)
{
    await Scalar(target, $"ALTER TABLE {table} WITH CHECK CHECK CONSTRAINT ALL", copyTransaction);
}

await copyTransaction.CommitAsync();
Console.WriteLine("Done");
return 0;
