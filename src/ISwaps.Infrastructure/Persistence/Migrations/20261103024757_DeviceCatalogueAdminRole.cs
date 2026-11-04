using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISwaps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeviceCatalogueAdminRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "AspNetRoles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[] { new Guid("30000000-0000-0000-0000-000000000001"), "30000000-0000-0000-0000-000000000001", "Admin", "ADMIN" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: new Guid("30000000-0000-0000-0000-000000000001"));
        }
    }
}
