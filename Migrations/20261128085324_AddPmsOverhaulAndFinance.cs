using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hotel_Management_System_Backend_dotNet.Migrations
{
    /// <inheritdoc />
    public partial class AddPmsOverhaulAndFinance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BankAccountNumber",
                table: "StaffMembers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankName",
                table: "StaffMembers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankRoutingOrBranch",
                table: "StaffMembers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BonusAllowance",
                table: "StaffMembers",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Deductions",
                table: "StaffMembers",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastPaidAt",
                table: "StaffMembers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeavingDate",
                table: "StaffMembers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NationalId",
                table: "StaffMembers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "StaffMembers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "BankTransfer");

            migrationBuilder.AddColumn<string>(
                name: "TaxId",
                table: "StaffMembers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedByUserId",
                table: "MaintenanceWorkOrders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedUserId",
                table: "MaintenanceWorkOrders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EstimatedCost",
                table: "MaintenanceWorkOrders",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StaffTaskId",
                table: "MaintenanceWorkOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepartmentId",
                table: "InventoryItems",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepartmentScope",
                table: "InventoryItems",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "HotelService");

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "InventoryItems",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Sku",
                table: "InventoryItems",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierName",
                table: "InventoryItems",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                table: "InventoryItems",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AssignedByUserId",
                table: "HousekeepingTasks",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedUserId",
                table: "HousekeepingTasks",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "HousekeepingTasks",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StaffTaskId",
                table: "HousekeepingTasks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BookingSource",
                table: "Bookings",
                type: "text",
                nullable: false,
                defaultValue: "Website");

            migrationBuilder.AddColumn<string>(
                name: "CreatedByStaffId",
                table: "Bookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "Bookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxAmount",
                table: "Bookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "FinanceTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    DepartmentId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReferenceType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ReferenceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RecordedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TransactionDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTransactions_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "FolioCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PostedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ChargeDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FolioCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FolioCharges_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FolioPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    TransactionType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    ProcessedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PaidAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FolioPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FolioPayments_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FundRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DepartmentId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DepartmentName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    RequestedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ReviewedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DisbursementNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FinanceTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FundRequests_AspNetUsers_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FundRequests_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "InventoryMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    QuantityDelta = table.Column<int>(type: "integer", nullable: false),
                    StockBefore = table.Column<int>(type: "integer", nullable: false),
                    StockAfter = table.Column<int>(type: "integer", nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PerformedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryMovements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryMovements_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LostAndFoundItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemName = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Description = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    LocationFound = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: true),
                    FoundByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    FoundByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DateFound = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ClaimedByGuestName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ClaimedByContact = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ClaimedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LostAndFoundItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LostAndFoundItems_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SalaryPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffMemberId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PayPeriod = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    BaseSalary = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Bonus = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Deductions = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    NetAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Notes = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    PaidByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FinanceTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalaryPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SalaryPayments_StaffMembers_StaffMemberId",
                        column: x => x.StaffMemberId,
                        principalTable: "StaffMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StaffTasks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Priority = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    DepartmentId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AssignedToUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AssignedByUserId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LinkedEntityType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    LinkedEntityId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletionNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffTasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffTasks_AspNetUsers_AssignedByUserId",
                        column: x => x.AssignedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffTasks_AspNetUsers_AssignedToUserId",
                        column: x => x.AssignedToUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffTasks_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_DepartmentId",
                table: "InventoryItems",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_DepartmentScope",
                table: "InventoryItems",
                column: "DepartmentScope");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTransactions_Category",
                table: "FinanceTransactions",
                column: "Category");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTransactions_DepartmentId",
                table: "FinanceTransactions",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTransactions_TransactionDate",
                table: "FinanceTransactions",
                column: "TransactionDate");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTransactions_Type",
                table: "FinanceTransactions",
                column: "Type");

            migrationBuilder.CreateIndex(
                name: "IX_FolioCharges_BookingId",
                table: "FolioCharges",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_FolioPayments_BookingId",
                table: "FolioPayments",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_FundRequests_DepartmentId",
                table: "FundRequests",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_FundRequests_RequestCode",
                table: "FundRequests",
                column: "RequestCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FundRequests_RequestedByUserId",
                table: "FundRequests",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_FundRequests_Status",
                table: "FundRequests",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryMovements_InventoryItemId",
                table: "InventoryMovements",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_LostAndFoundItems_RoomId",
                table: "LostAndFoundItems",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "IX_LostAndFoundItems_Status",
                table: "LostAndFoundItems",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_SalaryPayments_PayPeriod",
                table: "SalaryPayments",
                column: "PayPeriod");

            migrationBuilder.CreateIndex(
                name: "IX_SalaryPayments_StaffMemberId",
                table: "SalaryPayments",
                column: "StaffMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffTasks_AssignedByUserId",
                table: "StaffTasks",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffTasks_AssignedToUserId",
                table: "StaffTasks",
                column: "AssignedToUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffTasks_DepartmentId",
                table: "StaffTasks",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffTasks_Status",
                table: "StaffTasks",
                column: "Status");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryItems_Departments_DepartmentId",
                table: "InventoryItems",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryItems_Departments_DepartmentId",
                table: "InventoryItems");

            migrationBuilder.DropTable(
                name: "FinanceTransactions");

            migrationBuilder.DropTable(
                name: "FolioCharges");

            migrationBuilder.DropTable(
                name: "FolioPayments");

            migrationBuilder.DropTable(
                name: "FundRequests");

            migrationBuilder.DropTable(
                name: "InventoryMovements");

            migrationBuilder.DropTable(
                name: "LostAndFoundItems");

            migrationBuilder.DropTable(
                name: "SalaryPayments");

            migrationBuilder.DropTable(
                name: "StaffTasks");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_DepartmentId",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_DepartmentScope",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "BankAccountNumber",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "BankName",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "BankRoutingOrBranch",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "BonusAllowance",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "Deductions",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "LastPaidAt",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "LeavingDate",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "NationalId",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "TaxId",
                table: "StaffMembers");

            migrationBuilder.DropColumn(
                name: "AssignedByUserId",
                table: "MaintenanceWorkOrders");

            migrationBuilder.DropColumn(
                name: "AssignedUserId",
                table: "MaintenanceWorkOrders");

            migrationBuilder.DropColumn(
                name: "EstimatedCost",
                table: "MaintenanceWorkOrders");

            migrationBuilder.DropColumn(
                name: "StaffTaskId",
                table: "MaintenanceWorkOrders");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "DepartmentScope",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "Sku",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "SupplierName",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "AssignedByUserId",
                table: "HousekeepingTasks");

            migrationBuilder.DropColumn(
                name: "AssignedUserId",
                table: "HousekeepingTasks");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "HousekeepingTasks");

            migrationBuilder.DropColumn(
                name: "StaffTaskId",
                table: "HousekeepingTasks");

            migrationBuilder.DropColumn(
                name: "BookingSource",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CreatedByStaffId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "TaxAmount",
                table: "Bookings");
        }
    }
}
