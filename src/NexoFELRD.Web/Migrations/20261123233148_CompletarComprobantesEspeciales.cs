using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexoFELRD.Web.Migrations
{
    /// <inheritdoc />
    public partial class CompletarComprobantesEspeciales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ConceptoRetencion",
                table: "FacturaDetalles",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoIsrRetenido",
                table: "FacturaDetalles",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoItbisRetenido",
                table: "FacturaDetalles",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TasaIsrRetencion",
                table: "FacturaDetalles",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "DatosComprobanteEspecial",
                columns: table => new
                {
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    PaisCodigo = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: true),
                    ResponsableGasto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    MotivoOperacion = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    FundamentoFiscal = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ReferenciaSoporte = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    FechaVencimientoSoporte = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeclaracionOperador = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RegistradoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TotalItbisRetenido = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalIsrRetenido = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MontoNetoPagar = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatosComprobanteEspecial", x => x.FacturaId);
                    table.ForeignKey(
                        name: "FK_DatosComprobanteEspecial_Facturas_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Facturas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DatosComprobanteEspecial");

            migrationBuilder.DropColumn(
                name: "ConceptoRetencion",
                table: "FacturaDetalles");

            migrationBuilder.DropColumn(
                name: "MontoIsrRetenido",
                table: "FacturaDetalles");

            migrationBuilder.DropColumn(
                name: "MontoItbisRetenido",
                table: "FacturaDetalles");

            migrationBuilder.DropColumn(
                name: "TasaIsrRetencion",
                table: "FacturaDetalles");
        }
    }
}
