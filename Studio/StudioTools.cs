using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WhisperStudio.Speech;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace WhisperStudio;

public sealed class SimpleChoiceConverter : Microsoft.UI.Xaml.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is Model m ? m.GroupName : value?.ToString() ?? "";
    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}

public sealed partial class MainWindow
{
    private sealed record PreferencesV2(bool Advanced = false, bool FileAlerts = false, bool BatchAlerts = false,
        bool Translate = false, bool Summarize = false, string? From = null, string? To = null,
        string Font = "Segoe UI", int FontSize = 24, int Color = 0, int Position = 2);
    private string ExtrasPath => Path.Combine(dataFolder, "studio.json");
    private PreferencesV2 preferences = new();
    private bool studioReady;
    private bool advanced => preferences.Advanced;
    private static Visibility ShowIf(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    private void SavePreferences(PreferencesV2 next)
    {
        try { WriteJson(ExtrasPath, next); preferences = next; }
        catch (Exception ex) { StatusLabel.Text = $"{L.Save} · {ex.Message}"; }
    }

    private void InitializeStudio()
    {
        preferences = ReadLocal(ExtrasPath, new PreferencesV2());
        AdvancedSwitch.IsOn = advanced;
        FileNotify.IsChecked = preferences.FileAlerts;
        BatchNotify.IsChecked = preferences.BatchAlerts;
        studioReady = true;
        ModelPicker.ItemTemplate = (DataTemplate)Root.Resources[advanced ? "ModelChoice" : "SimpleChoice"];
        SetModelChoices(Model);
        InitializePlayback();
        TranslateStudio();
        RefreshStudio();
        RegisterAlerts();
    }

    private void ShutdownStudio()
    {
        UnregisterAlerts();
        waveSource?.Cancel();
        playbackTimer.Stop();
        benchmarkSource?.Cancel();
        restoring?.Cancel();
        ResumeWork();
    }

    private void TranslateStudio()
    {
        ModelsItem.Content = ModelLink.Content = ModelsHeading.Text = U("Models");
        AdvancedSwitch.Header = U("Advanced");
        AdvancedSwitch.OffContent = U("Simple");
        AdvancedSwitch.OnContent = U("Advanced");
        FileNotify.Content = U("FileAlerts");
        BatchNotify.Content = U("BatchAlerts");
        AutomationOptions.Content = U("Automation");
        CompareModelsButton.Content = U("Compare");
        BenchmarkButton.Content = benchmarkSource == null ? U("Benchmark") : L.Cancel;
        StorageButton.Content = U("Storage");
        TechnicalHint.Text = U("PrecisionTip");
        ToolTipService.SetToolTip(AdvancedSwitch, U("PrecisionTip"));
        ToolTipService.SetToolTip(DevicePicker, U("GpuTip"));
        ToolTipService.SetToolTip(WaveBar, U("Wave"));
        ToolTipService.SetToolTip(UseRange, L.FileOptions);
        RetryFile.Content = U("Retry");
        RetryCpu.Content = U("Cpu");
        ToolsButton.Content = U("Tools");
        var menu = new MenuFlyout();
        void Item(string text, RoutedEventHandler action)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += action;
            menu.Items.Add(item);
        }
        Item(U("Uncertain"), UncertainWords);
        Item(U("Speakers"), SpeakerEditor);
        Item(U("Preview"), SubtitlePreview);
        Item(L.FeatureBookmarks, ShowBookmarks);
        menu.Items.Add(new MenuFlyoutSeparator());
        Item(U("Polish"), PolishText);
        Item(U("Chapters"), CreateChapters);
        Item(U("Ask"), AskTranscript);
        menu.Items.Add(new MenuFlyoutSeparator());
        Item(U("CompareText"), CompareTranscripts);
        Item(U("Versions"), ShowVersions);
        ToolsButton.Flyout = menu;
        TranslateUpdates();
        RefreshHardware();
        UpdateResults();
    }

