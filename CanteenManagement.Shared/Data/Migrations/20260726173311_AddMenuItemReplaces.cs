using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CanteenManagement.Shared.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMenuItemReplaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "replaces_item_id",
                table: "menu_item",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_menu_item_replaces_item_id",
                table: "menu_item",
                column: "replaces_item_id");

            migrationBuilder.AddForeignKey(
                name: "FK_menu_item_menu_item_replaces_item_id",
                table: "menu_item",
                column: "replaces_item_id",
                principalTable: "menu_item",
                principalColumn: "item_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_menu_item_menu_item_replaces_item_id",
                table: "menu_item");

            migrationBuilder.DropIndex(
                name: "IX_menu_item_replaces_item_id",
                table: "menu_item");

            migrationBuilder.DropColumn(
                name: "replaces_item_id",
                table: "menu_item");
        }
    }
}
