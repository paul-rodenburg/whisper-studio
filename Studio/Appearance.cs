global using static WhisperStudio.InterfaceText;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace WhisperStudio;

internal static class InterfaceText
{
    internal static Labels L => Labels.Current;
}

public sealed partial class MainWindow
{
    private sealed record InterfaceLanguage(string Code, string Name);
    private static readonly InterfaceLanguage[] Interfaces =
    [
        new("en", "English"), new("nl", "Nederlands"), new("ar", "العربية"),
        new("bn", "বাংলা"), new("zh", "中文 (简体)"), new("fr", "Français"),
        new("hi", "हिन्दी"), new("id", "Bahasa Indonesia"), new("pt", "Português"),
        new("es", "Español"), new("ur", "اردو")
    ];
    private sealed record Appearance(string Language, ElementTheme Theme);
    private string AppearancePath => Path.Combine(dataFolder, "appearance.json");
    private bool syncingAppearance;

    private Appearance ReadAppearance()
    {
        try
        {
            if (File.Exists(AppearancePath) &&
                JsonSerializer.Deserialize<Appearance>(File.ReadAllText(AppearancePath)) is { } saved &&
                Interfaces.Any(i => i.Code == saved.Language) && Enum.IsDefined(saved.Theme)) return saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new("en", ElementTheme.Default);
    }

    private void InitializeAppearance()
    {
        syncingAppearance = true;
        var saved = ReadAppearance();
#if SMOKE_TEST
        if (!Environment.GetCommandLineArgs().Contains("--restore-only")) saved = new("en", ElementTheme.Default);
#endif
        InterfacePicker.ItemsSource = Interfaces;
        InterfacePicker.SelectedItem = Interfaces.First(i => i.Code == saved.Language);
        ApplyLanguage(saved.Language, saved.Theme);
        Root.ActualThemeChanged += (_, _) => UpdateCaption();
        Root.Loaded += (_, _) => { UpdateCaption(); TranslateSettingsItem(); };
        UpdateCaption();
        syncingAppearance = false;
    }

    private void UpdateCaption()
    {
        if (closing || AppWindow?.TitleBar is not { } title) return;
        bool dark = Root.ActualTheme == ElementTheme.Dark;
        title.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        title.ButtonHoverForegroundColor = title.ButtonPressedForegroundColor = title.ButtonForegroundColor;
        title.ButtonBackgroundColor = title.ButtonInactiveBackgroundColor = Colors.Transparent;
        title.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(30, 255, 255, 255) : Windows.UI.Color.FromArgb(20, 0, 0, 0);
        title.ButtonPressedBackgroundColor = title.ButtonHoverBackgroundColor;
    }

    private void TranslateSettingsItem()
    {
        if (Sidebar.SettingsItem is not NavigationViewItem item) return;
        item.Content = L.Settings;
        AutomationProperties.SetName(item, L.Settings);
        ToolTipService.SetToolTip(item, L.Settings);
    }

    private void ApplyLanguage(string code, ElementTheme theme)
    {
        L.Switch(code);
        Root.Language = code;
        Sidebar.FlowDirection = code is "ar" or "ur" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LanguagePanel.FlowDirection = Sidebar.FlowDirection;
        TranslateSettingsItem();
        ThemePicker.ItemsSource = new[] { L.System, L.Light, L.Dark };
        ThemePicker.SelectedIndex = (int)theme;
        Root.RequestedTheme = theme;
    }

    private async void AppearanceChanged(object sender, SelectionChangedEventArgs args)
    {
        if (syncingAppearance || InterfacePicker.SelectedItem is not InterfaceLanguage language ||
            ThemePicker.SelectedIndex < 0) return;
        var theme = (ElementTheme)ThemePicker.SelectedIndex;
        syncingAppearance = true;
        try
        {
            if (language.Code != L.Code)
            {
                ApplyLanguage(language.Code, theme);
                RefreshVersionLabel();
                if (progressText != null) EtaLabel.Text = progressText();
                if (updateStatusText != null) UpdateStatus.Text = updateStatusText();
                LanguageLabel.Text = SelectedLanguage.Name;
                foreach (var job in jobs) job.Translate();
                SyncOptions();
                Refresh();
                Summary();
            }
            else Root.RequestedTheme = theme;
            UpdateCaption();
            WriteJson(AppearancePath, new Appearance(language.Code, theme));
        }
        catch (Exception ex) { await ShowError(ex); }
        finally { syncingAppearance = false; }
    }
}

