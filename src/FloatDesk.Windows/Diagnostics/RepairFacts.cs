namespace FloatDesk.Windows.Diagnostics;

public enum RepairFactState { Healthy, Fault, Unknown, NotApplicable }

public sealed record RepairFact(string Key, RepairFactState State, string Target, DateTimeOffset ObservedAt);

public enum RepairConfidence { Confirmed, Suspected, Unknown }

public sealed record RepairFinding(string RuleId, int RuleVersion, string FactKey, string Target,
    RepairConfidence Confidence, string? ActionId);
