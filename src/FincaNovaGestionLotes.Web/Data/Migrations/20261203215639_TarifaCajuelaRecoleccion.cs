using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FincaNovaGestionLotes.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TarifaCajuelaRecoleccion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TarifaCajuela",
                table: "Recolecciones",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoPago",
                table: "Recolecciones",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                computedColumnSql: "[Cajuelas] * [TarifaCajuela]",
                stored: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Recolecciones_Tarifa",
                table: "Recolecciones",
                sql: "[TarifaCajuela] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Recolecciones_Tarifa",
                table: "Recolecciones");

            migrationBuilder.DropColumn(
                name: "MontoPago",
                table: "Recolecciones");

            migrationBuilder.DropColumn(
                name: "TarifaCajuela",
                table: "Recolecciones");
        }
    }
}
