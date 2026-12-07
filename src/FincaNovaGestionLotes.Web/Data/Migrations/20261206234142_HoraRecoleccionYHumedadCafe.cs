using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FincaNovaGestionLotes.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class HoraRecoleccionYHumedadCafe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "Hora",
                table: "Recolecciones",
                type: "time(0)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HumedadPorcentaje",
                table: "PesosProcesado",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoResolucion",
                table: "AlertasStock",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PesoBaseKg",
                table: "PesosProcesado",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                computedColumnSql: "CAST([PesoKg] * (100 - COALESCE([HumedadPorcentaje], 11)) / 89 AS decimal(18,2))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "UX_Recolecciones_MismaEntrega",
                table: "Recolecciones",
                columns: new[] { "ColaboradorId", "Fecha", "Hora", "Cajuelas" },
                unique: true,
                filter: "[Eliminado] = 0 AND [Hora] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Recolecciones_MismaEntrega",
                table: "Recolecciones");

            migrationBuilder.DropColumn(
                name: "PesoBaseKg",
                table: "PesosProcesado");

            migrationBuilder.DropColumn(
                name: "Hora",
                table: "Recolecciones");

            migrationBuilder.DropColumn(
                name: "HumedadPorcentaje",
                table: "PesosProcesado");

            migrationBuilder.DropColumn(
                name: "MotivoResolucion",
                table: "AlertasStock");
        }
    }
}
