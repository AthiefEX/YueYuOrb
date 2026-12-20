namespace FloatDesk.Windows.Diagnostics;

public sealed class EnvironmentRepairException(string code) : InvalidOperationException(code)
{
    public string Code { get; }=code;
}
