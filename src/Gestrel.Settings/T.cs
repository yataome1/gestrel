using System.Windows.Markup;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

/// <summary>XAML localisation: Text="{l:T S.Save}" (FR-43).</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class T : MarkupExtension
{
    public T()
    {
    }

    public T(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
