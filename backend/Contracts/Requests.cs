namespace SplitFlow.Api.Contracts;

public sealed record RegisterRequest(string Email, string DisplayName, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record UpdateProfileRequest(string DisplayName);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record CreateGroupRequest(string Name);
public sealed record UpdateGroupRequest(string Name);
public sealed record AddMemberRequest(string Email);
public sealed record CreateInvitationRequest(string? Email = null);
public sealed record AcceptInvitationRequest(string Token);
public sealed record CreateExpenseRequest(
    string Description, string Category, decimal Amount, Guid PaidById,
    string SplitType, List<ShareInput> Shares, DateOnly? Date = null);
public sealed record ShareInput(Guid UserId, decimal? Amount = null, decimal? Percent = null);
public sealed record CreateSettlementRequest(Guid FromUserId, Guid ToUserId, decimal Amount);
