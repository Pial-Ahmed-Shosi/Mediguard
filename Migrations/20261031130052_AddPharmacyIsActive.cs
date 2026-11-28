using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediGuard.Migrations
{
    /// <inheritdoc />
    public partial class AddPharmacyIsActive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Pharmacies",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Pharmacies");
        }
    }
}
