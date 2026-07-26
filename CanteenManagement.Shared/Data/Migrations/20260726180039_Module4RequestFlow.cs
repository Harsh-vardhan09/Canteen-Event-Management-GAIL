using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CanteenManagement.Shared.Data.Migrations
{
    /// <inheritdoc />
    public partial class Module4RequestFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_request_approval_app_user_actor_user_id",
                table: "request_approval");

            migrationBuilder.AlterColumn<int>(
                name: "actor_user_id",
                table: "request_approval",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.CreateTable(
                name: "request_sequence",
                columns: table => new
                {
                    date_key = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    last_seq = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_request_sequence", x => x.date_key);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddForeignKey(
                name: "FK_request_approval_app_user_actor_user_id",
                table: "request_approval",
                column: "actor_user_id",
                principalTable: "app_user",
                principalColumn: "user_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_request_approval_app_user_actor_user_id",
                table: "request_approval");

            migrationBuilder.DropTable(
                name: "request_sequence");

            migrationBuilder.AlterColumn<int>(
                name: "actor_user_id",
                table: "request_approval",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_request_approval_app_user_actor_user_id",
                table: "request_approval",
                column: "actor_user_id",
                principalTable: "app_user",
                principalColumn: "user_id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
