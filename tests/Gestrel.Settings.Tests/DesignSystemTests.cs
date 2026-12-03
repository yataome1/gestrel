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

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Gestrel.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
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

    [Fact]
    public void No_emoji_or_dingbats_in_settings_ui_or_localization()
    {
        var repo = RepoRoot();
        var targets = new List<string>();
        targets.AddRange(Directory.GetFiles(Path.Combine(repo, "src", "Gestrel.Settings"), "*.xaml", SearchOption.AllDirectories));
        targets.AddRange(Directory.GetFiles(Path.Combine(repo, "src", "Gestrel.Settings"), "*.cs", SearchOption.AllDirectories));
        targets.Add(Path.Combine(repo, "src", "Gestrel.Core", "Localization", "Strings.cs"));

        var violations = new List<string>();
        foreach (var file in targets)
        {
            var text = File.ReadAllText(file);
            foreach (var rune in text.EnumerateRunes())
            {
                var cp = rune.Value;
                if ((cp >= 0x1F300 && cp <= 0x1FAFF) || (cp >= 0x2600 && cp <= 0x27BF))
                    violations.Add($"{Path.GetFileName(file)}: U+{cp:X4} ({rune})");
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void No_Segoe_Fluent_Icons_font_glyphs_in_settings_xaml()
    {
        var root = SettingsSourceDir();
        var violations = new List<string>();
        foreach (var file in Directory.GetFiles(root, "*.xaml"))
        {
            var text = File.ReadAllText(file);
            if (text.Contains("Segoe Fluent Icons", StringComparison.Ordinal)
                || text.Contains("Segoe MDL2 Assets", StringComparison.Ordinal))
                violations.Add(Path.GetFileName(file));
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Custom_button_and_checkbox_styles_without_BasedOn_declare_Foreground()
    {
        var appXaml = Path.Combine(SettingsSourceDir(), "App.xaml");
        var doc = XDocument.Load(appXaml);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var violations = new List<string>();

        foreach (var style in doc.Descendants().Where(e => e.Name.LocalName == "Style"))
        {
            var key = style.Attribute(x + "Key")?.Value;
            var targetType = style.Attribute("TargetType")?.Value;
            var basedOn = style.Attribute("BasedOn")?.Value;
            if (string.IsNullOrEmpty(key) || !string.IsNullOrEmpty(basedOn))
                continue;
            if (targetType is not ("Button" or "CheckBox"))
                continue;

            var hasForeground = style.Elements()
                .Any(e => e.Name.LocalName == "Setter" && e.Attribute("Property")?.Value == "Foreground");
            if (!hasForeground)
                violations.Add($"App.xaml Style '{key}' ({targetType}) lacks Foreground setter and will turn black in Dark Mode.");
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void App_xaml_must_not_override_CheckBox_or_RadioButton_with_StaticResource_BasedOn()
    {
        var appXaml = File.ReadAllText(Path.Combine(SettingsSourceDir(), "App.xaml"));
        Assert.DoesNotContain("{StaticResource {x:Type CheckBox}}", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("{StaticResource {x:Type RadioButton}}", appXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Restrained_font_weight_forbids_bold_below_hero_size()
    {
        var root = SettingsSourceDir();
        var violations = new List<string>();

        foreach (var file in Directory.GetFiles(root, "*.xaml"))
        {
            var doc = XDocument.Load(file);
            foreach (var el in doc.Descendants())
            {
                var fw = el.Attribute("FontWeight")?.Value;
                if (fw is "SemiBold" or "Bold")
                {
                    var hasHeroSize = double.TryParse(el.Attribute("FontSize")?.Value, out var size) && size >= 20;
                    if (!hasHeroSize)
                        violations.Add($"{Path.GetFileName(file)}: <{el.Name.LocalName}> uses FontWeight={fw} below hero size (20px).");
                }

                if (el.Name.LocalName == "Setter"
                    && el.Attribute("Property")?.Value == "FontWeight"
                    && el.Attribute("Value")?.Value is "SemiBold" or "Bold")
                {
                    violations.Add($"{Path.GetFileName(file)}: Style/Trigger Setter uses FontWeight={el.Attribute("Value")?.Value}.");
                }
            }
        }

        foreach (var file in Directory.GetFiles(root, "*.xaml.cs"))
        {
            var codeOnly = Regex.Replace(File.ReadAllText(file), @"//[^\r\n]*", "");
            if (Regex.IsMatch(codeOnly, @"\bFontWeights\.(SemiBold|Bold)\b"))
                violations.Add($"{Path.GetFileName(file)}: code-behind assigns FontWeights.SemiBold/Bold.");
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void All_localization_keys_referenced_in_settings_exist_in_Strings()
    {
        var root = SettingsSourceDir();
        var missing = new List<string>();

        foreach (var file in Directory.GetFiles(root, "*.xaml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{l:T\s+([A-Za-z0-9_.]+)\}"))
            {
                var key = m.Groups[1].Value;
                if (!Loc.HasKey(key))
                    missing.Add($"{Path.GetFileName(file)}: {key}");
            }
        }

        foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\bLoc\.T\(\s*""([A-Za-z0-9_.]+)""\s*[,)]"))
            {
                var key = m.Groups[1].Value;
                if (!Loc.HasKey(key))
                    missing.Add($"{Path.GetFileName(file)}: {key}");
            }
        }

        Assert.Empty(missing);
    }
}
