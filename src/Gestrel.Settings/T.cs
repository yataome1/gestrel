using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using Gestrel.Core.Localization;

namespace Gestrel.Settings;

/// <summary>Live binding source for XAML localisation; refreshes every {l:T ...} when <see cref="Loc.Changed"/> fires.</summary>
public sealed class LocSource : INotifyPropertyChanged
{
    public static LocSource Instance { get; } = new();

    private LocSource() => Loc.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => Loc.T(key);
}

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

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = LocSource.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
