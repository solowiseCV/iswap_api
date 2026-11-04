using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISwaps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionAutoRenewal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoRenewEnabled",
                table: "Subscriptions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastPaymentFailedAt",
                table: "Subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaystackSubscriptionCode",
                table: "Subscriptions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedPaystackEmailToken",
                table: "Subscriptions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_PaystackSubscriptionCode",
                table: "Subscriptions",
                column: "PaystackSubscriptionCode",
                unique: true,
                filter: "\"PaystackSubscriptionCode\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Subscriptions_PaystackSubscriptionCode",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "AutoRenewEnabled",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "LastPaymentFailedAt",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "PaystackSubscriptionCode",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "ProtectedPaystackEmailToken",
                table: "Subscriptions");
        }
    }
}
