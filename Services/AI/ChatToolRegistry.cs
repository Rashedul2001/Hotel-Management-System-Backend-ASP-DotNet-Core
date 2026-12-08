namespace Hotel_Management_System_Backend_dotNet.Services.AI;

public sealed record ChatToolDefinition(
    string Name,
    string Description,
    bool IsMutating,
    bool IsDestructive,
    object ParametersSchema
);

public static class ChatToolNames
{
    // Public / Visitor
    public const string GetHotelInfoAndContacts = "get_hotel_info_and_contacts";
    public const string SearchHotelKnowledge = "search_hotel_knowledge";
    public const string SearchRoomsAndAvailability = "search_rooms_and_availability";
    public const string GetDiningMenuAndOffers = "get_dining_menu_and_offers";
    public const string SubmitContactInquiry = "submit_contact_inquiry";

    // Guest Self-Service (and own stays for authenticated users)
    public const string GetMyBookingsAndFolio = "get_my_bookings_and_folio";
    public const string GetMyLoyaltyAndProfile = "get_my_loyalty_and_profile";
    public const string PrepareRoomBookingHold = "prepare_room_booking_hold";
    public const string CancelMyBooking = "cancel_my_booking";
    public const string PlaceInRoomDiningOrder = "place_in_room_dining_order";
    public const string SubmitGuestServiceRequest = "submit_guest_service_request";

    // PMS Shared Self-Service
    public const string GetMyStaffTasksAndHr = "get_my_staff_tasks_and_hr";
    public const string UpdateMyTaskStatus = "update_my_task_status";
    public const string MarkMyNotificationsRead = "mark_my_notifications_read";

    // Front Desk
    public const string GetFrontDeskOperations = "get_front_desk_operations";
    public const string CheckInReservation = "check_in_reservation";
    public const string CheckOutReservation = "check_out_reservation";
    public const string ReassignBookingRoom = "reassign_booking_room";
    public const string CreateWalkInReservation = "create_walkin_reservation";

    // Front Desk Manager+ / Finance Billing / Inquiries / Loyalty Goodwill
    public const string GetGuestBillingAndFolios = "get_guest_billing_and_folios";
    public const string SettleBookingPayment = "settle_booking_payment";
    public const string AddFolioCharge = "add_folio_charge";
    public const string CancelReservationStaff = "cancel_reservation_staff";
    public const string LookupGuestLoyalty = "lookup_guest_loyalty";
    public const string AdjustGuestLoyalty = "adjust_guest_loyalty";
    public const string GetContactInquiries = "get_contact_inquiries";

    // Housekeeping
    public const string GetHousekeepingOverview = "get_housekeeping_overview";
    public const string ManageHousekeepingTask = "manage_housekeeping_task";
    public const string LogOrUpdateLostAndFound = "log_or_update_lost_and_found";

    // Maintenance
    public const string GetMaintenanceWorkOrders = "get_maintenance_work_orders";
    public const string ManageMaintenanceWorkOrder = "manage_maintenance_work_order";

    // Restaurant & F&B
    public const string GetRestaurantOrdersAndMenu = "get_restaurant_orders_and_menu";
    public const string ManageRestaurantOrder = "manage_restaurant_order";

    // Department Inventory
    public const string GetDepartmentInventory = "get_department_inventory";
    public const string RecordInventoryMovement = "record_inventory_movement";

    // Manager Task Assignment & Fund Requests
    public const string AssignStaffTask = "assign_staff_task";
    public const string GetFundRequests = "get_fund_requests";
    public const string SubmitFundRequest = "submit_fund_request";

    // Finance Manager / Admin
    public const string GetFinanceAndReportsSummary = "get_finance_and_reports_summary";
    public const string ReviewFundRequest = "review_fund_request";
    public const string RecordFinanceTransaction = "record_finance_transaction";

    // Executive Admin / SuperAdmin
    public const string GetExecutiveDashboard = "get_executive_dashboard";
}

public static class ChatToolCatalog
{
    private static object PropStr(string desc, string[]? enums = null) =>
        enums is null
            ? new { type = "STRING", description = desc }
            : new { type = "STRING", description = desc, @enum = enums };

