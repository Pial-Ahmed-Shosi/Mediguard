using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediGuard.Migrations
{
    /// <inheritdoc />
    public partial class AllowPosCashPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_payments_payment_method",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_payments_status",
                table: "payments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_payments_payment_method",
                table: "payments",
                sql: "\"PaymentMethod\" IN ('CARD', 'WALLET', 'BANK', 'CASH')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_payments_status",
                table: "payments",
                sql: "\"Status\" IN ('PENDING', 'SUCCESS', 'FAILED', 'PAID')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_payments_payment_method",
                table: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_payments_status",
                table: "payments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_payments_payment_method",
                table: "payments",
                sql: "\"PaymentMethod\" IN ('CARD', 'WALLET', 'BANK')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_payments_status",
                table: "payments",
                sql: "\"Status\" IN ('PENDING', 'SUCCESS', 'FAILED')");
        }
    }
}
