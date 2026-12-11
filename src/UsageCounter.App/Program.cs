using Velopack;

namespace UsageCounter.App;

/// <summary>Custom entry point: Velopack must run before anything else (install/update hooks exit here).</summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        VelopackApp.Build().Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
