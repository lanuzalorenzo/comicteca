using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Comicteca.Infrastructure.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class BibliotecaYCuarentena : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Numero",
                table: "Tomos",
                newName: "NumeroHeredado");

            migrationBuilder.RenameColumn(
                name: "Edicion",
                table: "Tomos",
                newName: "EdicionHeredada");

            migrationBuilder.RenameIndex(
                name: "IX_Tomos_SerieId_Numero",
                table: "Tomos",
                newName: "IX_Tomos_SerieId_NumeroHeredado");

            migrationBuilder.AddColumn<string>(
                name: "Codigo",
                table: "Tomos",
                type: "nvarchar(13)",
                maxLength: 13,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FichaBibliotecaId",
                table: "Tomos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ColeccionesBiblioteca",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ColeccionesBiblioteca", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Cuarentena",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Serie = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Editorial = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Numero = table.Column<int>(type: "int", nullable: true),
                    Edicion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cuarentena", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ObrasBiblioteca",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ColeccionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObrasBiblioteca", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObrasBiblioteca_ColeccionesBiblioteca_ColeccionId",
                        column: x => x.ColeccionId,
                        principalTable: "ColeccionesBiblioteca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FichasBiblioteca",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObraId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Editorial = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Numero = table.Column<int>(type: "int", nullable: true),
                    Edicion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CodigoEan = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: true),
                    EdicionNormalizada = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    EditorialNormalizada = table.Column<string>(type: "nvarchar(240)", maxLength: 240, nullable: false),
                    NumeroNormalizado = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FichasBiblioteca", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FichasBiblioteca_ObrasBiblioteca_ObraId",
                        column: x => x.ObraId,
                        principalTable: "ObrasBiblioteca",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tomos_Codigo",
                table: "Tomos",
                column: "Codigo",
                unique: true,
                filter: "[Codigo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Tomos_FichaBibliotecaId",
                table: "Tomos",
                column: "FichaBibliotecaId",
                unique: true,
                filter: "[FichaBibliotecaId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FichasBiblioteca_CodigoEan",
                table: "FichasBiblioteca",
                column: "CodigoEan",
                unique: true,
                filter: "[CodigoEan] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FichasBiblioteca_ObraId_EditorialNormalizada_NumeroNormalizado_EdicionNormalizada",
                table: "FichasBiblioteca",
                columns: new[] { "ObraId", "EditorialNormalizada", "NumeroNormalizado", "EdicionNormalizada" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ObrasBiblioteca_ColeccionId",
                table: "ObrasBiblioteca",
                column: "ColeccionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tomos_FichasBiblioteca_FichaBibliotecaId",
                table: "Tomos",
                column: "FichaBibliotecaId",
                principalTable: "FichasBiblioteca",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tomos_FichasBiblioteca_FichaBibliotecaId",
                table: "Tomos");

            migrationBuilder.DropTable(
                name: "Cuarentena");

            migrationBuilder.DropTable(
                name: "FichasBiblioteca");

            migrationBuilder.DropTable(
                name: "ObrasBiblioteca");

            migrationBuilder.DropTable(
                name: "ColeccionesBiblioteca");

            migrationBuilder.DropIndex(
                name: "IX_Tomos_Codigo",
                table: "Tomos");

            migrationBuilder.DropIndex(
                name: "IX_Tomos_FichaBibliotecaId",
                table: "Tomos");

            migrationBuilder.DropColumn(
                name: "Codigo",
                table: "Tomos");

            migrationBuilder.DropColumn(
                name: "FichaBibliotecaId",
                table: "Tomos");

            migrationBuilder.RenameColumn(
                name: "NumeroHeredado",
                table: "Tomos",
                newName: "Numero");

            migrationBuilder.RenameColumn(
                name: "EdicionHeredada",
                table: "Tomos",
                newName: "Edicion");

            migrationBuilder.RenameIndex(
                name: "IX_Tomos_SerieId_NumeroHeredado",
                table: "Tomos",
                newName: "IX_Tomos_SerieId_Numero");
        }
    }
}
