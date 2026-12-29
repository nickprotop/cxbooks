// -----------------------------------------------------------------------
// cxbooks - Search your books and documents from the terminal, built on SharpConsoleUI
//
// Copyright (c) 2026 Nikolaos Protopapas
// License: MIT
// -----------------------------------------------------------------------

using Cxbooks.Library;
using Cxbooks.Reading;
using Cxbooks.UI;
using SharpConsoleUI;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;

namespace Cxbooks;

public static class Program
{
    public static int Main(string[] args)
    {
        // Before the window system: it takes the terminal over as soon as it exists.
        var command = CommandLine.Parse(args);
        if (command.Help || command.Error is not null)
        {
            if (command.Error is { } error) Console.Error.WriteLine("cxbooks: " + error);
            Console.Error.WriteLine(CommandLine.Usage);
            return command.Help ? 0 : 2;
        }

        var folder = command.DataFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cxbooks");
        using var library = new LibraryStore(folder, new PdfReader(), new EpubReader(), new WordReader(), new HtmlReader(), new TextFileReader());
        // Every frame is a picture of the whole screen. Over ssh it can arrive in pieces, and the terminal then shows it only when it is complete.
        IConsoleDriver driver = command.Headless ? new HeadlessConsoleDriver(command.Width, command.Height)
            : new NetConsoleDriver(new NetConsoleDriverOptions { SynchronizedOutput = true });
        var system = new ConsoleWindowSystem(driver, options: new ConsoleWindowSystemOptions(ShowTopPanel: false, ShowBottomPanel: false));
        system.ThemeStateService.SetTheme(Look.Theme());
        new MainWindow(system, new Session(system, library, Path.Combine(folder, "options.json"))).Start(command.Query);
        return system.Run();
    }
}