    private void RefreshStudio()
    {
        if (!studioReady) return;
        AdvancedSwitch.IsEnabled = UseFit.IsEnabled = !Busy && download == null && benchmarkSource == null;
        BenchmarkButton.IsEnabled = benchmarkSource != null || !Busy && download == null && DevicePicker.SelectedItem != null;
        CompareModelsButton.IsEnabled = StorageButton.IsEnabled = !Busy && download == null;
        AutomationOptions.IsEnabled = !Busy;
        TechnicalHint.Visibility = ShowIf(advanced);
        PauseButton.Content = pauseGate == null ? U("Pause") : U("Resume");
        FirstFile.IsEnabled = !Busy;
    }

    private void ModeChanged(object sender, RoutedEventArgs args)
    {
        if (!studioReady || Busy) return;
        SavePreferences(preferences with { Advanced = AdvancedSwitch.IsOn });
        if (!advanced)
        {
            foreach (var group in Speech.Model.Catalog.GroupBy(m => m.GroupName))
            {
                var active = ActiveModel(group.First());
                var preferred = group.Contains(active) ? active : group.FirstOrDefault(m => m.Cached) ?? group.First();
                foreach (var row in modelRows) row.ShowVariant(preferred);
            }
        }
        ModelPicker.ItemTemplate = (DataTemplate)Root.Resources[advanced ? "ModelChoice" : "SimpleChoice"];
        SetModelChoices(Model);
        RefreshModels();
        ApplyVariantFilter();
        RefreshStudio();
    }

