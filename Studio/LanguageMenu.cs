using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private Language whisperLanguage = Language.Whisper[0];
    private Language cohereLanguage = Language.Cohere[0];
    private Language SelectedLanguage => DefaultLanguage(Model);
    private Language DefaultLanguage(Model model) => model.FixedLanguage is string code
        ? Language.Whisper.First(l => l.Code == code) : model.Family switch
    {
        ModelFamily.Parakeet => Language.Parakeet[0],
        ModelFamily.Cohere => cohereLanguage,
        _ => whisperLanguage
    };

    private void LanguageMenuOpened(object sender, object args)
    {
        LanguageSearch.Text = "";
        UpdateLanguages();
        LanguageSearch.Focus(FocusState.Programmatic);
    }

    private void FilterLanguages(object sender, TextChangedEventArgs args) => UpdateLanguages();

    private void UpdateLanguages()
    {
        var available = Model.Family == ModelFamily.Cohere ? Language.Cohere : Language.Whisper;
        var results = Language.Search(LanguageSearch.Text, available);
        LanguageResults.ItemsSource = results;
        NoLanguages.Visibility = results.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (results.Length == 0) return;
        LanguageResults.SelectedItem = string.IsNullOrWhiteSpace(LanguageSearch.Text) ? SelectedLanguage : results[0];
        LanguageResults.ScrollIntoView(LanguageResults.SelectedItem);
    }

    private void SearchKeyDown(object sender, KeyRoutedEventArgs e) => e.Handled = HandleLanguageKey(e.Key);

    private bool HandleLanguageKey(VirtualKey key)
    {
        switch (key)
        {
            case VirtualKey.Up:
            case VirtualKey.Down:
                int count = LanguageResults.Items.Count;
                if (count > 0)
                {
                    int delta = key == VirtualKey.Up ? -1 : 1;
                    LanguageResults.SelectedIndex = Math.Clamp(LanguageResults.SelectedIndex + delta, 0, count - 1);
                    LanguageResults.ScrollIntoView(LanguageResults.SelectedItem);
                }
                return true;
            case VirtualKey.Enter:
                if (LanguageResults.SelectedItem is Language selected) SelectLanguage(selected);
                return true;
            case VirtualKey.Escape:
                LanguageMenu.Hide();
                return true;
            default:
                return false;
        }
    }

    private void LanguageClicked(object sender, ItemClickEventArgs e) => SelectLanguage((Language)e.ClickedItem);

    private void SelectLanguage(Language language)
    {
        if (!Model.CanSelectLanguage) return;
        if (Model.Family == ModelFamily.Cohere) cohereLanguage = language;
        else whisperLanguage = language;
        LanguageLabel.Text = language.Name;
        LanguageMenu.Hide();
    }
}
