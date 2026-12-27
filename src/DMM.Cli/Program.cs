// Command line front end for DMM.Core
using DMM.Core.Engine;
using DMM.Core.Game;
using DMM.Core.Logging;
using DMM.Core.State;

namespace DMM.Cli;

internal static class Program
{
    private const string Usage = """
        Usage: dmm-cli <game folder> <command>

          status              show the state of the game files and the load order
          setup               prepare unmodded game files for mods, keeping copies of the originals
          add <file>...       add .mgsv or .zip mods to the end of the load order
          remove <mod>        take a mod out of the load order
          enable <mod>        switch a mod on
          disable <mod>       switch a mod off
          apply [--force]     write the load order to the game files; --force overwrites changes made by other tools
          restore             put the retail game files back

        <mod> is a name or id shown by status. add, remove, enable and disable change the game only after apply.
        """;

    private static int Main(string[] args)
    {
        if (args.Length < 2 || !ValidArguments(args[1], args[2..]))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        Log.Line += (level, message) =>
        {
            if (level != LogLevel.Debug)
                (level == LogLevel.Info ? Console.Out : Console.Error).WriteLine(message);
        };
        try
        {
            using DmmManager manager = DmmManager.Open(args[0]);
            if (manager.StartupNote is { } note)
                Console.Error.WriteLine(note);
            Run(manager, args[1], args[2..]);
            return 0;
        }
        catch (Exception e)
        {
            // parallel steps wrap their errors; show the first real one
            Exception error = e is AggregateException { InnerExceptions.Count: > 0 } a ? a.Flatten().InnerExceptions[0] : e;
            Console.Error.WriteLine("Error: " + error.Message);
            return 1;
        }
    }

    private static bool ValidArguments(string command, string[] rest) => command switch
    {
        "status" or "setup" or "restore" => rest.Length == 0,
        "add" => rest.Length > 0,
        "remove" or "enable" or "disable" => rest.Length == 1,
        "apply" => rest is [] or ["--force"],
        _ => false,
    };

    private static void Run(DmmManager manager, string command, string[] rest)
    {
        switch (command)
        {
            case "status":
                ShowStatus(manager);
                break;
            case "setup":
                manager.Setup(keepRetailCopies: true);
                break;
            case "add":
                manager.AddMods(rest.Select(Path.GetFullPath)); // the library remembers where each .mgsv is
                break;
            case "remove":
                manager.RemoveMod(manager.ResolveId(rest[0]));
                break;
            case "enable" or "disable":
                manager.SetEnabled(manager.ResolveId(rest[0]), command == "enable");
                break;
            case "apply":
                manager.Apply(force: rest.Length > 0);
                break;
            case "restore":
                Restore(manager);
                break;
        }
    }

    // without usable retail copies a restore takes two runs, with a Steam verify between them
    private static void Restore(DmmManager manager)
    {
        if (manager.State?.AwaitingSteamVerify == true)
            Console.WriteLine(manager.FinishRestoreRetail());
        else if (manager.BeginRestoreRetail())
            Console.WriteLine("The game files are retail again.");
        else
            Console.WriteLine($"Mods removed. {manager.Layout.RetailFilesHint}, then run restore again to finish.");
    }

    private static void ShowStatus(DmmManager manager)
    {
        GameStatus status = manager.Status();
        Console.WriteLine($"Game version {status.GameVersion}, {status.State}: {status.Detail}");
        foreach (LibraryModRef mod in manager.State?.Mods ?? [])
            Console.WriteLine($"[{(mod.Enabled ? "x" : " ")}] {mod.Name} {mod.Version} ({mod.Id})");
        if (manager.HasPendingChanges)
            Console.WriteLine("The load order has changes that aren't applied yet.");
    }
}
