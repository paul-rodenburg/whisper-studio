using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class ModelRow : UserControl
{
    internal Model Item { get; }
    internal event Action<Model>? ActionRequested;
    internal event Action<Model>? DeleteRequested;

    internal ModelRow(Model model)
    {
        InitializeComponent();
        Item = model;
        Title.Text = model.Name;
        AutomationProperties.SetName(DeleteButton, $"Delete {model.Name}");
        AutomationProperties.SetName(Progress, $"Downloading {model.Name}");
    }

    private void Act(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(Item);
    private void Delete(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke(Item);

    internal void Update(bool selected, bool locked, bool downloading, int? percent)
    {
        bool installed = Item.Cached;
        var state = downloading ? percent.HasValue ? $"Downloading {percent}%" : "Preparing download…"
            : installed ? "Installed" : "Available to download";
        Details.Text = $"{Item.Bytes / 1e6:0} MB  ·  {state}";
        SelectedMark.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        Progress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = downloading && percent == null;
        Progress.Value = percent ?? 0;
        ActionButton.Visibility = (selected || Item == Model.Speakers) && installed && !downloading ? Visibility.Collapsed : Visibility.Visible;
        ActionButton.IsEnabled = downloading || !locked;
        ActionLabel.Text = downloading ? "Cancel" : installed ? "Use model" : "Download";
        ActionIcon.Glyph = downloading ? "\uE711" : installed ? "\uE73E" : "\uE896";
        AutomationProperties.SetName(ActionButton, $"{ActionLabel.Text} {Item.Name}");
        DeleteButton.Visibility = installed && !downloading ? Visibility.Visible : Visibility.Collapsed;
        DeleteButton.IsEnabled = !locked;
    }
}
