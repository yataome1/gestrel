using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Gestrel.Core.Localization;

namespace Gestrel.Settings.Tests;

/// <summary>
/// Automated guardrails for docs/design-system.md so future UI edits cannot drift back to
/// inconsistent inline styles, missing StaticResource keys, button ellipsis, or IsInitialized guards.
/// </summary>
public sealed class DesignSystemTests
{
    private static string SettingsSourceDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Gestrel.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "Gestrel.Settings");
    }

    [Fact]
    public void All_StaticResource_references_are_defined_in_App_xaml()
    {
        var root = SettingsSourceDir();
        var appXaml = File.ReadAllText(Path.Combine(root, "App.xaml"));
        var defined = Regex.Matches(appXaml, @"x:Key=""([^""]+)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var missing = new List<string>();
        foreach (var file in Directory.GetFiles(root, "*.xaml"))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{StaticResource\s+([A-Za-z0-9_]+)\}"))
            {
                var key = m.Groups[1].Value;
                if (!defined.Contains(key))
                    missing.Add($"{Path.GetFileName(file)}: {key}");
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void Buttons_follow_design_system_without_ad_hoc_accent_borders_or_ellipsis()
    {
        var root = SettingsSourceDir();
        var violations = new List<string>();
        var locRegex = new Regex(@"^\{l:T\s+([A-Za-z0-9_.]+)\}$");

        foreach (var file in Directory.GetFiles(root, "*.xaml"))
        {
            var doc = XDocument.Load(file);
            foreach (var btn in doc.Descendants().Where(e => e.Name.LocalName == "Button"))
            {
                var borderBrush = btn.Attribute("BorderBrush")?.Value ?? "";
                if (borderBrush.Contains("AccentColorBrush", StringComparison.Ordinal))
                    violations.Add($"{Path.GetFileName(file)}: Button uses ad-hoc AccentColorBrush BorderBrush instead of PrimaryButton style.");

                var content = btn.Attribute("Content")?.Value ?? "";
                var m = locRegex.Match(content);
                if (m.Success)
                {
                    var key = m.Groups[1].Value;
                    foreach (var lang in new[] { "en", "zh-CN" })
                    {
                        Loc.SetLanguage(lang);
                        var text = Loc.T(key);
                        if (text.EndsWith('…') || text.EndsWith("...", StringComparison.Ordinal))
                            violations.Add($"{Path.GetFileName(file)} ({lang}): Button text '{key}' = '{text}' must not end with ellipsis.");
                        if (text.StartsWith("+ ", StringComparison.Ordinal))
                            violations.Add($"{Path.GetFileName(file)} ({lang}): Button text '{key}' = '{text}' must not hardcode '+ ' prefix.");
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void No_code_behind_uses_IsInitialized_as_event_guard()
    {
        var root = SettingsSourceDir();
        var violations = new List<string>();
        foreach (var file in Directory.GetFiles(root, "*.xaml.cs"))
        {
            var codeOnly = Regex.Replace(File.ReadAllText(file), @"//[^\r\n]*", "");
            if (Regex.IsMatch(codeOnly, @"\bIsInitialized\b"))
                violations.Add(Path.GetFileName(file));
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void All_xaml_localization_keys_resolve_in_English_and_Chinese()
    {
        var root = SettingsSourceDir();
        var missing = new List<string>();
        foreach (var file in Directory.GetFiles(root, "*.xaml"))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{l:T\s+([A-Za-z0-9_.]+)\}"))
            {
                var key = m.Groups[1].Value;
                foreach (var lang in new[] { "en", "zh-CN" })
                {
                    Loc.SetLanguage(lang);
                    if (Loc.T(key) == key)
                        missing.Add($"{Path.GetFileName(file)} ({lang}): {key}");
                }
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void No_legacy_GroupBox_remains_in_settings_xaml()
    {
        var root = SettingsSourceDir();
        var violations = new List<string>();
        foreach (var file in Directory.GetFiles(root, "*.xaml"))
        {
            var doc = XDocument.Load(file);
            if (doc.Descendants().Any(e => e.Name.LocalName == "GroupBox"))
                violations.Add(Path.GetFileName(file));
        }

        Assert.Empty(violations);
    }
}
