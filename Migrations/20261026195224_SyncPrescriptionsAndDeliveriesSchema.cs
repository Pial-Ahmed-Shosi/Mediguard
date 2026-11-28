using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediGuard.Migrations
{
    /// <inheritdoc />
    public partial class SyncPrescriptionsAndDeliveriesSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_deliveries_AspNetUsers_DeliverymanId",
                table: "deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_deliveries_orders_OrderId",
                table: "deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_AspNetUsers_CustomerId",
                table: "prescriptions");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_AspNetUsers_VerifiedById",
                table: "prescriptions");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_Pharmacies_PharmacyId",
                table: "prescriptions");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_orders_OrderId",
                table: "prescriptions");

            migrationBuilder.DropIndex(
                name: "IX_prescriptions_PharmacyId",
                table: "prescriptions");

            migrationBuilder.DropIndex(
                name: "IX_deliveries_DeliverymanId",
                table: "deliveries");

            migrationBuilder.RenameColumn(
                name: "Status",
                table: "prescriptions",
                newName: "status");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "prescriptions",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "VerifiedById",
                table: "prescriptions",
                newName: "verified_by");

            migrationBuilder.RenameColumn(
                name: "RejectionReason",
                table: "prescriptions",
                newName: "rejection_reason");

            migrationBuilder.RenameColumn(
                name: "PharmacyId",
                table: "prescriptions",
                newName: "pharmacy_id");

            migrationBuilder.RenameColumn(
                name: "OrderId",
                table: "prescriptions",
                newName: "order_id");

            migrationBuilder.RenameColumn(
                name: "FileType",
                table: "prescriptions",
                newName: "file_type");

            migrationBuilder.RenameColumn(
                name: "FilePath",
                table: "prescriptions",
                newName: "file_path");

            migrationBuilder.RenameColumn(
                name: "CustomerId",
                table: "prescriptions",
                newName: "customer_id");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "prescriptions",
                newName: "created_at");

            migrationBuilder.RenameIndex(
                name: "IX_prescriptions_VerifiedById",
                table: "prescriptions",
                newName: "IX_prescriptions_verified_by");

            migrationBuilder.RenameIndex(
                name: "IX_prescriptions_OrderId",
                table: "prescriptions",
                newName: "idx_prescriptions_order");

            migrationBuilder.RenameIndex(
                name: "IX_prescriptions_CustomerId",
                table: "prescriptions",
                newName: "IX_prescriptions_customer_id");

            migrationBuilder.RenameColumn(
                name: "Status",
                table: "deliveries",
                newName: "status");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "deliveries",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "OrderId",
                table: "deliveries",
                newName: "order_id");

            migrationBuilder.RenameColumn(
                name: "DeliverymanId",
                table: "deliveries",
                newName: "deliveryman_id");

            migrationBuilder.RenameColumn(
                name: "DeliveryType",
                table: "deliveries",
                newName: "delivery_type");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "deliveries",
                newName: "created_at");

            migrationBuilder.RenameColumn(
                name: "CompletedAt",
                table: "deliveries",
                newName: "completed_at");

            migrationBuilder.RenameColumn(
                name: "CancellationReason",
                table: "deliveries",
                newName: "cancellation_reason");

            migrationBuilder.RenameColumn(
                name: "AssignedAt",
                table: "deliveries",
                newName: "assigned_at");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "prescriptions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "PENDING",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldDefaultValue: "PENDING");

            migrationBuilder.AlterColumn<string>(
                name: "verified_by",
                table: "prescriptions",
                type: "character varying(450)",
                maxLength: 450,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "pharmacy_id",
                table: "prescriptions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "file_type",
                table: "prescriptions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "jpg",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldDefaultValue: "jpg");

            migrationBuilder.AlterColumn<string>(
                name: "file_path",
                table: "prescriptions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500);

            migrationBuilder.AddColumn<string>(
                name: "notes",
                table: "prescriptions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "prescriptions",
                type: "TIMESTAMPTZ",
                nullable: false,
                defaultValueSql: "NOW()");

            migrationBuilder.AddColumn<DateTime>(
                name: "verified_at",
                table: "prescriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "deliveries",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "PENDING",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldDefaultValue: "PENDING");

            migrationBuilder.AlterColumn<string>(
                name: "deliveryman_id",
                table: "deliveries",
                type: "character varying(450)",
                maxLength: 450,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<DateTime>(
                name: "created_at",
                table: "deliveries",
                type: "TIMESTAMPTZ",
                nullable: false,
                defaultValueSql: "NOW()",
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone");

            migrationBuilder.AlterColumn<DateTime>(
                name: "assigned_at",
                table: "deliveries",
                type: "TIMESTAMPTZ",
                nullable: true,
                defaultValueSql: "NOW()",
                oldClrType: typeof(DateTime),
                oldType: "TIMESTAMPTZ",
                oldDefaultValueSql: "NOW()");

            migrationBuilder.AddColumn<string>(
                name: "delivery_address",
                table: "deliveries",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pharmacy_id",
                table: "deliveries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "recipient_name",
                table: "deliveries",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recipient_phone",
                table: "deliveries",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "deliveries",
                type: "TIMESTAMPTZ",
                nullable: false,
                defaultValueSql: "NOW()");

            migrationBuilder.CreateIndex(
                name: "idx_prescriptions_pharmacy_status",
                table: "prescriptions",
                columns: new[] { "pharmacy_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_deliveries_deliveryman_status",
                table: "deliveries",
                columns: new[] { "deliveryman_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_deliveries_pharmacy_status",
                table: "deliveries",
                columns: new[] { "pharmacy_id", "status" });

            migrationBuilder.AddForeignKey(
                name: "FK_deliveries_AspNetUsers_deliveryman_id",
                table: "deliveries",
                column: "deliveryman_id",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_deliveries_Pharmacies_pharmacy_id",
                table: "deliveries",
                column: "pharmacy_id",
                principalTable: "Pharmacies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_deliveries_orders_order_id",
                table: "deliveries",
                column: "order_id",
                principalTable: "orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_AspNetUsers_customer_id",
                table: "prescriptions",
                column: "customer_id",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_AspNetUsers_verified_by",
                table: "prescriptions",
                column: "verified_by",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_Pharmacies_pharmacy_id",
                table: "prescriptions",
                column: "pharmacy_id",
                principalTable: "Pharmacies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_orders_order_id",
                table: "prescriptions",
                column: "order_id",
                principalTable: "orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_deliveries_AspNetUsers_deliveryman_id",
                table: "deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_deliveries_Pharmacies_pharmacy_id",
                table: "deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_deliveries_orders_order_id",
                table: "deliveries");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_AspNetUsers_customer_id",
                table: "prescriptions");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_AspNetUsers_verified_by",
                table: "prescriptions");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_Pharmacies_pharmacy_id",
                table: "prescriptions");

            migrationBuilder.DropForeignKey(
                name: "FK_prescriptions_orders_order_id",
                table: "prescriptions");

            migrationBuilder.DropIndex(
                name: "idx_prescriptions_pharmacy_status",
                table: "prescriptions");

            migrationBuilder.DropIndex(
                name: "idx_deliveries_deliveryman_status",
                table: "deliveries");

            migrationBuilder.DropIndex(
                name: "idx_deliveries_pharmacy_status",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "notes",
                table: "prescriptions");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "prescriptions");

            migrationBuilder.DropColumn(
                name: "verified_at",
                table: "prescriptions");

            migrationBuilder.DropColumn(
                name: "delivery_address",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "pharmacy_id",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "recipient_name",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "recipient_phone",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "deliveries");

            migrationBuilder.RenameColumn(
                name: "status",
                table: "prescriptions",
                newName: "Status");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "prescriptions",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "verified_by",
                table: "prescriptions",
                newName: "VerifiedById");

            migrationBuilder.RenameColumn(
                name: "rejection_reason",
                table: "prescriptions",
                newName: "RejectionReason");

            migrationBuilder.RenameColumn(
                name: "pharmacy_id",
                table: "prescriptions",
                newName: "PharmacyId");

            migrationBuilder.RenameColumn(
                name: "order_id",
                table: "prescriptions",
                newName: "OrderId");

            migrationBuilder.RenameColumn(
                name: "file_type",
                table: "prescriptions",
                newName: "FileType");

            migrationBuilder.RenameColumn(
                name: "file_path",
                table: "prescriptions",
                newName: "FilePath");

            migrationBuilder.RenameColumn(
                name: "customer_id",
                table: "prescriptions",
                newName: "CustomerId");

            migrationBuilder.RenameColumn(
                name: "created_at",
                table: "prescriptions",
                newName: "CreatedAt");

            migrationBuilder.RenameIndex(
                name: "IX_prescriptions_verified_by",
                table: "prescriptions",
                newName: "IX_prescriptions_VerifiedById");

            migrationBuilder.RenameIndex(
                name: "IX_prescriptions_customer_id",
                table: "prescriptions",
                newName: "IX_prescriptions_CustomerId");

            migrationBuilder.RenameIndex(
                name: "idx_prescriptions_order",
                table: "prescriptions",
                newName: "IX_prescriptions_OrderId");

            migrationBuilder.RenameColumn(
                name: "status",
                table: "deliveries",
                newName: "Status");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "deliveries",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "order_id",
                table: "deliveries",
                newName: "OrderId");

            migrationBuilder.RenameColumn(
                name: "deliveryman_id",
                table: "deliveries",
                newName: "DeliverymanId");

            migrationBuilder.RenameColumn(
                name: "delivery_type",
                table: "deliveries",
                newName: "DeliveryType");

            migrationBuilder.RenameColumn(
                name: "created_at",
                table: "deliveries",
                newName: "CreatedAt");

            migrationBuilder.RenameColumn(
                name: "completed_at",
                table: "deliveries",
                newName: "CompletedAt");

            migrationBuilder.RenameColumn(
                name: "cancellation_reason",
                table: "deliveries",
                newName: "CancellationReason");

            migrationBuilder.RenameColumn(
                name: "assigned_at",
                table: "deliveries",
                newName: "AssignedAt");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "prescriptions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "PENDING",
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldDefaultValue: "PENDING");

            migrationBuilder.AlterColumn<string>(
                name: "VerifiedById",
                table: "prescriptions",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(450)",
                oldMaxLength: 450,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "PharmacyId",
                table: "prescriptions",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "FileType",
                table: "prescriptions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "jpg",
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldDefaultValue: "jpg");

            migrationBuilder.AlterColumn<string>(
                name: "FilePath",
                table: "prescriptions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000);

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "deliveries",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "PENDING",
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldDefaultValue: "PENDING");

            migrationBuilder.AlterColumn<string>(
                name: "DeliverymanId",
                table: "deliveries",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(450)",
                oldMaxLength: 450,
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "CreatedAt",
                table: "deliveries",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "TIMESTAMPTZ",
                oldDefaultValueSql: "NOW()");

            migrationBuilder.AlterColumn<DateTime>(
                name: "AssignedAt",
                table: "deliveries",
                type: "TIMESTAMPTZ",
                nullable: false,
                defaultValueSql: "NOW()",
                oldClrType: typeof(DateTime),
                oldType: "TIMESTAMPTZ",
                oldNullable: true,
                oldDefaultValueSql: "NOW()");

            migrationBuilder.CreateIndex(
                name: "IX_prescriptions_PharmacyId",
                table: "prescriptions",
                column: "PharmacyId");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_DeliverymanId",
                table: "deliveries",
                column: "DeliverymanId");

            migrationBuilder.AddForeignKey(
                name: "FK_deliveries_AspNetUsers_DeliverymanId",
                table: "deliveries",
                column: "DeliverymanId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_deliveries_orders_OrderId",
                table: "deliveries",
                column: "OrderId",
                principalTable: "orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_AspNetUsers_CustomerId",
                table: "prescriptions",
                column: "CustomerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_AspNetUsers_VerifiedById",
                table: "prescriptions",
                column: "VerifiedById",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_Pharmacies_PharmacyId",
                table: "prescriptions",
                column: "PharmacyId",
                principalTable: "Pharmacies",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_prescriptions_orders_OrderId",
                table: "prescriptions",
                column: "OrderId",
                principalTable: "orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
