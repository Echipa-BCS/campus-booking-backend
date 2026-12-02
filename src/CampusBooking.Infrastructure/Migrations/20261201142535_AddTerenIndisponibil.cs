using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CampusBooking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTerenIndisponibil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "terenuri_indisponibile",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    teren_id = table.Column<int>(type: "int", nullable: false),
                    data_start = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    data_end = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    motiv = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_by_admin_id = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_terenuri_indisponibile", x => x.id);
                    table.ForeignKey(
                        name: "FK_terenuri_indisponibile_terenuri_teren_id",
                        column: x => x.teren_id,
                        principalTable: "terenuri",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_terenuri_indisponibile_utilizatori_created_by_admin_id",
                        column: x => x.created_by_admin_id,
                        principalTable: "utilizatori",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_terenuri_indisponibile_created_by_admin_id",
                table: "terenuri_indisponibile",
                column: "created_by_admin_id");

            migrationBuilder.CreateIndex(
                name: "IX_terenuri_indisponibile_teren_id",
                table: "terenuri_indisponibile",
                column: "teren_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "terenuri_indisponibile");
        }
    }
}
