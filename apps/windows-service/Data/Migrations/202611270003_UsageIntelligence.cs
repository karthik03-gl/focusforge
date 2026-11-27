using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FocusForge.Service.Data.Migrations;

[DbContext(typeof(FocusForgeDbContext))]
[Migration("202611270003_UsageIntelligence")]
public sealed class UsageIntelligence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProcessUsage",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                BucketStartUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                ExecutablePath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                ActiveSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ProcessUsage", x => x.Id));
        migrationBuilder.CreateIndex(
            name: "IX_ProcessUsage_BucketStartUtcTicks_ExecutablePath",
            table: "ProcessUsage",
            columns: new[] { "BucketStartUtcTicks", "ExecutablePath" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("ProcessUsage");
}
