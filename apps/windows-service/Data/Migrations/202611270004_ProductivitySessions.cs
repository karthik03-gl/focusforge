using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FocusForge.Service.Data.Migrations;

[DbContext(typeof(FocusForgeDbContext))]
[Migration("202611270004_ProductivitySessions")]
public sealed class ProductivitySessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("Preset", "FocusSessions", "TEXT", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<string>("Goal", "FocusSessions", "TEXT", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<string>("Notes", "FocusSessions", "TEXT", maxLength: 2000, nullable: true);
        migrationBuilder.AddColumn<int>("FocusMinutes", "FocusSessions", "INTEGER", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<int>("BreakMinutes", "FocusSessions", "INTEGER", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("Preset", "FocusSessions");
        migrationBuilder.DropColumn("Goal", "FocusSessions");
        migrationBuilder.DropColumn("Notes", "FocusSessions");
        migrationBuilder.DropColumn("FocusMinutes", "FocusSessions");
        migrationBuilder.DropColumn("BreakMinutes", "FocusSessions");
    }
}
