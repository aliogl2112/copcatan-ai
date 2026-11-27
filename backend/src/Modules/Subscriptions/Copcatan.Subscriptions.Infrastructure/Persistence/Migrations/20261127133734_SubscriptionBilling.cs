using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Copcatan.Subscriptions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsTrialPhase",
                schema: "subscriptions",
                table: "Subscriptions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<byte[]>(
                name: "PurchaseTokenCiphertext",
                schema: "subscriptions",
                table: "Subscriptions",
                type: "varbinary(4096)",
                maxLength: 4096,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<int>(
                name: "PurchaseTokenKeyVersion",
                schema: "subscriptions",
                table: "Subscriptions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "QuotaPeriodStart",
                schema: "subscriptions",
                table: "Subscriptions",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_AcknowledgedAt_StartedAt",
                schema: "subscriptions",
                table: "Subscriptions",
                columns: new[] { "AcknowledgedAt", "StartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Subscriptions_AcknowledgedAt_StartedAt",
                schema: "subscriptions",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "IsTrialPhase",
                schema: "subscriptions",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "PurchaseTokenCiphertext",
                schema: "subscriptions",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "PurchaseTokenKeyVersion",
                schema: "subscriptions",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "QuotaPeriodStart",
                schema: "subscriptions",
                table: "Subscriptions");
        }
    }
}
