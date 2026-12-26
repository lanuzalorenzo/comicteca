using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comicteca.Infrastructure.SqlServer.Migrations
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
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CuentaId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    FichaBibliotecaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tengo = table.Column<bool>(type: "bit", nullable: false),
                    Leido = table.Column<bool>(type: "bit", nullable: false)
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
                INSERT INTO [AsociacionesCuenta] ([Id], [CuentaId], [FichaBibliotecaId], [Tengo], [Leido])
                SELECT NEWID(), 'cuenta-migrada', [FichaBibliotecaId], 1, 0
                FROM [Tomos]
                WHERE [FichaBibliotecaId] IS NOT NULL
                GROUP BY [FichaBibliotecaId];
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
