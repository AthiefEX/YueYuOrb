namespace FloatDesk.Windows.Diagnostics;

public sealed record RepairRule(string Id, int Version, string FactKey, string? ActionId)
{
    public RepairFinding? Match(IReadOnlyList<RepairFact> facts, string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        var relevant = facts.Where(fact => fact.Key == FactKey && fact.Target == target).ToArray();
        if (relevant.Length == 0 || relevant.Any(fact => fact.ObservedAt > DateTimeOffset.UtcNow.AddMinutes(1)
            || fact.ObservedAt < DateTimeOffset.UtcNow.AddMinutes(-10)
            || fact.State is RepairFactState.Unknown or RepairFactState.NotApplicable or RepairFactState.Healthy))
            return null;
        if (!relevant.Any(fact => fact.State == RepairFactState.Fault)) return null;
        return new(Id, Version, FactKey, target, RepairConfidence.Confirmed, ActionId);
    }
}
