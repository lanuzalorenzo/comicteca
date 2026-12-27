using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comicteca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProcedenciaExternas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConflictosSincronizacion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AliasFuente = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    IdentificadorExterno = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    UrlOrigen = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    Tipo = table.Column<int>(type: "INTEGER", nullable: false),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    FichaBibliotecaId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CandidatosIds = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    Coleccion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Titulo = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Editorial = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Numero = table.Column<int>(type: "INTEGER", nullable: true),
                    Edicion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CodigoEan = table.Column<string>(type: "TEXT", maxLength: 13, nullable: true),
                    Huella = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    FechaDeteccionUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FechaResolucionUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AccionResolucion = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConflictosSincronizacion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConflictosSincronizacion_FichasBiblioteca_FichaBibliotecaId",
                        column: x => x.FichaBibliotecaId,
                        principalTable: "FichasBiblioteca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "CorreccionesLocales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FichaBibliotecaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TituloMarcado = table.Column<bool>(type: "INTEGER", nullable: false),
                    Titulo = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ColeccionMarcada = table.Column<bool>(type: "INTEGER", nullable: false),
                    Coleccion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    EditorialMarcada = table.Column<bool>(type: "INTEGER", nullable: false),
                    Editorial = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    NumeroMarcado = table.Column<bool>(type: "INTEGER", nullable: false),
                    Numero = table.Column<int>(type: "INTEGER", nullable: true),
                    EdicionMarcada = table.Column<bool>(type: "INTEGER", nullable: false),
                    Edicion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CodigoMarcado = table.Column<bool>(type: "INTEGER", nullable: false),
                    CodigoEan = table.Column<string>(type: "TEXT", maxLength: 13, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorreccionesLocales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CorreccionesLocales_FichasBiblioteca_FichaBibliotecaId",
                        column: x => x.FichaBibliotecaId,
                        principalTable: "FichasBiblioteca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EjecucionesSincronizacion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AliasFuente = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    FechaInicioUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FechaFinUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    Leidos = table.Column<int>(type: "INTEGER", nullable: false),
                    Nuevas = table.Column<int>(type: "INTEGER", nullable: false),
                    Actualizadas = table.Column<int>(type: "INTEGER", nullable: false),
                    ConflictosCreados = table.Column<int>(type: "INTEGER", nullable: false),
                    Obsoletos = table.Column<int>(type: "INTEGER", nullable: false),
                    Invalidos = table.Column<int>(type: "INTEGER", nullable: false),
                    MensajeError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EjecucionesSincronizacion", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FuentesCatalogo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Alias = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Formato = table.Column<int>(type: "INTEGER", nullable: false),
                    Activa = table.Column<bool>(type: "INTEGER", nullable: false),
                    UltimaSincronizacionUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    UltimaSincronizacionCorrectaUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    UltimoEstado = table.Column<int>(type: "INTEGER", nullable: false),
                    UltimoError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuentesCatalogo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MapeosExternos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FichaBibliotecaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AliasFuente = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    IdentificadorExterno = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    UrlOrigen = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    FechaConsultaUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Huella = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Obsoleta = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MapeosExternos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MapeosExternos_FichasBiblioteca_FichaBibliotecaId",
                        column: x => x.FichaBibliotecaId,
                        principalTable: "FichasBiblioteca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConflictosSincronizacion_AliasFuente_IdentificadorExterno_Estado",
                table: "ConflictosSincronizacion",
                columns: new[] { "AliasFuente", "IdentificadorExterno", "Estado" });

            migrationBuilder.CreateIndex(
                name: "IX_ConflictosSincronizacion_FichaBibliotecaId",
                table: "ConflictosSincronizacion",
                column: "FichaBibliotecaId");

            migrationBuilder.CreateIndex(
                name: "IX_CorreccionesLocales_FichaBibliotecaId",
                table: "CorreccionesLocales",
                column: "FichaBibliotecaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EjecucionesSincronizacion_AliasFuente_FechaInicioUtc",
                table: "EjecucionesSincronizacion",
                columns: new[] { "AliasFuente", "FechaInicioUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FuentesCatalogo_Alias",
                table: "FuentesCatalogo",
                column: "Alias",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MapeosExternos_AliasFuente_IdentificadorExterno",
                table: "MapeosExternos",
                columns: new[] { "AliasFuente", "IdentificadorExterno" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MapeosExternos_FichaBibliotecaId",
                table: "MapeosExternos",
                column: "FichaBibliotecaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConflictosSincronizacion");

            migrationBuilder.DropTable(
                name: "CorreccionesLocales");

            migrationBuilder.DropTable(
                name: "EjecucionesSincronizacion");

            migrationBuilder.DropTable(
                name: "FuentesCatalogo");

            migrationBuilder.DropTable(
                name: "MapeosExternos");
        }
    }
}
