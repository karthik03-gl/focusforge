using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FocusForge.Service.Data.Migrations;

[DbContext(typeof(FocusForgeDbContext))]
[Migration("202611270002_WebProtection")]
public sealed class WebProtection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApplicationSettings",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Value = table.Column<string>(type: "TEXT", maxLength: 4096, nullable: false),
                UpdatedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ApplicationSettings", x => x.Key));

        migrationBuilder.CreateTable(
            name: "ScheduledSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                TimeZoneId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                DaysOfWeekMask = table.Column<int>(type: "INTEGER", nullable: false),
                StartMinuteOfDay = table.Column<int>(type: "INTEGER", nullable: false),
                DurationMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                Locked = table.Column<bool>(type: "INTEGER", nullable: false),
                LastStartedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                UpdatedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ScheduledSessions", x => x.Id));

        migrationBuilder.CreateTable(
            name: "WebsiteRules",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                Value = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
                Action = table.Column<int>(type: "INTEGER", nullable: false),
                Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                UpdatedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_WebsiteRules", x => x.Id));

        migrationBuilder.CreateTable(
            name: "WebsiteUsage",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                BucketStartUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Domain = table.Column<string>(type: "TEXT", maxLength: 253, nullable: false),
                ActiveSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                Category = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_WebsiteUsage", x => x.Id));

        migrationBuilder.CreateTable(
            name: "YouTubeAllowances",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                ContentId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                UpdatedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_YouTubeAllowances", x => x.Id));

        migrationBuilder.CreateIndex("IX_ScheduledSessions_Enabled", "ScheduledSessions", "Enabled");
        migrationBuilder.CreateIndex(
            "IX_WebsiteRules_Enabled_Kind_Value", "WebsiteRules",
            new[] { "Enabled", "Kind", "Value" });
        migrationBuilder.CreateIndex(
            "IX_WebsiteUsage_BucketStartUtcTicks_Domain", "WebsiteUsage",
            new[] { "BucketStartUtcTicks", "Domain" });
        migrationBuilder.CreateIndex(
            "IX_YouTubeAllowances_Kind_ContentId", "YouTubeAllowances",
            new[] { "Kind", "ContentId" }, unique: true);

        var now = DateTimeOffset.UtcNow.UtcTicks;
        migrationBuilder.InsertData(
            table: "ApplicationSettings",
            columns: new[] { "Key", "Value", "UpdatedAtUtcTicks" },
            columnTypes: new[] { "TEXT", "TEXT", "INTEGER" },
            values: new object[,]
            {
                { "youtube.policy", "off", now },
                { "youtube.limitMinutes", "45", now },
                { "youtube.hideHome", "true", now },
                { "youtube.hideRecommendations", "true", now },
                { "youtube.hideComments", "true", now },
                { "youtube.disableAutoplay", "true", now }
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ApplicationSettings");
        migrationBuilder.DropTable("ScheduledSessions");
        migrationBuilder.DropTable("WebsiteRules");
        migrationBuilder.DropTable("WebsiteUsage");
        migrationBuilder.DropTable("YouTubeAllowances");
    }
}
