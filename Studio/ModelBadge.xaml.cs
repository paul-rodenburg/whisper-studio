using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WhisperStudio;

public sealed partial class ModelBadge : UserControl
{
    public ModelBadge()
    {
        InitializeComponent();
        DataContextChanged += (_, args) => RefreshLabel(args.NewValue);
        Loaded += (_, _) =>
        {
            // The closed speech picker has room for the name and icon. Show the full label in the list.
            Caption.Visibility = Visibility.Visible;
            for (var parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(this); parent != null;
                 parent = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
            {
                if (parent is ComboBoxItem) break;
                if (parent is ComboBox picker)
                {
                    if (picker.ActualWidth < 320) Caption.Visibility = Visibility.Collapsed;
                    break;
                }
            }
            L.PropertyChanged += LanguageChanged;
            RefreshLabel(DataContext);
        };
        Unloaded += (_, _) => L.PropertyChanged -= LanguageChanged;
    }

    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        RefreshLabel(DataContext);

    private void RefreshLabel(object? item)
    {
        var pick = ModelPicks.For(item);
        Visibility = pick == null ? Visibility.Collapsed : Visibility.Visible;
        if (pick is not { } match) return;
        Icon.Glyph = ModelPicks.Glyph(match.Label);
        var title = ModelPicks.Title(match.Label);
        Caption.Text = match.Task == null ? title : $"{match.Task} · {title}";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, Caption.Text);
        ToolTipService.SetToolTip(this, $"{Caption.Text}\n{L.ModelGuideHint}");
    }
}
