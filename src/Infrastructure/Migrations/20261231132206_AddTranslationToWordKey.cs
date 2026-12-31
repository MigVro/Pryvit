using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTranslationToWordKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Words_OwnerId_Ukrainian",
                table: "Words");

            migrationBuilder.DropIndex(
                name: "IX_ImportedWords_OwnerId_Ukrainian",
                table: "ImportedWords");

            migrationBuilder.CreateIndex(
                name: "IX_Words_OwnerId_Ukrainian_Translation",
                table: "Words",
                columns: new[] { "OwnerId", "Ukrainian", "Translation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportedWords_OwnerId_Ukrainian_Translation",
                table: "ImportedWords",
                columns: new[] { "OwnerId", "Ukrainian", "Translation" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Words_OwnerId_Ukrainian_Translation",
                table: "Words");

            migrationBuilder.DropIndex(
                name: "IX_ImportedWords_OwnerId_Ukrainian_Translation",
                table: "ImportedWords");

            migrationBuilder.CreateIndex(
                name: "IX_Words_OwnerId_Ukrainian",
                table: "Words",
                columns: new[] { "OwnerId", "Ukrainian" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportedWords_OwnerId_Ukrainian",
                table: "ImportedWords",
                columns: new[] { "OwnerId", "Ukrainian" },
                unique: true);
        }
    }
}