    private static object PropInt(string desc) => new { type = "INTEGER", description = desc };
    private static object PropNum(string desc) => new { type = "NUMBER", description = desc };
    private static object PropBool(string desc) => new { type = "BOOLEAN", description = desc };

    private static object Schema(Dictionary<string, object> properties, params string[] required) => new
    {
        type = "OBJECT",
        properties,
        required = required.Length > 0 ? required : null
    };

    public static readonly IReadOnlyDictionary<string, ChatToolDefinition> All =
        new Dictionary<string, ChatToolDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            [ChatToolNames.GetHotelInfoAndContacts] = new(
                ChatToolNames.GetHotelInfoAndContacts,
                "Gets live Hotel Velora identity, check-in/out times, address, direct department contacts, phone/email, hours, and social links.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>())
            ),
            [ChatToolNames.SearchHotelKnowledge] = new(
                ChatToolNames.SearchHotelKnowledge,
                "Searches live database FAQs, cancellation/refund policy, terms of service, privacy policy, and (for PMS staff) internal Staff SOPs. Usually omit entryType so all relevant FAQs and Terms are searched.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["query"] = PropStr("Keywords or topic to search (e.g., cancellation, check-in, dining, SOP)."),
                    ["entryType"] = PropStr("Optional filter; leave unset to search across FAQs, Terms, Privacy, and Policies together.", ["Faq", "Terms", "Privacy", "Policy"])
                })
            ),
            [ChatToolNames.SearchRoomsAndAvailability] = new(
                ChatToolNames.SearchRoomsAndAvailability,
                "Searches Hotel Velora rooms & suites, nightly BDT prices, capacity, amenities, ratings, active offers, and live availability for check-in/check-out dates.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["checkInDate"] = PropStr("Optional YYYY-MM-DD check-in date."),
                    ["checkOutDate"] = PropStr("Optional YYYY-MM-DD check-out date."),
                    ["guests"] = PropInt("Optional minimum guest capacity."),
                    ["category"] = PropStr("Optional room category (e.g. Standard, Deluxe, Executive, Family, Suite, Penthouse)."),
                    ["maxPrice"] = PropInt("Optional maximum nightly price in BDT."),
                    ["query"] = PropStr("Optional keyword or room number.")
                })
            ),
            [ChatToolNames.GetDiningMenuAndOffers] = new(
                ChatToolNames.GetDiningMenuAndOffers,
                "Lists Hotel Velora dining menu items (filterable by category, vegetarian, spicy, or search) and active seasonal promotional offers.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["category"] = PropStr("Optional menu category (Breakfast, Main Courses, Snacks, Curd & Dairy, Desserts, Beverages)."),
                    ["search"] = PropStr("Optional dish or offer keyword."),
                    ["vegetarianOnly"] = PropBool("Filter vegetarian dishes only.")
                })
            ),
            [ChatToolNames.SubmitContactInquiry] = new(
                ChatToolNames.SubmitContactInquiry,
                "Submits a guest/visitor contact inquiry to Hotel Velora staff (General, Reservation, or Events). Always requires user confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["fullName"] = PropStr("Sender full name."),
                    ["email"] = PropStr("Sender email address."),
                    ["phone"] = PropStr("Optional phone number."),
                    ["inquiryType"] = PropStr("Inquiry category.", ["general", "reservation", "events"]),
                    ["subject"] = PropStr("Brief subject line."),
                    ["message"] = PropStr("Full inquiry message.")
                }, "fullName", "email", "subject", "message")
            ),

            // Guest Self-Service
            [ChatToolNames.GetMyBookingsAndFolio] = new(
                ChatToolNames.GetMyBookingsAndFolio,
                "Gets the signed-in user's own reservations, room numbers, status, balance due, cancellation refund quote, and folio charges.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["status"] = PropStr("Optional filter: pending, confirmed, checked-in, completed, cancelled."),
                    ["bookingId"] = PropStr("Optional specific booking GUID.")
                })
            ),
            [ChatToolNames.GetMyLoyaltyAndProfile] = new(
                ChatToolNames.GetMyLoyaltyAndProfile,
                "Gets the signed-in guest's loyalty tier, points balance, recent loyalty transactions, active checked-in stay status, and unread notification count.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>())
            ),
            [ChatToolNames.PrepareRoomBookingHold] = new(
                ChatToolNames.PrepareRoomBookingHold,
                "Books a room for the signed-in user (or someone else) by creating a 15-minute PendingPayment reservation hold and SSLCommerz payment link. Uses profile/staff Phone & NID automatically when present; only ask the user if the tool says Phone or NID is missing. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["roomNumberOrId"] = PropStr("Target room number (e.g. '201') or Room GUID."),
                    ["checkInDate"] = PropStr("Check-in date YYYY-MM-DD."),
                    ["checkOutDate"] = PropStr("Check-out date YYYY-MM-DD."),
                    ["guestsCount"] = PropInt("Number of guests (default 1)."),
                    ["specialRequests"] = PropStr("Optional special requests."),
                    ["redeemPoints"] = PropInt("Optional loyalty points to redeem."),
                    ["bookingForSomeoneElse"] = PropBool("Set true if booking for another person."),
                    ["guestFullName"] = PropStr("Optional guest full name (required if bookingForSomeoneElse)."),
                    ["guestEmail"] = PropStr("Optional guest email."),
                    ["guestPhone"] = PropStr("Optional guest phone number (if missing on profile)."),
                    ["guestNidNumber"] = PropStr("Optional guest National ID / NID number (if missing on profile).")
                }, "roomNumberOrId", "checkInDate", "checkOutDate")
            ),
            [ChatToolNames.CancelMyBooking] = new(
                ChatToolNames.CancelMyBooking,
                "Cancels one of the signed-in guest's own eligible reservations (not CheckedIn or Completed) and processes any applicable refund per hotel policy. Requires confirmation.",
                IsMutating: true,
                IsDestructive: true,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or confirmation number like VEL-XXXXXXXX.")
                }, "bookingIdOrConfirmation")
            ),
            [ChatToolNames.PlaceInRoomDiningOrder] = new(
                ChatToolNames.PlaceInRoomDiningOrder,
                "Places an in-room dining order for the guest's active CheckedIn stay. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["items"] = new
                    {
                        type = "ARRAY",
                        description = "Dishes and quantities to order.",
                        items = new
                        {
                            type = "OBJECT",
                            properties = new Dictionary<string, object>
                            {
                                ["foodNameOrId"] = PropStr("Dish name or FoodItem GUID."),
                                ["quantity"] = PropInt("Quantity (1-20).")
                            },
                            required = new[] { "foodNameOrId", "quantity" }
                        }
                    },
                    ["paymentMethod"] = PropStr("Payment choice.", ["RoomCharge", "PayInRoom"]),
                    ["notes"] = PropStr("Optional dietary or delivery notes.")
                }, "items")
            ),
            [ChatToolNames.SubmitGuestServiceRequest] = new(
                ChatToolNames.SubmitGuestServiceRequest,
                "Submits a Housekeeping or Maintenance service request for the guest's currently CheckedIn room. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["requestType"] = PropStr("Service team needed.", ["Housekeeping", "Maintenance"]),
                    ["title"] = PropStr("Short summary e.g. 'Extra Towels' or 'AC not cooling'."),
                    ["details"] = PropStr("Optional extra details."),
                    ["urgency"] = PropStr("Urgency level.", ["Normal", "Urgent"])
                }, "requestType", "title")
            ),

            // PMS Self-Service
            [ChatToolNames.GetMyStaffTasksAndHr] = new(
                ChatToolNames.GetMyStaffTasksAndHr,
                "Gets the signed-in PMS employee's assigned tasks, personal HR summary (designation, department, shift, recent payslips), and unread notifications.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["includePayslips"] = PropBool("Include recent payslip summaries (default true).")
                })
            ),
            [ChatToolNames.UpdateMyTaskStatus] = new(
                ChatToolNames.UpdateMyTaskStatus,
                "Updates the status of a StaffTask assigned to the current user (or within a Manager's department). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["taskId"] = PropStr("StaffTask GUID."),
                    ["status"] = PropStr("New task status.", ["Pending", "InProgress", "Done", "Cancelled"]),
                    ["completionNotes"] = PropStr("Optional completion or progress notes.")
                }, "taskId", "status")
            ),
            [ChatToolNames.MarkMyNotificationsRead] = new(
                ChatToolNames.MarkMyNotificationsRead,
                "Marks all unread notifications for the current user as read. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>())
            ),

            // Front Desk Operations
            [ChatToolNames.GetFrontDeskOperations] = new(
                ChatToolNames.GetFrontDeskOperations,
                "Gets today's arrivals, departures, in-house stays, pending payments, room statuses, or searches reservations by guest name, confirmation code, or room number.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["query"] = PropStr("Optional guest name, room number, or VEL- confirmation number."),
                    ["status"] = PropStr("Optional booking status filter: PendingPayment, Confirmed, CheckedIn, Completed, Cancelled, NoShow.")
                })
            ),
            [ChatToolNames.CheckInReservation] = new(
                ChatToolNames.CheckInReservation,
                "Checks a guest in to their assigned room (marks booking CheckedIn and room Occupied). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or VEL- confirmation number.")
                }, "bookingIdOrConfirmation")
            ),
            [ChatToolNames.CheckOutReservation] = new(
                ChatToolNames.CheckOutReservation,
                "Checks out a guest (marks booking Completed, sets room Cleaning, schedules housekeeping task, awards loyalty points). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or VEL- confirmation number.")
                }, "bookingIdOrConfirmation")
            ),
            [ChatToolNames.ReassignBookingRoom] = new(
                ChatToolNames.ReassignBookingRoom,
                "Transfers/reassigns a reservation to a different available room number. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or VEL- confirmation number."),
                    ["newRoomNumber"] = PropInt("Target room number (e.g. 204).")
                }, "bookingIdOrConfirmation", "newRoomNumber")
            ),
            [ChatToolNames.CreateWalkInReservation] = new(
                ChatToolNames.CreateWalkInReservation,
                "Creates a Front Desk walk-in or phone reservation for a guest after checking room availability. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["roomNumber"] = PropInt("Room number to reserve."),
                    ["checkInDate"] = PropStr("Check-in YYYY-MM-DD."),
                    ["checkOutDate"] = PropStr("Check-out YYYY-MM-DD."),
                    ["guestName"] = PropStr("Guest full name."),
                    ["guestEmail"] = PropStr("Guest email."),
                    ["guestPhone"] = PropStr("Guest phone number."),
                    ["guestNidNumber"] = PropStr("Optional National ID / Passport number."),
                    ["guestsCount"] = PropInt("Number of guests."),
                    ["bookingSource"] = PropStr("WalkIn or Phone.", ["WalkIn", "Phone"]),
                    ["paymentMethod"] = PropStr("PayAtHotel, Cash, or Card.", ["PayAtHotel", "Cash", "Card"]),
                    ["specialRequests"] = PropStr("Optional notes.")
                }, "roomNumber", "checkInDate", "checkOutDate", "guestName", "guestEmail", "guestPhone")
            ),

            // Billing, Cashier, Inquiries, Loyalty
            [ChatToolNames.GetGuestBillingAndFolios] = new(
                ChatToolNames.GetGuestBillingAndFolios,
                "Looks up guest folios, itemized charges, payments, refunds, and outstanding balances.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["query"] = PropStr("Optional guest name, room number, or VEL- confirmation code."),
                    ["outstandingOnly"] = PropBool("Return only folios with BalanceDue > 0.")
                })
            ),
            [ChatToolNames.SettleBookingPayment] = new(
                ChatToolNames.SettleBookingPayment,
                "Settles an unpaid or partially paid booking folio via Cash, Card, or BankTransfer. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or VEL- confirmation code."),
                    ["paymentMethod"] = PropStr("Payment method.", ["Cash", "Card", "BankTransfer"]),
                    ["amount"] = PropNum("Optional BDT amount; defaults to remaining BalanceDue."),
                    ["note"] = PropStr("Optional receipt note.")
                }, "bookingIdOrConfirmation", "paymentMethod")
            ),
            [ChatToolNames.AddFolioCharge] = new(
                ChatToolNames.AddFolioCharge,
                "Posts an incidental charge (Minibar, Laundry, Late Check-Out, Airport Transfer, etc.) to a guest folio. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or VEL- confirmation code."),
                    ["description"] = PropStr("Charge description."),
                    ["category"] = PropStr("Category e.g. Minibar, Laundry, LateCheckout, Incidental."),
                    ["amount"] = PropNum("Charge amount in BDT.")
                }, "bookingIdOrConfirmation", "description", "amount")
            ),
            [ChatToolNames.CancelReservationStaff] = new(
                ChatToolNames.CancelReservationStaff,
                "Cancels a guest reservation as FrontDeskManager or Admin, applying the hotel refund schedule. Requires confirmation.",
                IsMutating: true,
                IsDestructive: true,
                Schema(new Dictionary<string, object>
                {
                    ["bookingIdOrConfirmation"] = PropStr("Booking GUID or VEL- confirmation code.")
                }, "bookingIdOrConfirmation")
            ),
            [ChatToolNames.LookupGuestLoyalty] = new(
                ChatToolNames.LookupGuestLoyalty,
                "Searches registered guests, their stay history count, VIP status, loyalty tier, and points balance.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["query"] = PropStr("Guest name, email, or membership number.")
                }, "query")
            ),
            [ChatToolNames.AdjustGuestLoyalty] = new(
                ChatToolNames.AdjustGuestLoyalty,
                "Adjusts a guest's loyalty points or VIP status (enforces FrontDeskGoodwillCap for FrontDeskManager). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["guestEmailOrUserId"] = PropStr("Guest email or User ID."),
                    ["pointsDelta"] = PropInt("Points to add (or deduct for Admin only)."),
                    ["reason"] = PropStr("Reason for adjustment."),
                    ["enableVipOverride"] = PropBool("Optional VIP override toggle.")
                }, "guestEmailOrUserId", "pointsDelta", "reason")
            ),
            [ChatToolNames.GetContactInquiries] = new(
                ChatToolNames.GetContactInquiries,
                "Lists guest contact inquiries (FrontDeskManager sees general & reservation only; Admins see all including events).",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["status"] = PropStr("Optional status filter.", ["Pending", "Replied", "Archived"])
                })
            ),

            // Housekeeping
            [ChatToolNames.GetHousekeepingOverview] = new(
                ChatToolNames.GetHousekeepingOverview,
                "Gets room cleanliness breakdown, active housekeeping tasks, inspection queue, guest cleaning requests, and lost & found items.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["roomNumber"] = PropInt("Optional room number filter."),
                    ["status"] = PropStr("Optional task status: Pending, InProgress, Inspection, Clean.")
                })
            ),
            [ChatToolNames.ManageHousekeepingTask] = new(
                ChatToolNames.ManageHousekeepingTask,
                "Creates a room cleaning task, updates task status, or completes room inspection (Pass/Fail). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["action"] = PropStr("Operation to perform.", ["CreateTask", "UpdateStatus", "Inspect"]),
                    ["taskId"] = PropStr("HousekeepingTask GUID (for UpdateStatus or Inspect)."),
                    ["roomNumber"] = PropInt("Room number (for CreateTask or locating active task)."),
                    ["status"] = PropStr("Target status for UpdateStatus.", ["Pending", "InProgress", "Inspection", "Clean"]),
                    ["priority"] = PropStr("Priority for CreateTask.", ["Normal", "High", "Urgent"]),
                    ["passed"] = PropBool("Pass (true) or Fail (false) for Inspect."),
                    ["notes"] = PropStr("Optional notes or inspection feedback.")
                }, "action")
            ),
            [ChatToolNames.LogOrUpdateLostAndFound] = new(
                ChatToolNames.LogOrUpdateLostAndFound,
                "Logs a newly found item or updates an existing Lost & Found item status (Found, Claimed, Disposed). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["action"] = PropStr("Create or UpdateStatus.", ["Create", "UpdateStatus"]),
                    ["itemId"] = PropStr("LostAndFoundItem GUID (for UpdateStatus)."),
                    ["itemName"] = PropStr("Item description (for Create)."),
                    ["locationFound"] = PropStr("Where item was found (e.g. Room 302)."),
                    ["roomNumber"] = PropInt("Optional room number."),
                    ["status"] = PropStr("New status for UpdateStatus.", ["Found", "Claimed", "Disposed"]),
                    ["notes"] = PropStr("Optional storage or claimant notes.")
                }, "action")
            ),

            // Maintenance
            [ChatToolNames.GetMaintenanceWorkOrders] = new(
                ChatToolNames.GetMaintenanceWorkOrders,
                "Gets maintenance dashboard counts and work orders filtered by status, severity, or room.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["status"] = PropStr("Optional status filter.", ["Open", "InProgress", "PendingParts", "Resolved"]),
                    ["roomNumber"] = PropInt("Optional room number.")
                })
            ),
            [ChatToolNames.ManageMaintenanceWorkOrder] = new(
                ChatToolNames.ManageMaintenanceWorkOrder,
                "Creates a maintenance work order (auto-locks room on Critical/High), updates status, or resolves a work order. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["action"] = PropStr("Operation.", ["Create", "UpdateStatus", "Resolve"]),
                    ["workOrderId"] = PropStr("WorkOrder GUID (for UpdateStatus or Resolve)."),
                    ["title"] = PropStr("Defect title (for Create)."),
                    ["location"] = PropStr("Location e.g. 'Room 304' or 'Lobby' (for Create)."),
                    ["roomNumber"] = PropInt("Optional room number to link."),
                    ["severity"] = PropStr("Severity for Create.", ["Low", "Medium", "High", "Critical"]),
                    ["status"] = PropStr("Target status for UpdateStatus.", ["Open", "InProgress", "PendingParts"]),
                    ["nextRoomStatus"] = PropStr("Room status upon Resolve.", ["Available", "Cleaning"]),
                    ["notes"] = PropStr("Description or resolution notes.")
                }, "action")
            ),

            // Restaurant
            [ChatToolNames.GetRestaurantOrdersAndMenu] = new(
                ChatToolNames.GetRestaurantOrdersAndMenu,
                "Gets live kitchen & room service order queue, counts, and restaurant menu items.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["status"] = PropStr("Optional order status.", ["Pending", "InPreparation", "OutForDelivery", "Delivered", "Cancelled"])
                })
            ),
            [ChatToolNames.ManageRestaurantOrder] = new(
                ChatToolNames.ManageRestaurantOrder,
                "Advances kitchen/delivery order status or creates a manual restaurant/room-service order. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["action"] = PropStr("Operation.", ["UpdateStatus", "CreateManual"]),
                    ["orderIdOrNumber"] = PropStr("Order GUID or ORD-XXXX number (for UpdateStatus)."),
                    ["status"] = PropStr("Target status.", ["Pending", "InPreparation", "OutForDelivery", "Delivered", "Cancelled"]),
                    ["destination"] = PropStr("Destination e.g. 'Room 201' or 'Table 4' (for CreateManual)."),
                    ["itemsSummary"] = PropStr("Items description (for CreateManual)."),
                    ["totalAmount"] = PropNum("Total BDT amount (for CreateManual)."),
                    ["paymentMethod"] = PropStr("Payment method.", ["RoomCharge", "Cash", "Card"])
                }, "action")
            ),

            // Inventory
            [ChatToolNames.GetDepartmentInventory] = new(
                ChatToolNames.GetDepartmentInventory,
                "Views inventory stock items and low-stock alerts scoped strictly to the caller's allowed department bucket.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["lowStockOnly"] = PropBool("Show only items at or below reorder threshold."),
                    ["search"] = PropStr("Optional item name or SKU filter.")
                })
            ),
            [ChatToolNames.RecordInventoryMovement] = new(
                ChatToolNames.RecordInventoryMovement,
                "Records a Restock, Consume, or Adjustment movement on an inventory item in caller's department scope. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["itemNameOrId"] = PropStr("Inventory item GUID or exact/partial name."),
                    ["movementType"] = PropStr("Movement type.", ["Restock", "Consume", "Adjustment"]),
                    ["quantity"] = PropInt("Quantity to add/consume or new adjusted stock level."),
                    ["reason"] = PropStr("Reason for movement."),
                    ["recordAsExpense"] = PropBool("Optional (Managers+ only): record Restock cost as Finance Expense.")
                }, "itemNameOrId", "movementType", "quantity")
            ),

            // Tasks & Fund Requests
            [ChatToolNames.AssignStaffTask] = new(
                ChatToolNames.AssignStaffTask,
                "Assigns a new StaffTask to an employee within the manager's department scope (or any department for Admins). Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["assigneeEmailOrName"] = PropStr("Target staff member's email, staff code, or full name."),
                    ["title"] = PropStr("Task title."),
                    ["description"] = PropStr("Task details."),
                    ["priority"] = PropStr("Task priority.", ["Low", "Normal", "High", "Urgent"])
                }, "assigneeEmailOrName", "title")
            ),
            [ChatToolNames.GetFundRequests] = new(
                ChatToolNames.GetFundRequests,
                "Lists fund requests (all departments for FinanceManager/Admin; own department only for other Department Managers).",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["status"] = PropStr("Optional status filter.", ["Pending", "Approved", "Disbursed", "Rejected"])
                })
            ),
            [ChatToolNames.SubmitFundRequest] = new(
                ChatToolNames.SubmitFundRequest,
                "Submits a new departmental fund request for Finance review. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["title"] = PropStr("Fund request title."),
                    ["amount"] = PropNum("Requested amount in BDT."),
                    ["category"] = PropStr("Category.", ["InventoryPurchase", "Maintenance", "KitchenSupplies", "HousekeepingSupplies", "Operations", "Other"]),
                    ["description"] = PropStr("Justification and details.")
                }, "title", "amount")
            ),

            // Finance
            [ChatToolNames.GetFinanceAndReportsSummary] = new(
                ChatToolNames.GetFinanceAndReportsSummary,
                "Gets financial income/expense totals, net cash flow, pending fund requests count, payroll period status, and revenue KPIs (ADR/RevPAR).",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["payPeriod"] = PropStr("Optional payroll period YYYY-MM (defaults to current month).")
                })
            ),
            [ChatToolNames.ReviewFundRequest] = new(
                ChatToolNames.ReviewFundRequest,
                "Approves, Disburses (auto-posting Finance Expense), or Rejects a fund request. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["requestCodeOrId"] = PropStr("FundRequest GUID or RequestCode like FR-2612-XXXX."),
                    ["decision"] = PropStr("Review action.", ["Approve", "Disburse", "Reject"]),
                    ["paymentMethod"] = PropStr("Payment method if disbursing (BankTransfer, Cash, MobileBanking)."),
                    ["notes"] = PropStr("Approval, disbursement, or rejection notes.")
                }, "requestCodeOrId", "decision")
            ),
            [ChatToolNames.RecordFinanceTransaction] = new(
                ChatToolNames.RecordFinanceTransaction,
                "Records a manual Income or Expense transaction in the hotel general ledger. Requires confirmation.",
                IsMutating: true,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["type"] = PropStr("Ledger entry type.", ["Income", "Expense"]),
                    ["category"] = PropStr("Category e.g. Utility, VendorInvoice, RoomBooking, Miscellaneous."),
                    ["title"] = PropStr("Transaction title."),
                    ["amount"] = PropNum("Amount in BDT."),
                    ["paymentMethod"] = PropStr("Cash, BankTransfer, or Card."),
                    ["description"] = PropStr("Optional description.")
                }, "type", "category", "title", "amount")
            ),

            // Executive Admin / SuperAdmin
            [ChatToolNames.GetExecutiveDashboard] = new(
                ChatToolNames.GetExecutiveDashboard,
                "Gets the executive dashboard KPIs, occupancy, revenue trends, and (for SuperAdmin only) Security Governance watch.",
                IsMutating: false,
                IsDestructive: false,
                Schema(new Dictionary<string, object>
                {
                    ["period"] = PropStr("Reporting period.", ["today", "week", "month"])
                })
            )
        };
}
