using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Velopack;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private CancellationTokenSource? restoring;
    private Func<CancellationToken, Task<PublishedVersion[]>> loadVersions = ReleaseCatalog.ListAsync;

    private void TranslateUpdates()
    {
        PrereleaseTitle.Text = U("Prereleases");
        PrereleaseHint.Text = U("PrereleasesTip");
        EarlierTitle.Text = U("EarlierVersions");
        EarlierHint.Text = U("EarlierTip");
        ChooseVersion.Content = restoring == null ? U("ChooseVersion") : L.Cancel;
    }

    private void RefreshUpdateControls()
    {
        if (closing) return;
        bool idle = !checkingUpdates && restoring == null;
        CheckUpdatesButton.IsEnabled = Prereleases.IsEnabled = idle;
        ChooseVersion.IsEnabled = !checkingUpdates;
        ChooseVersion.Content = restoring == null ? U("ChooseVersion") : L.Cancel;
    }

    private async void PrereleasesChanged(object sender, RoutedEventArgs args)
    {
        if (syncingUpdates) return;
        updatePreferences = updatePreferences with { Prereleases = Prereleases.IsOn };
        updates = new(new ReleaseSource(Prereleases.IsOn));
        updateStatusText = null;
        UpdateStatus.Visibility = Visibility.Collapsed;
        try { SaveUpdatePreferences(); } catch (Exception ex) { await ShowError(ex); }
    }

    private SemanticVersion RunningVersion => updates.CurrentVersion ?? SemanticVersion.Parse(InstalledVersion);

    private async void ChooseVersionClick(object sender, RoutedEventArgs args)
    {
        if (restoring != null) { restoring.Cancel(); return; }
        if (checkingUpdates || closing) return;
        if (Busy || live) { SetUpdateStatus(() => L.Busy); return; }
        using var source = new CancellationTokenSource();
        restoring = source;
        RefreshUpdateControls();
        try { await RestoreVersionAsync(source.Token); }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { if (!closing) SetUpdateStatus(() => L.Stopped); }
        catch (Exception ex)
        {
            if (!closing)
            {
                SetUpdateStatus(() => U("VersionsFailed"));
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
        finally
        {
            restoring = null;
            RefreshUpdateControls();
        }
    }

    private async Task RestoreVersionAsync(CancellationToken token)
    {
        SetUpdateStatus(() => L.CheckingUpdates);
        var current = RunningVersion;
        var earlier = (await loadVersions(token)).Where(v => v.Version < current).ToArray();
        if (closing) return;
        updateStatusText = null;
        UpdateStatus.Visibility = Visibility.Collapsed;
        if (earlier.Length == 0) { SetUpdateStatus(() => U("NoEarlier")); return; }

        var list = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 210,
            ItemsSource = earlier.Select(v => $"{v.Version}  ·  {v.Date.ToLocalTime().ToString("d", L.Culture)}" +
                (v.Prerelease ? $"  ·  {U("Prerelease")}" : "")).ToArray() };
        var notes = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var hint = Message("");
        var dialog = Wide(U("EarlierVersions"), Fields(list, notes, hint), U("Restore"));
        PublishedVersion Selected() => earlier[Math.Max(0, list.SelectedIndex)];
        bool CanInstall() => updates.IsInstalled && Selected().Installable;
        list.SelectionChanged += (_, _) =>
        {
            var view = MarkdownView(string.IsNullOrWhiteSpace(Selected().Notes) ? L.NoReleaseNotes : Selected().Notes);
            view.MaxHeight = 170;
            ((StackPanel)view.Content).HorizontalAlignment = HorizontalAlignment.Left;
            notes.Content = view;
            dialog.PrimaryButtonText = CanInstall() ? U("Restore") : U("OpenGitHub");
            hint.Text = CanInstall() ? U("RestoreHint") : Selected().Installable ? L.UseVelopackSetup : U("ManualVersion");
        };
        list.SelectedIndex = 0;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || closing) return;
        var version = Selected();
        if (!CanInstall())
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(version.Page));
            return;
        }

        SetUpdateStatus(() => L.CheckingUpdates);
        if (await ReleaseCatalog.FindAsync(version, token) is not var (manager, update)) throw new InvalidDataException(version.Tag);
        await manager.DownloadUpdatesAsync(update, percent =>
            DispatcherQueue.TryEnqueue(() =>
            {
                if (restoring?.Token == token && !token.IsCancellationRequested)
                    SetUpdateStatus(() => L.Format(L.DownloadingUpdate, percent / 100d));
            }), token);
        token.ThrowIfCancellationRequested();
        if (closing) return;
        var ready = L.Format(U("RestoreReady"), version.Version);
        SetUpdateStatus(() => L.Format(U("RestoreReady"), version.Version));
        // A transcription may have started during the download. Choosing the version again reuses the package.
        if (Busy || live) return;
        if (await FeatureDialog(ready, Message(U("RestoreHint")), L.RestartNow).ShowAsync() != ContentDialogResult.Primary ||
            Busy || live || closing) return;

        // Otherwise the restored version would update itself straight away, or reopen the first-run guide.
        updatePreferences = updatePreferences with { Automatic = false, SeenVersion = version.Version.ToString() };
        SaveUpdatePreferences();
        RememberTranscriptionSettings();
        SaveQueue();
        ollama.Dispose();
        manager.ApplyUpdatesAndRestart(update.TargetFullRelease);
    }
}
