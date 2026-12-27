using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class ModelRow : UserControl
{
    private readonly Model[] variants;
    internal Model Item => variants[VariantPicker.SelectedIndex];
    internal event Action? VariantChanged;
    internal event Action<Model>? ActionRequested;
    internal event Action<Model>? DeleteRequested;

    internal ModelRow(Model[] variants)
    {
        InitializeComponent();
        this.variants = variants;
        Badge.DataContext = variants[0];
        foreach (var model in variants)
            VariantPicker.Items.Add(new ComboBoxItem { Tag = model });
        VariantPicker.SelectedIndex = Math.Max(0, Array.FindIndex(variants, m => m.Cached));
        VariantPicker.SelectionChanged += (_, _) => VariantChanged?.Invoke();
    }

    internal void ShowVariant(Model model)
    {
        int index = Array.IndexOf(variants, model);
        if (index >= 0) VariantPicker.SelectedIndex = index;
    }

    private void Act(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(Item);
    private void Delete(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke(Item);

    internal void ReportProgress(int percent)
    {
        Progress.IsIndeterminate = false;
        Progress.Value = percent;
        Details.Text = $"{L.Downloading} {percent}%";
    }

    internal void Update(Model active, IReadOnlySet<Model> cached, bool locked, Model? download, int? percent, bool advanced)
    {
        bool selected = Item == active, downloading = Item == download;
        VariantPicker.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(VariantPicker, U("PrecisionTip"));
        VariantPicker.IsEnabled = !locked;
        AutomationProperties.SetName(VariantPicker, $"{L.Variant} · {Item.GroupName}");
        foreach (ComboBoxItem option in VariantPicker.Items)
        {
            var model = (Model)option.Tag;
            var mark = model == active ? "✓ " : cached.Contains(model) ? "● " : "";
            string label = $"{mark}{model.Precision} · {model.Bytes / 1e6:0} MB";
            if (option.Content as string != label) option.Content = label;
            AutomationProperties.SetName(option, $"{option.Content} {(model == active ? L.Selected : cached.Contains(model) ? L.Installed : L.Available)}");
        }
        Title.Text = Item.GroupName;
        var language = Item.FixedLanguage is string code ? L.LanguageName(code, code) :
            Item.IsParakeet ? L.Languages25 : null;
        AutomationProperties.SetName(DeleteButton, $"{L.Delete} {Item.Name}");
        AutomationProperties.SetName(Progress, $"{L.Downloading} {Item.Name}");
        bool installed = cached.Contains(Item);
        var state = downloading ? percent.HasValue ? $"{L.Downloading} {percent}%" : L.Preparing
            : installed ? L.Installed : L.Available;
        Details.Text = language == null ? state : $"{language}  ·  {state}";
        if (!advanced && !downloading) Details.Text += $" · {Item.Bytes / 1e6:0} MB";
        SelectedMark.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        Progress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = downloading && percent == null;
        Progress.Value = percent ?? 0;
        ActionButton.Visibility = selected && installed && !downloading ? Visibility.Collapsed : Visibility.Visible;
        ActionButton.IsEnabled = downloading || !locked;
        ActionLabel.Text = downloading ? L.Cancel : installed ? L.Use : L.Download;
        ActionIcon.Glyph = downloading ? "\uE711" : installed ? "\uE73E" : "\uE896";
        AutomationProperties.SetName(ActionButton, $"{ActionLabel.Text} {Item.Name}");
        DeleteButton.Visibility = installed && !downloading ? Visibility.Visible : Visibility.Collapsed;
        DeleteButton.IsEnabled = !locked;
    }
}
