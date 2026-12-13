using Microsoft.EntityFrameworkCore;

namespace FuelPriceCompass.Api.Data;

public static class SchemaUpgrade
{
    // EnsureCreated does nothing for an existing file, and deleting the file would lose the
    // history that cannot be downloaded again. So tables and indexes added since the
    // file was created are created here; existing ones are left untouched. Changing the columns of
    // an existing table is not covered.
    public static void CreateMissingTables(this AppDbContext db)
    {
        var script = db.Database.GenerateCreateScript()
            .Replace("CREATE TABLE ", "CREATE TABLE IF NOT EXISTS ")
            .Replace("CREATE UNIQUE INDEX ", "CREATE UNIQUE INDEX IF NOT EXISTS ")
            .Replace("CREATE INDEX ", "CREATE INDEX IF NOT EXISTS ");

        db.Database.ExecuteSqlRaw(script);
    }
}
