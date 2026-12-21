using System;
using Godot;

namespace NightArtillery.Client;

/// <summary>
/// Makes problems reportable. Godot already keeps user://logs/godot.log (the last ten runs); this writes the game
/// version and the machine at the top of it, and sends failures that would otherwise vanish (an exception in a
/// background task, one that ends the process) into the log and into a crash-*.txt file beside it.
/// </summary>
public static class CrashLog
{
    public const string Folder = "user://logs";
    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        GD.Print($"Night Artillery {Updater.Current} | {OS.GetName()} {OS.GetVersion()} | {OS.GetProcessorName()} | " +
                 $"{RenderingServer.GetVideoAdapterName()} | {RenderingServer.GetCurrentRenderingDriverName()}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("Unhandled exception", e.ExceptionObject?.ToString());
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("Unobserved task exception", e.Exception.ToString());
            e.SetObserved();
        };
    }

    private static void Write(string what, string? detail)
    {
        string text = $"{what} in Night Artillery {Updater.Current} at {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{detail}\n";
        GD.PushError(text);
        try
        {
            DirAccess.MakeDirRecursiveAbsolute(Folder);
            using var f = FileAccess.Open($"{Folder}/crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt", FileAccess.ModeFlags.Write);
            f?.StoreString(text);
        }
        catch (Exception) { } // nothing more can be done while failing
    }

    /// <summary>Opens the logs folder in the file manager, so a player can send the files with a bug report.</summary>
    public static void OpenFolder()
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        OS.ShellOpen(ProjectSettings.GlobalizePath(Folder));
    }
}
