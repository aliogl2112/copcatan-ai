using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Copcatan.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DetectMessageLanguage",
                schema: "identity",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PreferencesUpdatedAt",
                schema: "identity",
                table: "Users",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreferredLanguage",
                schema: "identity",
                table: "Users",
                type: "varchar(8)",
                unicode: false,
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ThemePreference",
                schema: "identity",
                table: "Users",
                type: "varchar(8)",
                unicode: false,
                maxLength: 8,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DetectMessageLanguage",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PreferencesUpdatedAt",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PreferredLanguage",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ThemePreference",
                schema: "identity",
                table: "Users");
        }
    }
}
