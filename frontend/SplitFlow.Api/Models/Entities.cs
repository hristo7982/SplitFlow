namespace SplitFlow.Api.Models;

public sealed class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
}

public sealed class ExpenseGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<GroupMember> Members { get; set; } = [];
    public List<Expense> Expenses { get; set; } = [];
    public List<Settlement> Settlements { get; set; } = [];
}

public sealed class GroupMember
{
    public Guid GroupId { get; set; }
    public ExpenseGroup Group { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public DateTime JoinedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Expense
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GroupId { get; set; }
    public ExpenseGroup Group { get; set; } = null!;
    public Guid PaidById { get; set; }
    public AppUser PaidBy { get; set; } = null!;
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Other";
    public decimal Amount { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<ExpenseShare> Shares { get; set; } = [];
}

public sealed class ExpenseShare
{
    public Guid ExpenseId { get; set; }
    public Expense Expense { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public decimal Amount { get; set; }
}

public sealed class Settlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GroupId { get; set; }
    public ExpenseGroup Group { get; set; } = null!;
    public Guid FromUserId { get; set; }
    public Guid ToUserId { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidAtUtc { get; set; } = DateTime.UtcNow;
}
