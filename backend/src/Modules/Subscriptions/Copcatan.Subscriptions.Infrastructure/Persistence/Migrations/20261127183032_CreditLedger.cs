using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Copcatan.Subscriptions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CreditAccounts",
                schema: "subscriptions",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectIndex = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditAccounts", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "CreditBalances",
                schema: "subscriptions",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Balance = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditBalances", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "CreditBlocks",
                schema: "subscriptions",
                columns: table => new
                {
                    Index = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    Kind = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Debt = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditBlocks", x => x.Index);
                });

            migrationBuilder.CreateTable(
                name: "CreditDeviceLinks",
                schema: "subscriptions",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeviceIndex = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditDeviceLinks", x => new { x.UserId, x.DeviceIndex });
                });

            migrationBuilder.CreateTable(
                name: "CreditLedger",
                schema: "subscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "varchar(24)", unicode: false, maxLength: 24, nullable: false),
                    Delta = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "varchar(96)", unicode: false, maxLength: 96, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditLedger", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CreditPurchases",
                schema: "subscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    PurchaseTokenHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    PurchaseTokenCiphertext = table.Column<byte[]>(type: "varbinary(4096)", maxLength: 4096, nullable: false),
                    PurchaseTokenKeyVersion = table.Column<int>(type: "int", nullable: false),
                    Credits = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    PurchasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VoidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditPurchases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WelcomeGrants",
                schema: "subscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectIndex = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    DeviceIndex = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WelcomeGrants", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreditAccounts_SubjectIndex",
                schema: "subscriptions",
                table: "CreditAccounts",
                column: "SubjectIndex");

            migrationBuilder.CreateIndex(
                name: "IX_CreditDeviceLinks_DeviceIndex",
                schema: "subscriptions",
                table: "CreditDeviceLinks",
                column: "DeviceIndex");

            migrationBuilder.CreateIndex(
                name: "IX_CreditLedger_UserId_CreatedAt",
                schema: "subscriptions",
                table: "CreditLedger",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CreditLedger_UserId_Kind_Reference",
                schema: "subscriptions",
                table: "CreditLedger",
                columns: new[] { "UserId", "Kind", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CreditPurchases_PurchaseTokenHash",
                schema: "subscriptions",
                table: "CreditPurchases",
                column: "PurchaseTokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CreditPurchases_State",
                schema: "subscriptions",
                table: "CreditPurchases",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_CreditPurchases_UserId",
                schema: "subscriptions",
                table: "CreditPurchases",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_WelcomeGrants_DeviceIndex",
                schema: "subscriptions",
                table: "WelcomeGrants",
                column: "DeviceIndex",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WelcomeGrants_SubjectIndex",
                schema: "subscriptions",
                table: "WelcomeGrants",
                column: "SubjectIndex",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreditAccounts",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "CreditBalances",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "CreditBlocks",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "CreditDeviceLinks",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "CreditLedger",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "CreditPurchases",
                schema: "subscriptions");

            migrationBuilder.DropTable(
                name: "WelcomeGrants",
                schema: "subscriptions");
        }
    }
}
