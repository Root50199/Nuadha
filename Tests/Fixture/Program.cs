using System.Windows;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Console.Error.WriteLine("diagnostic fixture stderr");
        var application = new Application();
        var extra = new Window { Title = "Secondary fixture", Width = 150, Height = 100 };
        var main = new Window { Title = "Nuadha fixture", Width = 200, Height = 100 };
        application.MainWindow = main;
        application.ShutdownMode = ShutdownMode.OnMainWindowClose;
        extra.Show();
        application.Run(main);
    }
}
