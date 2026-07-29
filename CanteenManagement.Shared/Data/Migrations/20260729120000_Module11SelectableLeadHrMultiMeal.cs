using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CanteenManagement.Shared.Data.Migrations
{
    /// <inheritdoc />
    public partial class Module11SelectableLeadHrMultiMeal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. New nullable request-level columns (selectable lead + designated HR).
            migrationBuilder.AddColumn<string>(
                name: "assigned_lead_emp_no",
                table: "event_request",
                type: "varchar(8)",
                maxLength: 8,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "lead_override_reason",
                table: "event_request",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "assigned_hr_emp_no",
                table: "event_request",
                type: "varchar(8)",
                maxLength: 8,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            // 2. Single-row workflow config table.
            migrationBuilder.CreateTable(
                name: "workflow_setting",
                columns: table => new
                {
                    setting_id = table.Column<int>(type: "int", nullable: false),
                    designated_hr_emp_no = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    backup_hr_emp_no = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    updated_by = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    updated_on = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_setting", x => x.setting_id);
                    table.ForeignKey(
                        name: "FK_workflow_setting_employee_designated_hr_emp_no",
                        column: x => x.designated_hr_emp_no,
                        principalTable: "employee",
                        principalColumn: "emp_no",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workflow_setting_employee_backup_hr_emp_no",
                        column: x => x.backup_hr_emp_no,
                        principalTable: "employee",
                        principalColumn: "emp_no",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workflow_setting_employee_updated_by",
                        column: x => x.updated_by,
                        principalTable: "employee",
                        principalColumn: "emp_no",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            // 3. Per-meal table (a request can hold several meals, each with its own serving time).
            migrationBuilder.CreateTable(
                name: "event_request_meal",
                columns: table => new
                {
                    request_meal_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    request_id = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    menu_id = table.Column<int>(type: "int", nullable: false),
                    serving_time = table.Column<TimeOnly>(type: "time(6)", nullable: false),
                    headcount = table.Column<int>(type: "int", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_request_meal", x => x.request_meal_id);
                    table.ForeignKey(
                        name: "FK_event_request_meal_event_request_request_id",
                        column: x => x.request_id,
                        principalTable: "event_request",
                        principalColumn: "request_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_event_request_meal_menu_menu_id",
                        column: x => x.menu_id,
                        principalTable: "menu",
                        principalColumn: "menu_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            // 4. Meal FK on items (added nullable, backfilled below, then made NOT NULL).
            migrationBuilder.AddColumn<int>(
                name: "request_meal_id",
                table: "event_request_item",
                type: "int",
                nullable: true);

            // ---- MANDATORY BACKFILL (runs before old columns are dropped) ----

            // Seed the single workflow-config row: designated HR receives requests.
            migrationBuilder.Sql(
                "INSERT INTO workflow_setting (setting_id, designated_hr_emp_no, backup_hr_emp_no, updated_by, updated_on) " +
                "VALUES (1, 'EMP002', NULL, 'EMP001', UTC_TIMESTAMP());");

            // Assign each existing request to its initiator's manager and the designated HR.
            migrationBuilder.Sql(
                "UPDATE event_request r JOIN employee e ON e.emp_no = r.initiator_emp_no " +
                "SET r.assigned_lead_emp_no = e.reports_to;");
            migrationBuilder.Sql(
                "UPDATE event_request SET assigned_hr_emp_no = " +
                "(SELECT designated_hr_emp_no FROM workflow_setting WHERE setting_id = 1);");

            // One meal per existing request, from the old request-level meal_type_menu_id + event_time.
            migrationBuilder.Sql(
                "INSERT INTO event_request_meal (request_id, menu_id, serving_time, headcount) " +
                "SELECT request_id, meal_type_menu_id, event_time, 1 FROM event_request;");

            // Repoint every item at its request's (only) meal.
            migrationBuilder.Sql(
                "UPDATE event_request_item i JOIN event_request_meal m ON m.request_id = i.request_id " +
                "SET i.request_meal_id = m.request_meal_id;");

            // ---- END BACKFILL ----

            migrationBuilder.AlterColumn<int>(
                name: "request_meal_id",
                table: "event_request_item",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            // Drop the now-redundant request-level meal columns.
            migrationBuilder.DropForeignKey(
                name: "FK_event_request_menu_meal_type_menu_id",
                table: "event_request");

            migrationBuilder.DropIndex(
                name: "IX_event_request_meal_type_menu_id",
                table: "event_request");

            migrationBuilder.DropColumn(
                name: "meal_type_menu_id",
                table: "event_request");

            migrationBuilder.DropColumn(
                name: "event_time",
                table: "event_request");

            // Indexes + FKs for the new relationships.
            migrationBuilder.CreateIndex(
                name: "IX_event_request_assigned_lead_emp_no",
                table: "event_request",
                column: "assigned_lead_emp_no");

            migrationBuilder.CreateIndex(
                name: "IX_event_request_assigned_hr_emp_no",
                table: "event_request",
                column: "assigned_hr_emp_no");

            migrationBuilder.AddForeignKey(
                name: "FK_event_request_employee_assigned_lead_emp_no",
                table: "event_request",
                column: "assigned_lead_emp_no",
                principalTable: "employee",
                principalColumn: "emp_no",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_event_request_employee_assigned_hr_emp_no",
                table: "event_request",
                column: "assigned_hr_emp_no",
                principalTable: "employee",
                principalColumn: "emp_no",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "IX_event_request_meal_menu_id",
                table: "event_request_meal",
                column: "menu_id");

            migrationBuilder.CreateIndex(
                name: "IX_event_request_meal_request_id_menu_id",
                table: "event_request_meal",
                columns: new[] { "request_id", "menu_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_event_request_item_request_meal_id",
                table: "event_request_item",
                column: "request_meal_id");

            migrationBuilder.AddForeignKey(
                name: "FK_event_request_item_event_request_meal_request_meal_id",
                table: "event_request_item",
                column: "request_meal_id",
                principalTable: "event_request_meal",
                principalColumn: "request_meal_id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_setting_backup_hr_emp_no",
                table: "workflow_setting",
                column: "backup_hr_emp_no");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_setting_designated_hr_emp_no",
                table: "workflow_setting",
                column: "designated_hr_emp_no");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_setting_updated_by",
                table: "workflow_setting",
                column: "updated_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Restore the old request-level columns.
            migrationBuilder.AddColumn<int>(
                name: "meal_type_menu_id",
                table: "event_request",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "event_time",
                table: "event_request",
                type: "time(6)",
                nullable: false,
                defaultValue: new TimeOnly(0, 0, 0));

            // Recover the first meal's menu + time back onto the request.
            migrationBuilder.Sql(
                "UPDATE event_request r JOIN (SELECT request_id, MIN(request_meal_id) AS mid FROM event_request_meal GROUP BY request_id) g " +
                "ON g.request_id = r.request_id JOIN event_request_meal m ON m.request_meal_id = g.mid " +
                "SET r.meal_type_menu_id = m.menu_id, r.event_time = m.serving_time;");

            migrationBuilder.DropForeignKey(
                name: "FK_event_request_item_event_request_meal_request_meal_id",
                table: "event_request_item");

            migrationBuilder.DropIndex(
                name: "IX_event_request_item_request_meal_id",
                table: "event_request_item");

            migrationBuilder.DropForeignKey(
                name: "FK_event_request_employee_assigned_hr_emp_no",
                table: "event_request");

            migrationBuilder.DropForeignKey(
                name: "FK_event_request_employee_assigned_lead_emp_no",
                table: "event_request");

            migrationBuilder.DropIndex(
                name: "IX_event_request_assigned_hr_emp_no",
                table: "event_request");

            migrationBuilder.DropIndex(
                name: "IX_event_request_assigned_lead_emp_no",
                table: "event_request");

            migrationBuilder.DropColumn(
                name: "request_meal_id",
                table: "event_request_item");

            migrationBuilder.DropColumn(
                name: "assigned_hr_emp_no",
                table: "event_request");

            migrationBuilder.DropColumn(
                name: "assigned_lead_emp_no",
                table: "event_request");

            migrationBuilder.DropColumn(
                name: "lead_override_reason",
                table: "event_request");

            migrationBuilder.DropTable(
                name: "event_request_meal");

            migrationBuilder.DropTable(
                name: "workflow_setting");

            migrationBuilder.CreateIndex(
                name: "IX_event_request_meal_type_menu_id",
                table: "event_request",
                column: "meal_type_menu_id");

            migrationBuilder.AddForeignKey(
                name: "FK_event_request_menu_meal_type_menu_id",
                table: "event_request",
                column: "meal_type_menu_id",
                principalTable: "menu",
                principalColumn: "menu_id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
