using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WhisperStudio.Speech;
using WinRT.Interop;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    // Attach to the entire container, including the space around its template.
    private void QueueContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not Job job)
        {
            args.ItemContainer.ContextFlyout = null;
            return;
        }
        var menu = new MenuFlyout();
        menu.Opening += (_, _) => PopulateFileMenu(menu, job);
        args.ItemContainer.ContextFlyout = menu;
    }

    private void OpenFileMenu(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: Job job } button &&
            Queue.ContainerFromItem(job) is ListViewItem { ContextFlyout: MenuFlyout menu })
            menu.ShowAt(button);
    }

    private void PopulateFileMenu(MenuFlyout menu, Job job)
    {
        menu.Items.Clear();
        int index = jobs.IndexOf(job);
        bool edit = index >= 0 && !Busy && download == null;
        void Add(string label, string icon, bool enabled, Func<Task> action)
        {
            var item = new MenuFlyoutItem { Text = label, Icon = new FontIcon { Glyph = icon }, IsEnabled = enabled };
            item.Click += async (_, _) =>
            {
                if (!jobs.Contains(job)) return;
                try { await action(); }
                catch (Exception ex) { await ShowError(ex); }
            };
            menu.Items.Add(item);
        }

        Add(L.FileOptions + "…", "\uE713", edit, () => EditFileOptionsAsync(job));
        Add(job.Stage == Stage.Complete ? L.TranscribeAgain : L.OnlyThisFile, "\uE768",
            edit && DevicePicker.SelectedItem != null, () => RunOneAsync(job));
        Add(L.ResetFile, "\uE777", edit && job.Customized, () =>
        {
            ApplyFileOptions(job, new());
            return Task.CompletedTask;
        });
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(L.MoveUp, "\uE74A", edit && index > 0, () => MoveFileAsync(job, -1));
        Add(L.MoveDown, "\uE74B", edit && index < jobs.Count - 1, () => MoveFileAsync(job, 1));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(L.ShowInFolder, "\uE8B7", File.Exists(job.Path), async () =>
        {
            var file = await StorageFile.GetFileFromPathAsync(job.Path);
            var options = new Windows.System.FolderLauncherOptions();
            options.ItemsToSelect.Add(file);
            if (!await Windows.System.Launcher.LaunchFolderAsync(await file.GetParentAsync(), options))
                throw new IOException(job.Path);
        });
        Add(L.Remove, "\uE711", job.CanRemove, () => { RemoveQueuedJob(job); return Task.CompletedTask; });
    }

    private Task MoveFileAsync(Job job, int delta)
    {
        int index = jobs.IndexOf(job);
        int target = index + delta;
        if (!Busy && index >= 0 && target >= 0 && target < jobs.Count)
        {
            jobs.Move(index, target);
            Queue.SelectedItem = job;
            Queue.ScrollIntoView(job);
        }
        return Task.CompletedTask;
    }

    private async Task RunOneAsync(Job job)
    {
        if (Busy || download != null || !jobs.Contains(job)) return;
        if (job.Stage == Stage.Complete || job.Recording || job.Archived)
        {
            // Keep the old transcript and any edits available even if the new run fails.
            var copy = new Job(job.Path) { Options = job.Options };
            jobs.Insert(jobs.IndexOf(job) + 1, copy);
            job = copy;
        }
        await RunJobsAsync([job]);
    }

    private void ApplyFileOptions(Job job, JobOptions options)
    {
        if (Busy || !jobs.Contains(job)) return;
        job.Options = options;
        if (job.Stage == Stage.Complete) SaveHistory(job);
        SaveQueue();
    }

    private static Grid Pair(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static ComboBox OptionPicker(string label, object[] items, int selected = 0) => new()
    {
        Header = label, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom,
        ItemsSource = items, SelectedIndex = selected, IsTextSearchEnabled = true
    };

    private static ComboBox FileSwitch(string label, bool? value, bool inherited) =>
        OptionPicker(label, [$"{L.BatchDefault} · {(inherited ? L.On : L.Off)}", L.On, L.Off],
            value == null ? 0 : value.Value ? 1 : 2);

    private static bool? ReadSwitch(ComboBox picker) => picker.SelectedIndex switch { 1 => true, 2 => false, _ => null };

    private static bool TryFileTime(string value, out TimeSpan? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        var parts = value.Trim().Split(':');
        int hours = 0;
        if (parts.Length is < 2 or > 3 ||
            parts.Length == 3 && !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours) ||
            hours > 99999 ||
            !int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) || minutes >= 60 ||
            !double.TryParse(parts[^1].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds) ||
            !double.IsFinite(seconds) || seconds is < 0 or >= 60) return false;
        result = TimeSpan.FromHours(hours) + TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
        return true;
    }

    private static string TimeField(TimeSpan? time) => time is not TimeSpan t ? "" :
        $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}" + (t.Milliseconds == 0 ? "" : $".{t.Milliseconds:000}");

    private async Task EditFileOptionsAsync(Job job, JobOptions? initial = null)
    {
        if (Busy || download != null) return;
        var previous = initial ?? job.Options;
        var duration = await Media.DurationAsync(job.Path, CancellationToken.None);
        if (closing || Busy || !jobs.Contains(job)) return;
        var models = Speech.Model.All.GroupBy(m => m.GroupName)
            .SelectMany(group => group.Where((m, i) => i == 0 || m == Model || m.RemotePath == previous.ModelPath || advanced && m.Cached))
            .ToArray();
        var model = OptionPicker(L.Model, [$"{L.BatchDefault} · {(advanced ? Model.Name : Model.GroupName)}", .. models],
            Array.FindIndex(models, m => m.RemotePath == previous.ModelPath) + 1);
        model.ItemTemplate = ModelPicker.ItemTemplate;
        var language = new ComboBox { Header = L.Spoken, IsTextSearchEnabled = true, HorizontalAlignment = HorizontalAlignment.Stretch };
        var speakers = FileSwitch(L.Identify, previous.Speakers, IdentifySpeakers.IsChecked == true);
        var cleanup = FileSwitch(L.FeatureCleanaudio, previous.Cleanup, CleanAudio.IsChecked == true);
        var terms = new TextBox { Header = L.FileTerms, Text = previous.Terms ?? "", MaxLength = 1000, TextWrapping = TextWrapping.Wrap, MaxHeight = 85 };
        var modelHint = Message("");
        modelHint.FontSize = 12;
        void UpdateLanguages(string? code)
        {
            var selected = model.SelectedItem as Model ?? Model;
            var inherited = DefaultLanguage(selected);
            language.IsEnabled = selected.CanSelectLanguage;
            if (selected.CanSelectLanguage)
            {
                var choices = Language.Search("", selected.Family == ModelFamily.Cohere ? Language.Cohere : Language.Whisper);
                language.ItemsSource = new object[] { $"{L.BatchDefault} · {inherited.Name}" }.Concat(choices).ToArray();
                language.SelectedIndex = code == null ? 0 : Array.FindIndex(choices, l => (l.Code ?? "") == code) + 1;
            }
            else
            {
                language.ItemsSource = new[] { inherited };
                language.SelectedIndex = 0;
            }
            terms.Visibility = selected.Family == ModelFamily.Whisper ? Visibility.Visible : Visibility.Collapsed;
            modelHint.Text = selected.Cached ? "" : $"{L.FirstUse} · {selected.Bytes / 1e6:0} MB";
            modelHint.Visibility = selected.Cached ? Visibility.Collapsed : Visibility.Visible;
        }
        string? LanguageOverride() => language.IsEnabled && language.SelectedItem is Language item ? item.Code ?? "" : null;
        UpdateLanguages(previous.Language);
        model.SelectionChanged += (_, _) => UpdateLanguages(LanguageOverride());

        var start = new TextBox { Header = L.FileStart, PlaceholderText = "00:00:00", Text = TimeField(previous.Start == default ? null : previous.Start) };
        var end = new TextBox { Header = L.FileEnd, PlaceholderText = duration == null ? "hh:mm:ss" : TimeField(duration), Text = TimeField(previous.End) };
        var format = OptionPicker(L.AutoExport, [L.BatchDefault, L.Off, "TXT", "SRT", "VTT"], previous.ExportFormat + 2 ?? 0);
        string? folder = previous.ExportFolder;
        var choose = new Button { Content = L.Folder, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Stretch };
        var location = Message("");
        location.FontSize = 12;
        var error = Message("");
        error.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        var filename = Message(job.Name);
        filename.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var fields = Fields(filename, model, modelHint, language, Pair(speakers, cleanup), terms, Pair(start, end),
            Pair(format, choose), location, error);
        fields.Spacing = 10;
        var scroll = new ScrollViewer { Content = fields, MaxHeight = Math.Min(540, Math.Max(240, Root.ActualHeight - 230)),
            MinWidth = 390, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollMode = ScrollMode.Disabled };
        var dialog = FeatureDialog(L.FileOptions, scroll, L.Save);
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.SecondaryButtonText = L.Transcribe;
        TimeSpan? from = null, to = null;
        void Validate()
        {
            bool customExport = format.SelectedIndex >= 2;
            choose.IsEnabled = customExport;
            location.Text = folder ?? export.Folder ?? "";
            location.Visibility = customExport && location.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            bool valid = TryFileTime(start.Text, out from) && TryFileTime(end.Text, out to) &&
                !(to <= (from ?? TimeSpan.Zero)) && !(from >= duration) && !(to > duration);
            error.Text = !valid ? L.InvalidRange : customExport && location.Text.Length == 0 ? L.FolderHint : "";
            error.Visibility = error.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            dialog.IsPrimaryButtonEnabled = dialog.IsSecondaryButtonEnabled = error.Text.Length == 0;
        }
        start.TextChanging += (_, _) => Validate();
        end.TextChanging += (_, _) => Validate();
        format.SelectionChanged += (_, _) => Validate();
        choose.Click += async (_, _) =>
        {
            try
            {
                var picker = new FolderPicker();
                InitializeWithWindow.Initialize(picker, Handle);
                picker.FileTypeFilter.Add("*");
                if (await picker.PickSingleFolderAsync() is { } selected) folder = selected.Path;
                Validate();
            }
            catch (Exception ex) { error.Text = ex.Message; error.Visibility = Visibility.Visible; }
        };
        Validate();
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None || closing || Busy || !jobs.Contains(job)) return;
        var options = new JobOptions((model.SelectedItem as Model)?.RemotePath, LanguageOverride(),
            ReadSwitch(speakers), ReadSwitch(cleanup),
            terms.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(terms.Text) ? terms.Text.Trim() : null,
            from ?? TimeSpan.Zero, to, format.SelectedIndex == 0 ? null : format.SelectedIndex - 2,
            format.SelectedIndex >= 2 ? folder ?? export.Folder : null);
        ApplyFileOptions(job, options);
        if (result == ContentDialogResult.Secondary) await RunOneAsync(job);
    }
}
