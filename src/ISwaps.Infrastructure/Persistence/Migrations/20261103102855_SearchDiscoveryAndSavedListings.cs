using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISwaps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SearchDiscoveryAndSavedListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SavedListings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ListingId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedListings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavedListings_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SavedListings_Listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "Listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status_AskingPriceKobo",
                table: "Listings",
                columns: new[] { "Status", "AskingPriceKobo" });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status_Condition_Storage",
                table: "Listings",
                columns: new[] { "Status", "Condition", "Storage" });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status_ExpiresAt_PublishedAt_Id",
                table: "Listings",
                columns: new[] { "Status", "ExpiresAt", "PublishedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status_Intent_PublishedAt",
                table: "Listings",
                columns: new[] { "Status", "Intent", "PublishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Listings_Status_State_City_PublishedAt",
                table: "Listings",
                columns: new[] { "Status", "State", "City", "PublishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SavedListings_ListingId",
                table: "SavedListings",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_SavedListings_UserId_CreatedAt",
                table: "SavedListings",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_SavedListings_UserId_ListingId",
                table: "SavedListings",
                columns: new[] { "UserId", "ListingId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SavedListings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_Status_AskingPriceKobo",
                table: "Listings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_Status_Condition_Storage",
                table: "Listings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_Status_ExpiresAt_PublishedAt_Id",
                table: "Listings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_Status_Intent_PublishedAt",
                table: "Listings");

            migrationBuilder.DropIndex(
                name: "IX_Listings_Status_State_City_PublishedAt",
                table: "Listings");
        }
    }
}
