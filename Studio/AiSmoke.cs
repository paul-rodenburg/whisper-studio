#if SMOKE_TEST
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using WhisperStudio.Speech;

namespace WhisperStudio;

internal sealed class TestChatHandler : HttpMessageHandler
{
    internal static string? Failing;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        static HttpResponseMessage Reply(object data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };
        if (request.RequestUri!.AbsolutePath.EndsWith("version")) return Reply(new { version = "test" });
        if (Failing == "show" && request.RequestUri.AbsolutePath.EndsWith("show")) throw new HttpRequestException("Test");
        if (request.RequestUri.AbsolutePath.EndsWith("show")) return Reply(new { capabilities = new[] { "completion" } });
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var messages = body.RootElement.GetProperty("messages");
        var instruction = messages[0].GetProperty("content").GetString()!;
        if (Failing != null && instruction.StartsWith(Failing)) throw new HttpRequestException("Test");
        string text = instruction.StartsWith("Correct") ? "{\"lines\":[\"Hello!\",\"Goodbye.\"]}" :
            instruction.StartsWith("Translate professionally") ? "Dag" :
            instruction.StartsWith("Translate") ? "{\"translations\":[\"Hallo\",\"Dag\"]}" :
            instruction.StartsWith("Summarize") ? "## Greetings" : "{\"items\":[{\"id\":1,\"text\":\"Farewell\"}]}";
        return Reply(new { message = new { content = text } });
    }
}

public sealed partial class MainWindow
{
    private async Task TestAiAsync()
    {
        var before = studioOptions;
        var old = preferences;
        void Note(string s) => File.AppendAllText("artifacts/smoke.log", s + "\n");
        async Task Dialog(string name, bool save = false)
        {
            for (int i = 0; i < 80 && !OpenElements().OfType<ContentDialog>().Any(); i++) await Task.Delay(60);
            var dialog = OpenElements().OfType<ContentDialog>().FirstOrDefault() ?? throw new Exception(name + " failed to open.");
            await Task.Delay(250);
            if (name == "guided" && ChildrenOf(dialog).OfType<TextBlock>().Any(t => t.Text.Contains("**"))) throw new Exception("Onboarding shows raw Markdown.");
            if (name is "guided" or "automation" or "studio-compare" or "studio-subtitles" or "studio-speakers")
                await Capture(name, dialog);
            if (save)
            {
                var button = ChildrenOf(dialog).OfType<Button>().First(b => b.Name == "PrimaryButton");
                ((IInvokeProvider)FrameworkElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();
            }
            else dialog.Hide();
            await Task.Delay(450);
            Note(name);
        }
        try
        {
            studioOptions = studioOptions with { TranslationModel = "qwen3:4b", SummaryModel = "qwen3:4b" };
            preferences = preferences with { Translate = true, Summarize = true, From = "en", To = "nl" };
            string folder = Path.Combine(dataFolder, "Exports", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var job = new Job(Path.GetFullPath("artifacts/test.mp4")) { Options = new(ExportFormat: 1, ExportFolder: folder) };
            jobs.Add(job);
            Queue.SelectedItem = job;
            job.Cues.Add(new(TimeSpan.Zero, TimeSpan.FromSeconds(4), "hello", "A", [new("hello", TimeSpan.Zero, TimeSpan.FromSeconds(1), .3f)]));
            job.Cues.Add(new(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(7), "goodbye", "B"));
            TestChatHandler.Failing = "Summarize";
            await FinishJobAsync(job);
            if (job.Error == null || job.Translation == null || Directory.GetFiles(folder).Length != 2) throw new Exception("AI failure was not reported.");
            TestChatHandler.Failing = null;
            await FinishJobAsync(job); // Retry must add only the missing summary.
            if (job.Error != null || Directory.GetFiles(folder).Length != 3 ||
                !File.ReadAllText(Path.Combine(folder, "test-translation.srt")).Contains("Hallo") ||
                !File.ReadAllText(Path.Combine(folder, "test-summary.md")).Contains("Greetings"))
                throw new Exception(job.Error ?? "Automatic exports failed.");
            Refresh();
            await Task.Delay(300);
            ConfigureAutomation(this, null!); await Dialog("automation");
            SpeakerEditor(this, null!); await Dialog("studio-speakers", true);
            if (job.SpeakerColors.Count != 2) throw new Exception("Speaker colors were not saved.");
            SubtitlePreview(this, null!); await Dialog("studio-subtitles", true);
            UncertainWords(this, null!); await Dialog("uncertain");
            player.Pause();
            TestChatHandler.Failing = "show";
            PolishText(this, null!); await Dialog("offline", true);
            if (!ReferenceEquals(Sidebar.SelectedItem, ModelsItem) || !TextModelsSection.IsExpanded) throw new Exception("Ollama error did not lead to Models.");
            TestChatHandler.Failing = null;
            Sidebar.SelectedItem = TranscribeItem;
            while (textOperation != null || catalogRequest != null) await Task.Delay(100);
            PolishText(this, null!); await Dialog("polish", true);
            if (job.Cues[0].Text != "Hello!" || job.Cues[0].Words != null) throw new Exception("Correction failed.");
            CreateChapters(this, null!); await Dialog("chapters", true);
            if (job.Bookmarks.Single().At != job.Cues[1].Start) throw new Exception("Chapter failed.");
            Analyze("What happened?"); await Dialog("question");
            ShowVersions(this, null!); await Dialog("versions");
            CompareTranscripts(this, null!); await Dialog("compared");
            Sidebar.SelectedItem = ModelsItem;
            CompareModels(this, null!); await Dialog("studio-compare");
            ShowStorage(this, null!); await Dialog("storage");
            var tour = ShowOnboardingAsync(); await Dialog("guided"); await tour;
            Note("Automatic exports, AI fixtures and review dialogs PASS");
        }
        finally
        {
            studioOptions = before;
            SavePreferences(old);
        }
    }
}
#endif
