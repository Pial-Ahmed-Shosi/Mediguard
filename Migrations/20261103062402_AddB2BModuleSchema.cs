using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediGuard.Migrations
{
    /// <inheritdoc />
    public partial class AddB2BModuleSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill defaultValue: existing pharmacies start life explicitly as "NONE".
            migrationBuilder.AddColumn<string>(
                name: "B2BStatus",
                table: "Pharmacies",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<DateTime>(
                name: "B2BRequestedAt",
                table: "Pharmacies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BusinessRegistrationNumber",
                table: "Pharmacies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsB2BEnabled",
                table: "Pharmacies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsB2BRequested",
                table: "Pharmacies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "WebhookUrl",
                table: "Pharmacies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "pharmacy_api_keys",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    pharmacy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_prefix = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    api_key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pharmacy_api_keys", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pharmacy_api_keys_Pharmacies_pharmacy_id",
                        column: x => x.pharmacy_id,
                        principalTable: "Pharmacies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_pharmacies_b2b_status",
                table: "Pharmacies",
                column: "B2BStatus");

            migrationBuilder.CreateIndex(
                name: "idx_pharmacy_api_keys_hash",
                table: "pharmacy_api_keys",
                column: "api_key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_pharmacy_api_keys_pharmacy_active",
                table: "pharmacy_api_keys",
                columns: new[] { "pharmacy_id", "is_active" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pharmacy_api_keys");

            migrationBuilder.DropIndex(
                name: "idx_pharmacies_b2b_status",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "B2BRequestedAt",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "B2BStatus",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "BusinessRegistrationNumber",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "IsB2BEnabled",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "IsB2BRequested",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "WebhookUrl",
                table: "Pharmacies");
        }
    }
}
