using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comicteca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AsociacionesCuenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsociacionesCuenta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CuentaId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    FichaBibliotecaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Tengo = table.Column<bool>(type: "INTEGER", nullable: false),
                    Leido = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsociacionesCuenta", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AsociacionesCuenta_FichasBiblioteca_FichaBibliotecaId",
                        column: x => x.FichaBibliotecaId,
                        principalTable: "FichasBiblioteca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsociacionesCuenta_CuentaId_FichaBibliotecaId",
                table: "AsociacionesCuenta",
                columns: new[] { "CuentaId", "FichaBibliotecaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsociacionesCuenta_FichaBibliotecaId",
                table: "AsociacionesCuenta",
                column: "FichaBibliotecaId");

            migrationBuilder.Sql(
                """
                INSERT INTO "AsociacionesCuenta" ("Id", "CuentaId", "FichaBibliotecaId", "Tengo", "Leido")
                SELECT
                    UPPER(
                        hex(randomblob(4)) || '-' ||
                        hex(randomblob(2)) || '-4' ||
                        substr(hex(randomblob(2)), 2) || '-' ||
                        substr('89AB', 1 + (abs(random()) % 4), 1) ||
                        substr(hex(randomblob(2)), 2) || '-' ||
                        hex(randomblob(6))),
                    'cuenta-migrada',
                    "FichaBibliotecaId",
                    1,
                    0
                FROM "Tomos"
                WHERE "FichaBibliotecaId" IS NOT NULL
                GROUP BY "FichaBibliotecaId";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsociacionesCuenta");
        }
    }
}
