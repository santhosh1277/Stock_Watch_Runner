using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace StockWatch.Api.Data.Migrations;

[DbContext(typeof(StockWatchDbContext))]
[Migration("20261206173000_AddDelayedEodSource")]
public sealed class AddDelayedEodSource : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<bool>(
            name: "IsDelayedEod",
            table: "Stocks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "IsDelayedEod", table: "Stocks");
}
