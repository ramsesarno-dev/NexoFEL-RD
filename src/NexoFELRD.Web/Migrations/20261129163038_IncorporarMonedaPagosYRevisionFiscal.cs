using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexoFELRD.Web.Migrations
{
    /// <inheritdoc />
    public partial class IncorporarMonedaPagosYRevisionFiscal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(name: "PrecioUnitarioMoneda", table: "FacturaDetalles", type: "decimal(20,4)", precision: 20, scale: 4, nullable: true);
            migrationBuilder.AddColumn<decimal>(name: "SubtotalMoneda", table: "FacturaDetalles", type: "decimal(18,2)", precision: 18, scale: 2, nullable: true);
            migrationBuilder.AddColumn<decimal>(name: "ItbisMoneda", table: "FacturaDetalles", type: "decimal(18,2)", precision: 18, scale: 2, nullable: true);
            migrationBuilder.AddColumn<bool>(
                name: "GestionPagos",
                table: "Facturas",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "ItbisMoneda",
                table: "Facturas",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Moneda",
                table: "Facturas",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "DOP");

            migrationBuilder.AddColumn<decimal>(
                name: "NoFacturableMoneda",
                table: "Facturas",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RevisionFiscalHistorica",
                table: "Facturas",
                type: "nvarchar(700)",
                maxLength: 700,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RevisionFiscalId",
                table: "Facturas",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SubtotalMoneda",
                table: "Facturas",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TasaCambioDop",
                table: "Facturas",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalMoneda",
                table: "Facturas",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PagosComprobantes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FacturaId = table.Column<int>(type: "int", nullable: false),
                    ClaveOperacion = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Huella = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FechaPago = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BrutoDop = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ItbisRetenidoDop = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsrRetenidoDop = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NetoDop = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Referencia = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    UsuarioId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RegistradoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AnuladoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsuarioAnulacion = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    MotivoAnulacion = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagosComprobantes", x => x.Id);
                    table.CheckConstraint("CK_Pago_Importes", "[BrutoDop] > 0 AND [ItbisRetenidoDop] >= 0 AND [IsrRetenidoDop] >= 0 AND [NetoDop] >= 0 AND [BrutoDop] = [NetoDop] + [ItbisRetenidoDop] + [IsrRetenidoDop]");
                    table.ForeignKey(
                        name: "FK_PagosComprobantes_Facturas_FacturaId",
                        column: x => x.FacturaId,
                        principalTable: "Facturas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RevisionesFiscales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TipoComprobante = table.Column<int>(type: "int", nullable: false),
                    IdentificacionContraparte = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NombreContraparte = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PaisCodigo = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: true),
                    Fundamento = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReferenciaSoporte = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    UrlFuente = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    VigenteDesde = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VigenteHasta = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TasaIsrAprobada = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    SoportePdf = table.Column<byte[]>(type: "varbinary(max)", nullable: true),
                    NombreSoporte = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Sha256Soporte = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    UsuarioSolicitante = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RegistradoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsuarioRevisor = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RevisadoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoDecision = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RevisionesFiscales", x => x.Id);
                    table.CheckConstraint("CK_Revision_TasaFechas", "([TasaIsrAprobada] IS NULL OR ([TasaIsrAprobada] >= 0 AND [TasaIsrAprobada] <= 100)) AND [VigenteHasta] >= [VigenteDesde] AND [Estado] IN (1,2,3)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Facturas_RevisionFiscalId",
                table: "Facturas",
                column: "RevisionFiscalId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Factura_MonedaTasa",
                table: "Facturas",
                sql: "[Moneda] IN ('DOP','USD','EUR') AND [TasaCambioDop] > 0 AND [TasaCambioDop] <= 1000000 AND ([Moneda] <> 'DOP' OR [TasaCambioDop] = 1)");

            migrationBuilder.CreateIndex(
                name: "IX_PagosComprobantes_ClaveOperacion",
                table: "PagosComprobantes",
                column: "ClaveOperacion",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PagosComprobantes_FacturaId",
                table: "PagosComprobantes",
                column: "FacturaId");

            migrationBuilder.AddForeignKey(
                name: "FK_Facturas_RevisionesFiscales_RevisionFiscalId",
                table: "Facturas",
                column: "RevisionFiscalId",
                principalTable: "RevisionesFiscales",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "PrecioUnitarioMoneda", table: "FacturaDetalles");
            migrationBuilder.DropColumn(name: "SubtotalMoneda", table: "FacturaDetalles");
            migrationBuilder.DropColumn(name: "ItbisMoneda", table: "FacturaDetalles");
            migrationBuilder.DropForeignKey(
                name: "FK_Facturas_RevisionesFiscales_RevisionFiscalId",
                table: "Facturas");

            migrationBuilder.DropTable(
                name: "PagosComprobantes");

            migrationBuilder.DropTable(
                name: "RevisionesFiscales");

            migrationBuilder.DropIndex(
                name: "IX_Facturas_RevisionFiscalId",
                table: "Facturas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Factura_MonedaTasa",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "GestionPagos",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "ItbisMoneda",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "Moneda",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "NoFacturableMoneda",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "RevisionFiscalHistorica",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "RevisionFiscalId",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "SubtotalMoneda",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "TasaCambioDop",
                table: "Facturas");

            migrationBuilder.DropColumn(
                name: "TotalMoneda",
                table: "Facturas");
        }
    }
}