    private void OpenModels(object sender, RoutedEventArgs args) => Sidebar.SelectedItem = ModelsItem;
    private void DeviceChanged(object sender, SelectionChangedEventArgs args) => RefreshHardware();

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Size, Load;
        public ulong Total, Available, Swap, FreeSwap, Virtual, FreeVirtual, Extended;
    }
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    private Model? suggestion;
    private double budget;
    private static double Estimate(Model m) => .45 + m.Bytes * 1.35 / 1e9;
    private void RefreshHardware()
    {
        if (!studioReady || DevicePicker.SelectedItem is not Device device) return;
        var status = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref status);
        var (free, total) = device.VideoMemory();
        var ram = status.Available / 1e9;
        budget = .75 * (device.IsGpu ? Math.Min(ram, free > 0 ? free / 1e9 : 2) : ram);
        HardwareName.Text = $"{device.Name}   ·   {U("Free")} RAM {ram:0.#} / {status.Total / 1e9:0.#} GB" +
            (total > 0 ? $"   ·   VRAM {free / 1e9:0.#} / {total / 1e9:0.#} GB" : "");
        var names = device.IsGpu ? new[] { ModelPicks.Transcription.Recommended, "Whisper Small", "Whisper Base", "Whisper Tiny" }
                                 : new[] { "Whisper Small", "Whisper Base", "Whisper Tiny" };
        suggestion = names.Select(n => Speech.Model.All.First(m => m.GroupName == n))
            .FirstOrDefault(m => Estimate(m) <= budget);
        HardwareAdvice.Text = $"{U("Fits")} · {suggestion?.GroupName ?? "—"}   ·   {U("Memory")} ≈ {budget:0.#} GB";
        UseFit.Content = L.Use;
        UseFit.Visibility = ShowIf(suggestion != null);
        ToolTipService.SetToolTip(UseFit, suggestion == null ? "" : $"{suggestion.Name} · {suggestion.Bytes / 1e6:0} MB");
    }
    private void UseSuggested(object sender, RoutedEventArgs args)
    {
        if (suggestion == null || Busy || download != null) return;
        SetModelChoices(suggestion);
        WhisperSection.IsExpanded = true;
        modelRows.First(r => r.Item.GroupName == suggestion.GroupName).StartBringIntoView();
    }

    private static ScrollViewer Scroll(UIElement content, int max = 420) => new()
    {
        MaxHeight = max, Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    private async void CompareModels(object sender, RoutedEventArgs args)
    {
        RefreshHardware();
        var rows = Fields(Message(L.ModelGuideHint), Message(U("GpuTip")), Message(U("Reference")));
        var benchmarks = ReadLocal(BenchPath, new Dictionary<string,double>());
        foreach (var row in modelRows)
        {
            var m = row.Item;
            var language = m.FixedLanguage is string code ? Language.Whisper.First(l => l.Code == code).Name :
                m.Family switch { ModelFamily.Whisper => $"{Language.Whisper.Length - 1} · {L.WhisperMode}",
                    ModelFamily.Parakeet => L.Languages25, ModelFamily.Cohere => L.CohereMode, _ => L.DiarizationHint };
            var label = ModelPicks.Transcription.Find(m.GroupName);
            var heading = Message((advanced ? m.Name : m.GroupName) + (label == null ? "" : "   ·   " + ModelPicks.Title(label.Value)));
            heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            var estimate = Estimate(m);
            var reference = m.GroupName switch
            {
                "Cohere Transcribe 2 Nano" => "WER 5.77% · H200 20,472×",
                "Cohere Transcribe 2" => "WER 4.97% · H200 8,718×",
                "NVIDIA Parakeet v3" => "WER 6.95% · H200 14,320×",
                "Whisper Large v3" => "WER 8.24% · A100 ≈ 1×",
                "Whisper Large v3 Turbo" => "A100 ≈ 8×",
                _ when m.GroupName.StartsWith("Whisper Tiny") => "A100 ≈ 10×",
                _ when m.GroupName.StartsWith("Whisper Base") => "A100 ≈ 7×",
                _ when m.GroupName.StartsWith("Whisper Small") => "A100 ≈ 4×",
                _ when m.GroupName.StartsWith("Whisper Medium") => "A100 ≈ 2×",
                _ => ""
            };
            var speed = benchmarks.TryGetValue(BenchKey(m), out var x) ? $"   ·   {U("Benchmark")} {x:0.0}×" : "";
            rows.Children.Add(Pair(heading, Message(reference + speed)));
            rows.Children.Add(Message($"{language}\n{L.Download} {m.Bytes / 1e6:0} MB   ·   RAM/VRAM ≈ {estimate:0.0} GB" +
                (estimate <= budget ? "   ✓" : "   ⚠")));
        }
        await Wide(U("Compare"), Scroll(rows)).ShowAsync();
    }

    private string BenchPath => Path.Combine(dataFolder, "benchmarks.json");
    private string BenchKey(Model m) => $"{DevicePicker.SelectedItem}|{m.RemotePath}";

    private CancellationTokenSource? benchmarkSource;
    private async void Benchmark(object sender, RoutedEventArgs args)
    {
        if (benchmarkSource != null) { benchmarkSource.Cancel(); return; }
        if (Busy || download != null || DevicePicker.SelectedItem is not Device device) return;
        try
        {
            var models = Speech.Model.All.Where(m => m.Cached).ToArray();
            if (models.Length == 0) { await ShowError(new InvalidOperationException(L.FirstUse + " · " + L.Models)); return; }
            var choice = OptionPicker(L.Model, models, Math.Max(0, Array.IndexOf(models, Model)));
            choice.ItemTemplate = ModelPicker.ItemTemplate;
            var inputs = jobs.Where(j => File.Exists(j.Path) && j.Stage != Stage.Running).ToArray();
            var file = OptionPicker(L.File, inputs.Select(j => j.Name).Append(L.Browse).ToArray(), 0);
            if (await FeatureDialog(U("Benchmark"), Fields(Message(U("Sample")), choice, file, Message(device.Name)), U("Benchmark")).ShowAsync() != ContentDialogResult.Primary) return;
            string path;
            if (file.SelectedIndex >= 0 && file.SelectedIndex < inputs.Length) path = inputs[file.SelectedIndex].Path;
            else
            {
                var picker = new FileOpenPicker();
                InitializeWithWindow.Initialize(picker, Handle);
                foreach (var ext in Media.Extensions) picker.FileTypeFilter.Add(ext);
                if (await picker.PickSingleFileAsync() is not { } sample) return;
                path = sample.Path;
            }
            if (Busy || closing) return;
            var model = (Model)choice.SelectedItem;
            using var source = new CancellationTokenSource();
            batch = benchmarkSource = source;
            Refresh();
            BenchmarkButton.Content = L.Cancel;
            BenchResult.Visibility = Visibility.Visible;
            BenchResult.Text = $"{L.Loading} {model.Name}…";
            try
            {
                using var engine = await LoadEngineAsync(model, device, DefaultLanguage(model).Code, false, source);
                BenchResult.Text = L.Transcribing;
                var speed = await MeasureSpeed(engine, path, source.Token);
                var results = ReadLocal(BenchPath, new Dictionary<string,double>());
                results[BenchKey(model)] = speed;
                WriteJson(BenchPath, results);
                BenchResult.Text = $"{model.Name} · {device.Name} · {speed:0.0}×   ·   1 h ≈ {60 / speed:0.#} min";
            }
            catch (OperationCanceledException) { BenchResult.Text = L.Stopped; }
            finally
            {
                batch = benchmarkSource = null;
                if (!closing) { BenchmarkButton.Content = U("Benchmark"); Refresh(); Summary(); }
            }
        }
        catch (Exception ex) { BenchResult.Text = L.Failed; await ShowError(ex); }
    }

    private static Task<double> MeasureSpeed(Transcriber engine, string path, CancellationToken token) => Task.Run(async () =>
    {
        var time = Stopwatch.StartNew();
        var length = TimeSpan.Zero;
        bool speech = false;
        await engine.RunAsync(Media.DecodeAsync(path, token, duration: TimeSpan.FromSeconds(30)), _ => speech = true, t => length = t, token);
        if (!speech) throw new InvalidDataException(L.NoSpeech);
        return length.TotalSeconds / time.Elapsed.TotalSeconds;
    }, token);

    private async void ShowStorage(object sender, RoutedEventArgs args)
    {
        var saved = ReadLocal(PresetsPath, Array.Empty<Preset>());
        var cached = Speech.Model.Catalog.Where(m => m.Cached).ToArray();
        bool Used(Model m) => m == ActiveModel(m) || jobs.Any(j => j.Options.ModelPath == m.RemotePath) ||
            saved.Any(p => p.ModelPath == m.RemotePath || p.SpeakerPath == m.RemotePath);
        var panel = Fields(Message($"{L.Models} · {cached.Sum(m => m.Bytes) / 1e9:0.##} GB   ·   {U("Unused")} · {cached.Where(m => !Used(m)).Sum(m => m.Bytes) / 1e9:0.##} GB"),
            Message(U("UnusedTip")));
        var dialog = Wide(U("Storage"), Scroll(panel));
        Action? remove = null;
        void Row(string name, long size, bool used, Action delete)
        {
            var button = new Button { Content = L.Delete, IsEnabled = !Busy && download == null && textOperation == null, HorizontalAlignment = HorizontalAlignment.Right };
            button.Click += (_, _) => { remove = delete; dialog.Hide(); };
            panel.Children.Add(Pair(Message($"{name} · {size / 1e6:0} MB\n{(used ? U("InUse") : U("Unused"))}"), button));
        }
        foreach (var m in cached.OrderBy(Used)) Row(m.Name, m.Bytes, Used(m), () => ConfirmDeletion(m));
        panel.Children.Add(Message("Ollama · " + (runtimeVersion == null ? L.TextModels + " · " + L.TextRefresh : $"{localModels.Sum(m => m.Size) / 1e9:0.##} GB")));
        foreach (var m in localModels)
            Row(m.Name, m.Size, SameTag(TranslationModel, m.Name) || SameTag(SummaryModel, m.Name),
                async () => await DeleteTextModelAsync(m.Name));
        await dialog.ShowAsync();
        remove?.Invoke();
    }

    private ContentDialog Wide(string title, FrameworkElement content, string? action = null)
    {
        double width = Math.Clamp(Root.ActualWidth - 120, 400, 900);
        content.Width = width - 52;
        var dialog = FeatureDialog(title, content, action);
        dialog.Resources["ContentDialogMaxWidth"] = width;
        return dialog;
    }
}
