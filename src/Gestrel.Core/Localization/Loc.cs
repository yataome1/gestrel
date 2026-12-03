using System.Globalization;

namespace Gestrel.Core.Localization;

/// <summary>FR-43: Simplified Chinese and English string tables. Missing keys fall back to English, then the key.</summary>
public static class Loc
{
    private static Dictionary<string, string> s_current = Strings.En;

    public static string Language { get; private set; } = "en";

    public static event Action? Changed;

    /// <summary>"auto" follows the Windows display language.</summary>
    public static void SetLanguage(string? setting)
    {
        var lang = setting switch
        {
            "zh-CN" => "zh-CN",
            "en" => "en",
            _ => CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en",
        };
        Language = lang;
        s_current = lang == "zh-CN" ? Strings.ZhCn : Strings.En;
        Changed?.Invoke();
    }

    public static string T(string key) =>
        s_current.TryGetValue(key, out var v) ? v : Strings.En.TryGetValue(key, out var en) ? en : key;

    public static string T(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);

    public static bool HasKey(string key) => Strings.En.ContainsKey(key);

    /// <summary>
    /// Translates a binding description dynamically when it matches any built-in <c>DefDesc.*</c>
    /// default text (in English or Simplified Chinese), while preserving user-customized text verbatim.
    /// </summary>
    public static string LocalizeDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return string.Empty;

        return s_defaultDescKeys.TryGetValue(description.Trim(), out var key) ? T(key) : description;
    }

    public static IEnumerable<string> Keys => Strings.En.Keys;

    private static readonly Dictionary<string, string> s_defaultDescKeys = BuildDefaultDescMap();

    private static Dictionary<string, string> BuildDefaultDescMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in Strings.En)
        {
            if (k.StartsWith("DefDesc.", StringComparison.Ordinal))
                map[v] = k;
        }

        foreach (var (k, v) in Strings.ZhCn)
        {
            if (k.StartsWith("DefDesc.", StringComparison.Ordinal))
                map[v] = k;
        }

        return map;
    }
}
