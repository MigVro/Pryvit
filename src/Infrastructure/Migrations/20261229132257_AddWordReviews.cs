using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWordReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WordReviews",
                columns: table => new
                {
                    WordId = table.Column<int>(type: "int", nullable: false),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    Box = table.Column<int>(type: "int", nullable: false),
                    DueAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WordReviews", x => new { x.WordId, x.Direction });
                    table.ForeignKey(
                        name: "FK_WordReviews_Words_WordId",
                        column: x => x.WordId,
                        principalTable: "Words",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Progress so far counts for all four directions; a word never reviewed needs no rows.
            migrationBuilder.Sql("""
                INSERT INTO WordReviews (WordId, Direction, Box, DueAt)
                SELECT w.Id, d.Direction, w.ReviewBox, w.DueAt
                FROM Words w
                CROSS JOIN (VALUES (0), (1), (2), (3)) AS d(Direction)
                WHERE w.ReviewBox > 0 OR w.DueAt IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WordReviews");
        }
    }
}
