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

    public static IEnumerable<string> Keys => Strings.En.Keys;
}
