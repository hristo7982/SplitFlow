namespace SplitFlow.Api.Services;

public sealed record BalanceResult(Guid UserId, string DisplayName, decimal NetBalance);
public sealed record TransferResult(Guid FromUserId, string FromName, Guid ToUserId, string ToName, decimal Amount);

public sealed class DebtSettlementService
{
    // Finds an exact minimum-transfer plan. The search is exponential in the worst case,
    // but groups are normally small and zero-sum subgroups prune the search substantially.
    public static List<TransferResult> Simplify(IReadOnlyList<BalanceResult> balances)
    {
        var people = balances.OrderBy(x => x.UserId).ToArray();
        var cents = people.Select(x => decimal.ToInt64(decimal.Round(x.NetBalance * 100m, 0, MidpointRounding.AwayFromZero))).ToArray();
        var path = new List<(int from, int to, long cents)>();
        var best = new List<(int from, int to, long cents)>();
        var seen = new Dictionary<string, int>();
        Search(0);
        return best.Select(t => new TransferResult(people[t.from].UserId, people[t.from].DisplayName,
            people[t.to].UserId, people[t.to].DisplayName, t.cents / 100m)).ToList();

        void Search(int depth)
        {
            var first = Array.FindIndex(cents, x => x != 0);
            if (first < 0)
            {
                if (best.Count == 0 || path.Count < best.Count) best = path.ToList();
                return;
            }
            if (best.Count > 0 && depth >= best.Count) return;
            var key = string.Join(',', cents);
            if (seen.TryGetValue(key, out var previousDepth) && previousDepth <= depth) return;
            seen[key] = depth;
            var triedAmounts = new HashSet<long>();
            var candidates = Enumerable.Range(0, cents.Length)
                .Where(i => cents[i] != 0 && Math.Sign(cents[i]) != Math.Sign(cents[first]))
                .OrderByDescending(i => Math.Abs(cents[i])).ToArray();
            foreach (var other in candidates)
            {
                if (!triedAmounts.Add(cents[other])) continue;
                var transfer = Math.Min(Math.Abs(cents[first]), Math.Abs(cents[other]));
                var from = cents[first] < 0 ? first : other;
                var to = cents[first] > 0 ? first : other;
                var oldFirst = cents[first]; var oldOther = cents[other];
                cents[first] += cents[first] < 0 ? transfer : -transfer;
                cents[other] += cents[other] < 0 ? transfer : -transfer;
                path.Add((from, to, transfer));
                Search(depth + 1);
                path.RemoveAt(path.Count - 1);
                cents[first] = oldFirst; cents[other] = oldOther;
                if (oldFirst + oldOther == 0) break;
            }
        }
    }
}
