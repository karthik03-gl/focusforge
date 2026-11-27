using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FocusForge.Service.Data.Migrations;

[DbContext(typeof(FocusForgeDbContext))]
[Migration("202611270001_InitialCreate")]
public sealed class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApplicationRules",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ExecutablePath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                Action = table.Column<int>(type: "INTEGER", nullable: false),
                Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                UpdatedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ApplicationRules", x => x.Id));

        migrationBuilder.CreateTable(
            name: "BlockedAttempts",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                OccurredAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                Target = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                RuleId = table.Column<Guid>(type: "TEXT", nullable: true),
                SessionId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_BlockedAttempts", x => x.Id));

        migrationBuilder.CreateTable(
            name: "FocusSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                StartsAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                EndsAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Locked = table.Column<bool>(type: "INTEGER", nullable: false),
                UpdatedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_FocusSessions", x => x.Id));

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationRules_Enabled_ExecutablePath",
            table: "ApplicationRules",
            columns: new[] { "Enabled", "ExecutablePath" });
        migrationBuilder.CreateIndex(
            name: "IX_BlockedAttempts_OccurredAtUtcTicks",
            table: "BlockedAttempts",
            column: "OccurredAtUtcTicks");
        migrationBuilder.CreateIndex(
            name: "IX_FocusSessions_StartsAtUtcTicks_EndsAtUtcTicks",
            table: "FocusSessions",
            columns: new[] { "StartsAtUtcTicks", "EndsAtUtcTicks" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ApplicationRules");
        migrationBuilder.DropTable(name: "BlockedAttempts");
        migrationBuilder.DropTable(name: "FocusSessions");
    }
}
