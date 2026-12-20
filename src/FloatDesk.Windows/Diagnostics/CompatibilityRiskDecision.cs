using System.Text.Json;

namespace FloatDesk.Windows.Diagnostics;

public enum CompatibilityRiskDecision { Pending, Confirmed, Skipped }

/// <summary>A decision applies only to the exact warnings observed in this settings session.</summary>
public sealed class CompatibilityRiskDecisionStore
{
    private string? _fingerprint;
    private CompatibilityRiskDecision _decision;

    public CompatibilityRiskDecision For(CompatibilityReport report) =>
        _fingerprint == Fingerprint(report) ? _decision : CompatibilityRiskDecision.Pending;

    public void Set(CompatibilityReport report, CompatibilityRiskDecision decision)
    {
        _fingerprint = Fingerprint(report);
        _decision = decision;
    }

    public void Clear() { _fingerprint = null; _decision = CompatibilityRiskDecision.Pending; }

    public bool AllowsInstallation(CompatibilityReport report) =>
        !report.InstallationBlocked &&
        (!report.RequiresAcknowledgement || For(report) == CompatibilityRiskDecision.Confirmed);

    private static string Fingerprint(CompatibilityReport report) => JsonSerializer.Serialize(
        report.Findings.Where(f => f.RequiresAcknowledgement)
            .Select(f => new { f.Code, f.Evidence, f.Recommendation, f.BlocksInstallation })
            .OrderBy(f => f.Code, StringComparer.Ordinal)
            .ThenBy(f => f.Evidence, StringComparer.Ordinal));
}
