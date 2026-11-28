using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediGuard.Migrations
{
    /// <inheritdoc />
    public partial class AddStorefrontMedicineLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MedicineId",
                table: "storefront_products",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_storefront_products_MedicineId",
                table: "storefront_products",
                column: "MedicineId");

            migrationBuilder.AddForeignKey(
                name: "FK_storefront_products_medicines_MedicineId",
                table: "storefront_products",
                column: "MedicineId",
                principalTable: "medicines",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_storefront_products_medicines_MedicineId",
                table: "storefront_products");

            migrationBuilder.DropIndex(
                name: "IX_storefront_products_MedicineId",
                table: "storefront_products");

            migrationBuilder.DropColumn(
                name: "MedicineId",
                table: "storefront_products");
        }
    }
}
