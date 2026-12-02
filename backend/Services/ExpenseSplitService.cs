using SplitFlow.Api.Contracts;

namespace SplitFlow.Api.Services;

public sealed class ExpenseSplitService
{
    public bool TryCalculate(CreateExpenseRequest request, IReadOnlyCollection<Guid> memberIds,
        out Dictionary<Guid, decimal>? shares, out string? error)
    {
        shares = null;
        error = null;
        if (request.Amount <= 0 || request.Amount > 1_000_000_000m || decimal.Round(request.Amount, 2) != request.Amount)
            error = "Сумата трябва да е между 0,01 и 1 000 000 000,00 и до стотинки.";
        else if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length > 200 || request.Shares is null || request.Shares.Count is < 1 or > 100)
            error = "Описанието (до 200 символа) и между 1 и 100 участници са задължителни.";
        else if (request.Category?.Trim().Length > 60)
            error = "Категорията може да е до 60 символа.";
        else if (!memberIds.Contains(request.PaidById) || request.Shares.Any(s => !memberIds.Contains(s.UserId)) || request.Shares.Select(s => s.UserId).Distinct().Count() != request.Shares.Count)
            error = "Платецът и участниците трябва да са уникални членове на групата.";
        if (error is not null) return false;
        shares = Calculate(request);
        if (shares is not null) return true;
        error = "Разпределението не съвпада със сумата или вида му е невалиден.";
        return false;
    }

    private static Dictionary<Guid, decimal>? Calculate(CreateExpenseRequest request)
    {
        var result = new Dictionary<Guid, decimal>();
        switch (request.SplitType?.Trim().ToLowerInvariant())
        {
            case "equal":
                var cents = decimal.ToInt64(request.Amount * 100m);
                var each = cents / request.Shares.Count;
                var remainder = cents % request.Shares.Count;
                for (var i = 0; i < request.Shares.Count; i++) result[request.Shares[i].UserId] = (each + (i < remainder ? 1 : 0)) / 100m;
                return result;
            case "exact":
                if (request.Shares.Any(s => s.Amount is null or < 0 || decimal.Round(s.Amount.Value, 2) != s.Amount.Value) || request.Shares.Sum(s => s.Amount!.Value) != request.Amount) return null;
                foreach (var share in request.Shares) result[share.UserId] = share.Amount!.Value;
                return result;
            case "percentage":
                if (request.Shares.Any(s => s.Percent is null or < 0 or > 100) || request.Shares.Sum(s => s.Percent!.Value) != 100m) return null;
                var totalCents = decimal.ToInt64(request.Amount * 100m);
                var portions = request.Shares.Select(s =>
                {
                    var raw = totalCents * s.Percent!.Value / 100m;
                    return (s.UserId, Cents: decimal.ToInt64(decimal.Floor(raw)), Remainder: raw - decimal.Floor(raw));
                }).ToList();
                var remainingCents = totalCents - portions.Sum(p => p.Cents);
                var extraCentIds = portions.OrderByDescending(p => p.Remainder).ThenBy(p => p.UserId).Take((int)remainingCents).Select(p => p.UserId).ToHashSet();
                foreach (var portion in portions) result[portion.UserId] = (portion.Cents + (extraCentIds.Contains(portion.UserId) ? 1 : 0)) / 100m;
                return result;
            default:
                return null;
        }
    }
}
