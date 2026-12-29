namespace MapConverterApp;

/// <summary>Starts the standalone CCE map layout converter.</summary>
internal static class Program
{
    /// <summary>Optionally opens a local installation passed on the command line.</summary>
    [STAThread]
    private static void Main(string[] args)
    {
        using var game = new ConverterWindow(args.FirstOrDefault());
        game.Run();
    }
}
