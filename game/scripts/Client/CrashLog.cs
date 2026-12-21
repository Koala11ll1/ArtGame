using System;
using System.Threading.Tasks;
using Artillery.Core;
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

    private const string Seen = Folder + "/crash-seen";

    /// <returns>The newest crash file the player has not been asked about yet, or null. Asking once is enough.</returns>
    public static string? TakeUnsent()
    {
        if (!DirAccess.DirExistsAbsolute(Folder)) return null;
        string newest = "";
        foreach (string file in DirAccess.GetFilesAt(Folder))
            if (file.StartsWith("crash-") && file.EndsWith(".txt") && string.CompareOrdinal(file, newest) > 0) newest = file;
        if (newest == "" || newest == FileAccess.GetFileAsString(Seen)) return null;
        using (var mark = FileAccess.Open(Seen, FileAccess.ModeFlags.Write)) mark?.StoreString(newest);
        return FileAccess.GetFileAsString($"{Folder}/{newest}");
    }

    public static Task<AccountReply> Send(string report)
    {
        // Exception texts carry file paths, and those carry the Windows user name.
        string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        if (home != "") report = report.Replace(home, "~").Replace(home.Replace('\\', '/'), "~");
        return AccountService.Call("report", new
        {
            version = Updater.Current.ToString(),
            os = $"{OS.GetName()} {OS.GetVersion()} | {RenderingServer.GetVideoAdapterName()}",
            text = report.Length > 20000 ? report[..20000] : report,
        });
    }

    /// <summary>Opens the logs folder in the file manager, so a player can send the files with a bug report.</summary>
    public static void OpenFolder()
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        OS.ShellOpen(ProjectSettings.GlobalizePath(Folder));
    }
}
