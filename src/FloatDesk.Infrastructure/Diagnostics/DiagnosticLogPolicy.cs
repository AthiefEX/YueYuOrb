using System.Text.Json;
using System.Text.RegularExpressions;

namespace FloatDesk.Infrastructure.Diagnostics;

public static partial class DiagnosticLogPolicy
{
    private static readonly HashSet<string> TechnicalStrings = new(["code","errorCode","errorType","exceptionType","innerErrorType","stage","operation","appVersion","osVersion","runtimeVersion","processArchitecture","osArchitecture","uiCulture","mode","provider","backend","windowType","reason","source","sniMode","role","state","theme","action","status"],StringComparer.OrdinalIgnoreCase);
    public static string EventName(string name) => EventPattern().IsMatch(name) && !SecretPattern().IsMatch(name) ? name : "diagnostic.event";
    internal static bool IsLogFile(string path) => LogFilePattern().IsMatch(Path.GetFileName(path));
    public static Dictionary<string,object?> Sanitize(IReadOnlyDictionary<string,object?>? properties)
    {
        var safe = new Dictionary<string,object?>(); if(properties is null) return safe;
        foreach(var (key,original) in properties.Take(48))
        {
            if(!EventPattern().IsMatch(key) || SensitiveName().IsMatch(key)) continue;
            object? value = original;
            if(value is JsonElement element) value=element.ValueKind switch {JsonValueKind.String=>element.GetString(),JsonValueKind.True=>true,JsonValueKind.False=>false,JsonValueKind.Number=>element.TryGetInt64(out var number)?number:element.GetDouble(),JsonValueKind.Array when key.Equals("stack",StringComparison.OrdinalIgnoreCase)=>element.EnumerateArray().Where(item=>item.ValueKind==JsonValueKind.String).Take(12).Select(item=>item.GetString()??"").ToArray(),_=>null};
            if(value is bool or byte or sbyte or short or ushort or int or uint or long or ulong or decimal) safe[key]=value;
            else if(value is double d && double.IsFinite(d)) safe[key]=d;
            else if(value is float f && float.IsFinite(f)) safe[key]=f;
            else if(value is Guid id) safe[key]=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(id.ToByteArray()))[..12];
            else if(value is string hash && key.EndsWith("Id",StringComparison.OrdinalIgnoreCase) && hash.Length==12 && hash.All(char.IsAsciiHexDigit)) safe[key]=hash;
            else if(value is string text && TechnicalStrings.Contains(key) && SafeText(text)) safe[key]=text;
            else if(key.Equals("stack",StringComparison.OrdinalIgnoreCase) && value is IEnumerable<string> frames) safe[key]=frames.Where(SafeText).Take(12).ToArray();
        }
        return safe;
    }
    private static bool SafeText(string text)=>text.Length is >0 and <=240 && TechnicalPattern().IsMatch(text) && !SecretPattern().IsMatch(text);
    [GeneratedRegex("^[A-Za-z0-9_.-]{1,96}$",RegexOptions.CultureInvariant)] private static partial Regex EventPattern();
    [GeneratedRegex(@"^app-[0-9]{8}(?:-[0-9]{3})?\.log$",RegexOptions.CultureInvariant)] private static partial Regex LogFilePattern();
    [GeneratedRegex("password|secret|credential|token|cookie|authorization|content|message|text|title|path|url|uri|query|user|computer|machine|argument|clipboard|transcript|prompt|key",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)] private static partial Regex SensitiveName();
    [GeneratedRegex("^[A-Za-z0-9_.:+ <>`-]+$",RegexOptions.CultureInvariant)] private static partial Regex TechnicalPattern();
    [GeneratedRegex("sk-[A-Za-z0-9_-]{12,}|ghp_[A-Za-z0-9]+|github_pat_|Bearer |PRIVATE KEY",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)] private static partial Regex SecretPattern();
}
