using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Copcatan.Usage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuotaPools : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "QuotaPools",
                schema: "usage",
                columns: table => new
                {
                    PoolId = table.Column<string>(type: "varchar(96)", unicode: false, maxLength: 96, nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsedUnits = table.Column<int>(type: "int", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuotaPools", x => x.PoolId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuotaPools_EndsAt",
                schema: "usage",
                table: "QuotaPools",
                column: "EndsAt");

            migrationBuilder.CreateIndex(
                name: "IX_QuotaPools_UserId",
                schema: "usage",
                table: "QuotaPools",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QuotaPools",
                schema: "usage");
        }
    }
}
