using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hotel_Management_System_Backend_dotNet.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffDepartmentRoleConnectivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefaultRole",
                table: "Designations",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Staff");

            migrationBuilder.AddColumn<string>(
                name: "DefaultShift",
                table: "Designations",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Designations",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "HeadStaffId",
                table: "Departments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScopeKey",
                table: "Departments",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "General");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_HeadStaffId",
                table: "Departments",
                column: "HeadStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_ScopeKey",
                table: "Departments",
                column: "ScopeKey");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_StaffMembers_HeadStaffId",
                table: "Departments",
                column: "HeadStaffId",
                principalTable: "StaffMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Departments_StaffMembers_HeadStaffId",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_HeadStaffId",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Departments_ScopeKey",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "DefaultRole",
                table: "Designations");

            migrationBuilder.DropColumn(
                name: "DefaultShift",
                table: "Designations");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Designations");

            migrationBuilder.DropColumn(
                name: "HeadStaffId",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "ScopeKey",
                table: "Departments");
        }
    }
}
