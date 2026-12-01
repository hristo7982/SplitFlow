using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SplitFlow.Api.Contracts;
using SplitFlow.Api.Data;
using SplitFlow.Api.Models;
using SplitFlow.Api.Services;

namespace SplitFlow.Api.Controllers;

[ApiController, Authorize]
[Route("api/groups")]
public sealed class GroupsController(SplitFlowDbContext db, TokenService tokens) : ControllerBase
{
    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var id = CurrentUserId;
        var groups = await db.Groups.AsNoTracking().Where(g => g.Members.Any(m => m.UserId == id))
            .Select(g => new { g.Id, g.Name, g.CreatedAtUtc, MemberCount = g.Members.Count }).ToListAsync();
        return Ok(groups);
    }

    [HttpGet("{groupId:guid}")]
    public async Task<IActionResult> Get(Guid groupId)
    {
        var group = await db.Groups.AsNoTracking().Where(g => g.Id == groupId && g.Members.Any(m => m.UserId == CurrentUserId))
            .Select(g => new { g.Id, g.Name, g.CreatedAtUtc, g.CreatedById, MemberCount = g.Members.Count }).SingleOrDefaultAsync();
        return group is null ? NotFound() : Ok(group);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100) return BadRequest(new { message = "Името на групата е задължително (до 100 символа)." });
        var group = new ExpenseGroup { Name = request.Name.Trim(), CreatedById = CurrentUserId };
        group.Members.Add(new GroupMember { GroupId = group.Id, UserId = CurrentUserId });
        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { groupId = group.Id }, new { group.Id, group.Name, group.CreatedAtUtc });
    }

    [HttpPut("{groupId:guid}")]
    public async Task<IActionResult> Update(Guid groupId, UpdateGroupRequest request)
    {
        var group = await db.Groups.SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound();
        if (group.CreatedById != CurrentUserId) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100)
            return BadRequest(new { message = "Името на групата е задължително (до 100 символа)." });
        group.Name = request.Name.Trim();
        await db.SaveChangesAsync();
        return Ok(new { group.Id, group.Name, group.CreatedAtUtc });
    }

    [HttpDelete("{groupId:guid}")]
    public async Task<IActionResult> Delete(Guid groupId)
    {
        var group = await db.Groups.SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound();
        if (group.CreatedById != CurrentUserId) return Forbid();
        db.Groups.Remove(group);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{groupId:guid}/members")]
    public async Task<IActionResult> AddMember(Guid groupId, AddMemberRequest request)
    {
        var group = await db.Groups.Include(g => g.Members).SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound();
        if (group.CreatedById != CurrentUserId) return Forbid();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == request.Email.Trim().ToLowerInvariant());
        if (user is null) return NotFound(new { message = "Няма регистриран потребител с този имейл." });
        if (group.Members.Any(m => m.UserId == user.Id)) return Conflict(new { message = "Потребителят вече е в групата." });
        db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = user.Id });
        await db.SaveChangesAsync();
        return Ok(new { user.Id, user.DisplayName, user.Email });
    }

    [HttpPost("{groupId:guid}/invitation-link")]
    public async Task<IActionResult> CreateInvitation(Guid groupId, CreateInvitationRequest request)
    {
        var group = await db.Groups.SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null) return NotFound();
        if (group.CreatedById != CurrentUserId) return Forbid();
        var email = request.Email?.Trim().ToLowerInvariant();
        if (email is { Length: > 256 } || (email is not null && !email.Contains('@')))
            return BadRequest(new { message = "Въведи валиден имейл или остави полето празно за общ линк." });
        if (email is not null && await db.GroupMembers.AnyAsync(m => m.GroupId == groupId && m.User.Email == email))
            return Conflict(new { message = "Този потребител вече е в групата." });
        var invite = tokens.CreateGroupInvitation(groupId, CurrentUserId, email);
        return Ok(new
        {
            invitationToken = invite.token,
            acceptEndpoint = "/api/groups/invitations/accept",
            expiresAtUtc = invite.expiresAtUtc,
            invitedEmail = email
        });
    }

    [HttpPost("invitations/accept")]
    public async Task<IActionResult> AcceptInvitation(AcceptInvitationRequest request)
    {
        var invitation = tokens.ValidateGroupInvitation(request.Token);
        if (invitation is null) return BadRequest(new { message = "Поканата е невалидна или е изтекла." });
        var user = await db.Users.SingleAsync(u => u.Id == CurrentUserId);
        if (invitation.InvitedEmail is not null && !string.Equals(user.Email, invitation.InvitedEmail, StringComparison.OrdinalIgnoreCase))
            return Forbid();
        if (!await db.Groups.AnyAsync(g => g.Id == invitation.GroupId)) return NotFound(new { message = "Групата вече не съществува." });
        if (await db.GroupMembers.AnyAsync(m => m.GroupId == invitation.GroupId && m.UserId == user.Id))
            return Conflict(new { message = "Вече си член на тази група." });
        db.GroupMembers.Add(new GroupMember { GroupId = invitation.GroupId, UserId = user.Id });
        await db.SaveChangesAsync();
        return Ok(new { groupId = invitation.GroupId, user.Id, user.DisplayName, user.Email });
    }

    [HttpDelete("{groupId:guid}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid groupId, Guid userId)
    {
        var group = await db.Groups.Include(g => g.Members).SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null || !group.Members.Any(m => m.UserId == CurrentUserId)) return NotFound();
        if (group.CreatedById != CurrentUserId && userId != CurrentUserId) return Forbid();
        if (userId == group.CreatedById) return BadRequest(new { message = "Създателят не може да напусне групата. Изтрий групата, ако вече не ти трябва." });
        var hasHistory = await db.Expenses.AnyAsync(e => e.GroupId == groupId && (e.PaidById == userId || e.Shares.Any(s => s.UserId == userId)))
            || await db.Settlements.AnyAsync(s => s.GroupId == groupId && (s.FromUserId == userId || s.ToUserId == userId));
        if (hasHistory) return Conflict(new { message = "Участник с финансови записи не може да бъде премахнат, за да остане историята и балансът коректни." });
        var member = group.Members.SingleOrDefault(m => m.UserId == userId);
        if (member is null) return NotFound();
        db.GroupMembers.Remove(member);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{groupId:guid}/members")]
    public async Task<IActionResult> Members(Guid groupId)
    {
        if (!await IsMember(groupId)) return NotFound();
        var members = await db.GroupMembers.Where(m => m.GroupId == groupId).Select(m => new { m.UserId, m.User.DisplayName, m.User.Email }).ToListAsync();
        return Ok(members);
    }

    [HttpPost("{groupId:guid}/expenses")]
    public async Task<IActionResult> AddExpense(Guid groupId, CreateExpenseRequest request)
    {
        var group = await db.Groups.Include(g => g.Members).SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null || !group.Members.Any(m => m.UserId == CurrentUserId)) return NotFound();
        var memberIds = group.Members.Select(m => m.UserId).ToHashSet();
        if (!ValidateExpense(request, memberIds, out var shares, out var error)) return BadRequest(new { message = error });
        var expense = new Expense { CreatedAtUtc = request.Date?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) ?? DateTime.UtcNow, GroupId = groupId, PaidById = request.PaidById, Description = request.Description.Trim(), Category = string.IsNullOrWhiteSpace(request.Category) ? "Other" : request.Category.Trim(), Amount = request.Amount };
        foreach (var share in shares!) expense.Shares.Add(new ExpenseShare { ExpenseId = expense.Id, UserId = share.Key, Amount = share.Value });
        db.Expenses.Add(expense);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetExpense), new { groupId, expenseId = expense.Id }, new { expense.Id, expense.Description, expense.Category, expense.Amount, expense.PaidById, expense.CreatedAtUtc, Shares = shares!.Select(s => new { UserId = s.Key, Amount = s.Value }) });
    }

    [HttpGet("{groupId:guid}/expenses/{expenseId:guid}")]
    public async Task<IActionResult> GetExpense(Guid groupId, Guid expenseId)
    {
        if (!await IsMember(groupId)) return NotFound();
        var expense = await db.Expenses.AsNoTracking().Where(e => e.GroupId == groupId && e.Id == expenseId)
            .Select(e => new { e.Id, e.Description, e.Category, e.Amount, e.PaidById, PaidBy = e.PaidBy.DisplayName, e.CreatedAtUtc, Shares = e.Shares.Select(s => new { s.UserId, s.User.DisplayName, s.Amount }) })
            .SingleOrDefaultAsync();
        return expense is null ? NotFound() : Ok(expense);
    }

    [HttpPut("{groupId:guid}/expenses/{expenseId:guid}")]
    public async Task<IActionResult> UpdateExpense(Guid groupId, Guid expenseId, CreateExpenseRequest request)
    {
        if (!await IsMember(groupId)) return NotFound();
        var expense = await db.Expenses.Include(e => e.Shares).SingleOrDefaultAsync(e => e.Id == expenseId && e.GroupId == groupId);
        if (expense is null) return NotFound();
        var memberIds = await db.GroupMembers.Where(m => m.GroupId == groupId).Select(m => m.UserId).ToListAsync();
        if (!ValidateExpense(request, memberIds, out var shares, out var error)) return BadRequest(new { message = error });
        expense.Description = request.Description.Trim();
        expense.Category = string.IsNullOrWhiteSpace(request.Category) ? "Other" : request.Category.Trim();
        expense.Amount = request.Amount;
        expense.PaidById = request.PaidById;
        var incoming = shares!;
        foreach (var existing in expense.Shares.ToList())
        {
            if (incoming.TryGetValue(existing.UserId, out var amount)) existing.Amount = amount;
            else db.ExpenseShares.Remove(existing);
        }
        var currentUserIds = expense.Shares.Select(s => s.UserId).ToHashSet();
        foreach (var share in incoming.Where(s => !currentUserIds.Contains(s.Key)))
            expense.Shares.Add(new ExpenseShare { ExpenseId = expense.Id, UserId = share.Key, Amount = share.Value });
        await db.SaveChangesAsync();
        return Ok(new { expense.Id, expense.Description, expense.Category, expense.Amount, expense.PaidById, expense.CreatedAtUtc });
    }

    [HttpDelete("{groupId:guid}/expenses/{expenseId:guid}")]
    public async Task<IActionResult> DeleteExpense(Guid groupId, Guid expenseId)
    {
        if (!await IsMember(groupId)) return NotFound();
        var expense = await db.Expenses.SingleOrDefaultAsync(e => e.Id == expenseId && e.GroupId == groupId);
        if (expense is null) return NotFound();
        db.Expenses.Remove(expense);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{groupId:guid}/expenses")]
    public async Task<IActionResult> Expenses(Guid groupId)
    {
        if (!await IsMember(groupId)) return NotFound();
        var expenses = await db.Expenses.AsNoTracking().Where(e => e.GroupId == groupId).OrderByDescending(e => e.CreatedAtUtc)
            .Select(e => new { e.Id, e.Description, e.Category, e.Amount, e.CreatedAtUtc, PaidBy = e.PaidBy.DisplayName, Shares = e.Shares.Select(s => new { s.UserId, s.User.DisplayName, s.Amount }) }).ToListAsync();
        return Ok(expenses);
    }

    [HttpGet("{groupId:guid}/balances")]
    public async Task<IActionResult> Balances(Guid groupId)
    {
        if (!await IsMember(groupId)) return NotFound();
        var members = await db.GroupMembers.Where(m => m.GroupId == groupId).Select(m => new { m.UserId, m.User.DisplayName }).ToListAsync();
        var totals = members.ToDictionary(m => m.UserId, _ => 0m);
        var expenses = await db.Expenses.Include(e => e.Shares).Where(e => e.GroupId == groupId).ToListAsync();
        foreach (var expense in expenses)
        {
            totals[expense.PaidById] += expense.Amount;
            foreach (var share in expense.Shares) totals[share.UserId] -= share.Amount;
        }
        var settlements = await db.Settlements.Where(s => s.GroupId == groupId).ToListAsync();
        foreach (var payment in settlements) { totals[payment.FromUserId] += payment.Amount; totals[payment.ToUserId] -= payment.Amount; }
        var balances = members.Select(m => new BalanceResult(m.UserId, m.DisplayName, decimal.Round(totals[m.UserId], 2))).ToList();
        return Ok(new { balances, suggestedTransfers = DebtSettlementService.Simplify(balances) });
    }

    [HttpPost("{groupId:guid}/settlements")]
    public async Task<IActionResult> Settle(Guid groupId, CreateSettlementRequest request)
    {
        var group = await db.Groups.Include(g => g.Members).SingleOrDefaultAsync(g => g.Id == groupId);
        if (group is null || !group.Members.Any(m => m.UserId == CurrentUserId)) return NotFound();
        if (request.FromUserId != CurrentUserId) return Forbid();
        if (request.Amount <= 0 || request.Amount > 1_000_000_000m || decimal.Round(request.Amount, 2) != request.Amount || request.FromUserId == request.ToUserId || !group.Members.Any(m => m.UserId == request.FromUserId) || !group.Members.Any(m => m.UserId == request.ToUserId))
            return BadRequest(new { message = "Невалидно плащане или участници." });
        var currentBalances = group.Members.ToDictionary(m => m.UserId, _ => 0m);
        var expenses = await db.Expenses.Include(e => e.Shares).Where(e => e.GroupId == groupId).ToListAsync();
        foreach (var expense in expenses)
        {
            currentBalances[expense.PaidById] += expense.Amount;
            foreach (var share in expense.Shares) currentBalances[share.UserId] -= share.Amount;
        }
        var existingPayments = await db.Settlements.Where(s => s.GroupId == groupId).ToListAsync();
        foreach (var payment in existingPayments) { currentBalances[payment.FromUserId] += payment.Amount; currentBalances[payment.ToUserId] -= payment.Amount; }
        var payable = Math.Min(Math.Max(-currentBalances[request.FromUserId], 0), Math.Max(currentBalances[request.ToUserId], 0));
        if (request.Amount > payable) return Conflict(new { message = "Плащането е по-голямо от текущия дълг между тези участници.", maximumAmount = decimal.Round(payable, 2) });
        db.Settlements.Add(new Settlement { GroupId = groupId, FromUserId = request.FromUserId, ToUserId = request.ToUserId, Amount = request.Amount });
        await db.SaveChangesAsync();
        return Ok(new { message = "Плащането е записано.", request.FromUserId, request.ToUserId, request.Amount });
    }

    [HttpGet("{groupId:guid}/settlements")]
    public async Task<IActionResult> Settlements(Guid groupId)
    {
        if (!await IsMember(groupId)) return NotFound();
        var items = await db.Settlements.AsNoTracking().Where(s => s.GroupId == groupId).OrderByDescending(s => s.PaidAtUtc)
            .Select(s => new { s.Id, s.FromUserId, FromName = db.Users.Where(u => u.Id == s.FromUserId).Select(u => u.DisplayName).First(), s.ToUserId, ToName = db.Users.Where(u => u.Id == s.ToUserId).Select(u => u.DisplayName).First(), s.Amount, s.PaidAtUtc }).ToListAsync();
        return Ok(items);
    }

    private Task<bool> IsMember(Guid groupId) => db.GroupMembers.AnyAsync(m => m.GroupId == groupId && m.UserId == CurrentUserId);

    private static bool ValidateExpense(CreateExpenseRequest request, IReadOnlyCollection<Guid> memberIds, out Dictionary<Guid, decimal>? shares, out string? error)
    {
        shares = null; error = null;
        if (request.Amount <= 0 || request.Amount > 1_000_000_000m || decimal.Round(request.Amount, 2) != request.Amount) error = "Сумата трябва да е между 0,01 и 1 000 000 000,00 и до стотинки.";
        else if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length > 200 || request.Shares is null || request.Shares.Count is < 1 or > 100) error = "Описанието (до 200 символа) и между 1 и 100 участници са задължителни.";
        else if (request.Category?.Trim().Length > 60) error = "Категорията може да е до 60 символа.";
        else if (!memberIds.Contains(request.PaidById) || request.Shares.Any(s => !memberIds.Contains(s.UserId)) || request.Shares.Select(s => s.UserId).Distinct().Count() != request.Shares.Count) error = "Платецът и участниците трябва да са уникални членове на групата.";
        if (error is not null) return false;
        shares = CalculateShares(request);
        if (shares is not null) return true;
        error = "Разпределението не съвпада със сумата или вида му е невалиден.";
        return false;
    }

    private static Dictionary<Guid, decimal>? CalculateShares(CreateExpenseRequest request)
    {
        var result = new Dictionary<Guid, decimal>();
        switch (request.SplitType.Trim().ToLowerInvariant())
        {
            case "equal":
                var totalCents = (long)(request.Amount * 100);
                var each = totalCents / request.Shares.Count;
                var remainder = totalCents % request.Shares.Count;
                for (var i = 0; i < request.Shares.Count; i++) result[request.Shares[i].UserId] = (each + (i < remainder ? 1 : 0)) / 100m;
                return result;
            case "exact":
                if (request.Shares.Any(s => s.Amount is null or < 0 || decimal.Round(s.Amount.Value, 2) != s.Amount.Value) || request.Shares.Sum(s => s.Amount!.Value) != request.Amount) return null;
                foreach (var share in request.Shares) result[share.UserId] = share.Amount!.Value;
                return result;
            case "percentage":
                if (request.Shares.Any(s => s.Percent is null or < 0 or > 100) || request.Shares.Sum(s => s.Percent!.Value) != 100m) return null;
                var centsTotal = (long)(request.Amount * 100m);
                var portions = request.Shares.Select(s =>
                {
                    var raw = centsTotal * s.Percent!.Value / 100m;
                    return (s.UserId, Cents: (long)decimal.Floor(raw), Remainder: raw - decimal.Floor(raw));
                }).ToList();
                var centsLeft = centsTotal - portions.Sum(p => p.Cents);
                for (var i = 0; i < portions.Count; i++)
                    result[portions[i].UserId] = (portions[i].Cents + (portions.OrderByDescending(p => p.Remainder).ThenBy(p => p.UserId).Take((int)centsLeft).Any(p => p.UserId == portions[i].UserId) ? 1 : 0)) / 100m;
                return result;
            default: return null;
        }
    }
}
