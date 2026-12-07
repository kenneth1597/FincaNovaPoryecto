using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FincaNovaGestionLotes.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AnulacionGastosVentas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Anulado",
                table: "Ventas",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "AnuladoPor",
                table: "Ventas",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAnulacion",
                table: "Ventas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAnulacion",
                table: "Ventas",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Anulado",
                table: "Gastos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "AnuladoPor",
                table: "Gastos",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAnulacion",
                table: "Gastos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAnulacion",
                table: "Gastos",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Ventas_Anulacion",
                table: "Ventas",
                sql: "[Anulado] = 0 OR ([MotivoAnulacion] IS NOT NULL AND [MotivoAnulacion] <> '')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gastos_Anulacion",
                table: "Gastos",
                sql: "[Anulado] = 0 OR ([MotivoAnulacion] IS NOT NULL AND [MotivoAnulacion] <> '')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Ventas_Anulacion",
                table: "Ventas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Gastos_Anulacion",
                table: "Gastos");

            migrationBuilder.DropColumn(
                name: "Anulado",
                table: "Ventas");

            migrationBuilder.DropColumn(
                name: "AnuladoPor",
                table: "Ventas");

            migrationBuilder.DropColumn(
                name: "FechaAnulacion",
                table: "Ventas");

            migrationBuilder.DropColumn(
                name: "MotivoAnulacion",
                table: "Ventas");

            migrationBuilder.DropColumn(
                name: "Anulado",
                table: "Gastos");

            migrationBuilder.DropColumn(
                name: "AnuladoPor",
                table: "Gastos");

            migrationBuilder.DropColumn(
                name: "FechaAnulacion",
                table: "Gastos");

            migrationBuilder.DropColumn(
                name: "MotivoAnulacion",
                table: "Gastos");
        }
    }
}
