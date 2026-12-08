using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.AI.Handlers;

namespace Hotel_Management_System_Backend_dotNet.Services.AI;

public interface IChatToolExecutor
{
    Task<ToolRunResult> InvokeOrStageAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        IReadOnlyCollection<string> allowedToolNames,
        CancellationToken ct);

    Task<ToolRunResult> ExecuteConfirmedAsync(
        ChatPendingAction pendingAction,
        ChatCallerIdentity caller,
        IReadOnlyCollection<string> allowedToolNames,
        CancellationToken ct);
}

public sealed class ChatToolExecutor(
    PublicAndGuestToolHandlers publicGuestHandlers,
    FrontDeskAndBillingToolHandlers frontDeskHandlers,
    OperationsAndFinanceToolHandlers opsFinanceHandlers) : IChatToolExecutor
{
    private readonly PublicAndGuestToolHandlers _publicGuest = publicGuestHandlers;
    private readonly FrontDeskAndBillingToolHandlers _frontDesk = frontDeskHandlers;
    private readonly OperationsAndFinanceToolHandlers _opsFinance = opsFinanceHandlers;

    private static readonly HashSet<string> PublicGuestTools = new(StringComparer.OrdinalIgnoreCase)
    {
        ChatToolNames.GetHotelInfoAndContacts,
        ChatToolNames.SearchHotelKnowledge,
        ChatToolNames.SearchRoomsAndAvailability,
        ChatToolNames.GetDiningMenuAndOffers,
        ChatToolNames.SubmitContactInquiry,
        ChatToolNames.GetMyBookingsAndFolio,
        ChatToolNames.GetMyLoyaltyAndProfile,
        ChatToolNames.PrepareRoomBookingHold,
        ChatToolNames.CancelMyBooking,
        ChatToolNames.PlaceInRoomDiningOrder,
        ChatToolNames.SubmitGuestServiceRequest,
        ChatToolNames.GetMyStaffTasksAndHr,
        ChatToolNames.UpdateMyTaskStatus,
        ChatToolNames.MarkMyNotificationsRead
    };

    private static readonly HashSet<string> FrontDeskTools = new(StringComparer.OrdinalIgnoreCase)
    {
        ChatToolNames.GetFrontDeskOperations,
        ChatToolNames.CheckInReservation,
        ChatToolNames.CheckOutReservation,
        ChatToolNames.ReassignBookingRoom,
        ChatToolNames.CreateWalkInReservation,
        ChatToolNames.GetGuestBillingAndFolios,
        ChatToolNames.SettleBookingPayment,
        ChatToolNames.AddFolioCharge,
        ChatToolNames.CancelReservationStaff,
        ChatToolNames.LookupGuestLoyalty,
        ChatToolNames.AdjustGuestLoyalty,
        ChatToolNames.GetContactInquiries
    };

    public async Task<ToolRunResult> InvokeOrStageAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        IReadOnlyCollection<string> allowedToolNames,
        CancellationToken ct)
    {
        if (!allowedToolNames.Contains(toolName, StringComparer.OrdinalIgnoreCase) ||
            !ChatToolCatalog.All.TryGetValue(toolName, out var def))
        {
            return ToolRunResult.Fail($"Access denied: your current role ({caller.RoleContextKey}) cannot access '{toolName}'.");
        }

        if (def.IsMutating)
        {
            if (PublicGuestTools.Contains(toolName)) return await _publicGuest.StageMutationAsync(toolName, args, caller, ct);
            if (FrontDeskTools.Contains(toolName)) return await _frontDesk.StageMutationAsync(toolName, args, caller, ct);
            return await _opsFinance.StageMutationAsync(toolName, args, caller, ct);
        }

        if (PublicGuestTools.Contains(toolName)) return await _publicGuest.HandleReadAsync(toolName, args, caller, ct);
        if (FrontDeskTools.Contains(toolName)) return await _frontDesk.HandleReadAsync(toolName, args, caller, ct);
        return await _opsFinance.HandleReadAsync(toolName, args, caller, ct);
    }

    public async Task<ToolRunResult> ExecuteConfirmedAsync(
        ChatPendingAction pendingAction,
        ChatCallerIdentity caller,
        IReadOnlyCollection<string> allowedToolNames,
        CancellationToken ct)
    {
        if (!allowedToolNames.Contains(pendingAction.ToolName, StringComparer.OrdinalIgnoreCase))
        {
            return ToolRunResult.Fail($"Access denied: your current permissions do not allow '{pendingAction.ToolName}'.");
        }

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(pendingAction.ArgumentsJson) ? "{}" : pendingAction.ArgumentsJson);
        var args = doc.RootElement.Clone();

        if (PublicGuestTools.Contains(pendingAction.ToolName))
            return await _publicGuest.ExecuteMutationAsync(pendingAction.ToolName, args, caller, ct);
        if (FrontDeskTools.Contains(pendingAction.ToolName))
            return await _frontDesk.ExecuteMutationAsync(pendingAction.ToolName, args, caller, ct);
        return await _opsFinance.ExecuteMutationAsync(pendingAction.ToolName, args, caller, ct);
    }
}
