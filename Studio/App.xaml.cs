using Microsoft.UI.Xaml;

namespace WhisperStudio;

public partial class App : Application
{
    private Window? window;
    public App()
    {
#if SMOKE_TEST
        File.WriteAllText("artifacts/failure.log", "");
        UnhandledException += (_, e) => File.AppendAllText("artifacts/failure.log", e.Exception.ToString());
#endif
        InitializeComponent();
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Resources["Labels"] = Labels.Current;
        window = new MainWindow();
        window.Activate();
    }
}
