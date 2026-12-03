using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdTrackerApi.Migrations
{
    /// <inheritdoc />
    public partial class AddAdEventStableId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EventId",
                table: "AdEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE \"AdEvents\" SET \"EventId\" = gen_random_uuid() WHERE \"EventId\" IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "EventId",
                table: "AdEvents",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdEvents_EventId",
                table: "AdEvents",
                column: "EventId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AdEvents_EventId",
                table: "AdEvents");

            migrationBuilder.DropColumn(
                name: "EventId",
                table: "AdEvents");
        }
    }
}
