global using static WhisperStudio.InterfaceText;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

internal static class InterfaceText
{
    internal static Labels L => Labels.Current;
    internal static string U(string key) => L.Ui(key);
    internal static string Describe(Exception ex) => ex is SpeechException speech
        ? L.Format(U("Error" + speech.Code), speech.Detail).Trim() : ex.Message;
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
    internal sealed record Appearance(string Language, ElementTheme Theme);
    private static string AppearancePath => Path.Combine(dataFolder, "appearance.json");
    private bool syncingAppearance;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool SetProcessPreferredUILanguages(uint flags, string languages, out uint count);

    // Some controls read .pri resources and others, such as the media buttons, use MUI files. Set both.
    internal static void ApplyControlLanguage(string code)
    {
        var tag = code switch
        {
            "nl" => "nl-NL", "ar" => "ar-SA", "bn" => "bn-IN", "zh" => "zh-CN", "fr" => "fr-FR", "hi" => "hi-IN",
            "id" => "id-ID", "pt" => "pt-BR", "es" => "es-ES", "ur" => "ur-PK", _ => "en-US"
        };
        SetProcessPreferredUILanguages(8 /* MUI_LANGUAGE_NAME */, tag + "\0en-US\0", out _);
        try { Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = tag; }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
    }

    internal static Appearance StartupAppearance()
    {
#if SMOKE_TEST
        if (Environment.GetCommandLineArgs().Contains("--translations-only")) return new("zh", ElementTheme.Default);
        if (!Environment.GetCommandLineArgs().Contains("--restore-only")) return new("en", ElementTheme.Default);
#endif
        return ReadAppearance();
    }

    private static Appearance ReadAppearance()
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
        var saved = StartupAppearance();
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
        ApplyControlLanguage(code);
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
                RefreshUpdateStatus();
                RenderTextModels();
                TranslateStudio();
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
