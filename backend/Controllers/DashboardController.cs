using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SplitFlow.Api.Data;

namespace SplitFlow.Api.Controllers;

[ApiController, Authorize, Route("api/dashboard")]
public sealed class DashboardController(SplitFlowDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var groupIds = await db.GroupMembers.Where(m => m.UserId == userId).Select(m => m.GroupId).ToListAsync();
        var expenses = await db.Expenses.AsNoTracking().Where(e => groupIds.Contains(e.GroupId))
            .Select(e => new { e.Id, e.GroupId, e.Description, e.Category, e.Amount, e.CreatedAtUtc, e.PaidById, PaidBy = e.PaidBy.DisplayName, Shares = e.Shares.Select(s => new { s.UserId, s.Amount }) })
            .OrderByDescending(e => e.CreatedAtUtc).ToListAsync();
        var payments = await db.Settlements.AsNoTracking().Where(s => groupIds.Contains(s.GroupId)).ToListAsync();
        var balance = 0m;
        foreach (var expense in expenses)
        {
            if (expense.PaidById == userId) balance += expense.Amount;
            var ownShare = expense.Shares.Where(s => s.UserId == userId).Sum(s => s.Amount);
            balance -= ownShare;
        }
        foreach (var payment in payments)
        {
            if (payment.FromUserId == userId) balance += payment.Amount;
            if (payment.ToUserId == userId) balance -= payment.Amount;
        }
        var now = DateTime.UtcNow;
        var sixMonthsAgo = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);
        var monthlySpend = expenses.Where(e => e.CreatedAtUtc >= sixMonthsAgo)
            .GroupBy(e => new { e.CreatedAtUtc.Year, e.CreatedAtUtc.Month })
            .Select(g => new { year = g.Key.Year, month = g.Key.Month, amount = decimal.Round(g.Sum(x => x.Amount), 2) })
            .OrderBy(x => x.year).ThenBy(x => x.month).ToList();
        var byCategory = expenses.GroupBy(e => e.Category)
            .Select(g => new { category = g.Key, amount = decimal.Round(g.Sum(x => x.Amount), 2) })
            .OrderByDescending(x => x.amount).ToList();
        return Ok(new
        {
            groupCount = groupIds.Count,
            totalGroupExpenses = decimal.Round(expenses.Sum(e => e.Amount), 2),
            youAreOwed = decimal.Round(Math.Max(balance, 0), 2),
            youOwe = decimal.Round(Math.Max(-balance, 0), 2),
            monthlySpend,
            categoryBreakdown = byCategory,
            recentExpenses = expenses.Take(10).Select(e => new { e.Id, e.GroupId, e.Description, e.Category, e.Amount, e.CreatedAtUtc, e.PaidBy })
        });
    }
}
