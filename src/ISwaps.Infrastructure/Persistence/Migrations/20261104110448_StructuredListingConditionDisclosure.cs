using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISwaps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StructuredListingConditionDisclosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConditionDisclosure",
                table: "Listings",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{\"faultStatus\":\"NotFullyChecked\",\"faults\":[],\"repairHistoryStatus\":\"Unknown\",\"repairs\":[],\"includedAccessories\":[],\"otherAccessoryNotes\":null}'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConditionDisclosure",
                table: "Listings");
        }
    }
}
