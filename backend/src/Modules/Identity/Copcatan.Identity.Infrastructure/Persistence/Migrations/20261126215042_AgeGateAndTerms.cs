using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Copcatan.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgeGateAndTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TermsAcceptedAt",
                schema: "identity",
                table: "Users",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TermsVersion",
                schema: "identity",
                table: "Users",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AgeGateLocks",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    BlindIndex = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgeGateLocks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgeGateLocks_Kind_BlindIndex",
                schema: "identity",
                table: "AgeGateLocks",
                columns: new[] { "Kind", "BlindIndex" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AgeGateLocks",
                schema: "identity");

            migrationBuilder.DropColumn(
                name: "TermsAcceptedAt",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TermsVersion",
                schema: "identity",
                table: "Users");
        }
    }
}
