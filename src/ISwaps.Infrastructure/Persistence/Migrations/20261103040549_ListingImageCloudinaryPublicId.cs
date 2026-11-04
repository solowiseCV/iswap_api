using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISwaps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingImageCloudinaryPublicId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublicId",
                table: "ListingImages",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ListingImages_PublicId",
                table: "ListingImages",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ListingImages_PublicId",
                table: "ListingImages");

            migrationBuilder.DropColumn(
                name: "PublicId",
                table: "ListingImages");
        }
    }
}
