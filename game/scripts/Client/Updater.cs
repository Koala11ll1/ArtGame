using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// On start the exported Windows game asks GitHub for a newer release, downloads it over itself and restarts.
/// Releases are NightArtillery-windows.zip uploaded to that public repo under a tag like v0.3.
/// </summary>
public static class Updater
{
    private const string Repo = "Koala11ll1/NightArtillery-releases";

    public static string Current => ProjectSettings.GetSetting("application/config/version").AsString();

    /// <param name="mayStart">False once the player has left the main menu: a match is never cut off.</param>
    public static async Task Run(Node app, Func<bool> mayStart)
    {
        if (!OS.HasFeature("template") || !OS.HasFeature("windows")) return;
        CanvasLayer? cover = null;
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(20) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("NightArtillery");
            using var latest = await http.GetAsync($"https://github.com/{Repo}/releases/latest", HttpCompletionOption.ResponseHeadersRead);
            latest.EnsureSuccessStatusCode();
            if (Update.Newer(latest.RequestMessage!.RequestUri!, Current) is not { } found || !mayStart()) return;

            var exe = OS.GetExecutablePath();
            var home = Path.GetDirectoryName(exe)!;
            // Fail before the download if the folder cannot be written (Program Files)
            var probe = Path.Combine(home, "update.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);

            cover = new CanvasLayer { Layer = 100 };
            var back = new ColorRect { Color = new Color(0, 0, 0, 0.85f), MouseFilter = Control.MouseFilterEnum.Stop };
            back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            var text = UiStyle.Label(T("update.loading", found.Version), 30, UiStyle.Accent);
            text.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
            back.AddChild(text);
            cover.AddChild(back);
            app.AddChild(cover);

            var temp = Path.Combine(Path.GetTempPath(), "NightArtillery-update");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            var zip = Path.Combine(temp, Update.AssetName);
            await using (var from = await http.GetStreamAsync(found.Url))
            await using (var to = File.Create(zip))
                await from.CopyToAsync(to);
            if (Update.SigningEnabled)
            {
                // A release that is not signed with our key is never installed, whoever uploaded it
                var signature = await http.GetByteArrayAsync(found.Url + ".sig");
                await using var check = File.OpenRead(zip);
                if (!Update.Verify(check, signature, Update.PublicKey)) throw new InvalidDataException("The update's signature does not match.");
            }
            else GD.Print("Update: release signing is off (Update.PublicKey is empty), installing unchecked.");
            var unpacked = Path.Combine(temp, "new");
            await Task.Run(() => ZipFile.ExtractToDirectory(zip, unpacked));
            var source = Path.Combine(unpacked, "windows");
            if (!File.Exists(Path.Combine(source, "NightArtillery.exe"))) throw new InvalidDataException("No game in the downloaded zip.");

            // A running exe cannot replace itself: a hidden PowerShell does it once we are gone.
            // Paths travel as variables, so spaces and Cyrillic need no quoting.
            var start = new ProcessStartInfo("powershell") { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-Command");
            // shortcut: a second copy of the game left open keeps files locked and the update stays half done; unzip by hand then
            start.ArgumentList.Add("Wait-Process -Id $env:NA_PID -ErrorAction SilentlyContinue; "
                + "Get-ChildItem -LiteralPath $env:NA_NEW | Copy-Item -Destination $env:NA_HOME -Recurse -Force; "
                + "Start-Process -FilePath $env:NA_EXE -WorkingDirectory $env:NA_HOME");
            start.Environment["NA_PID"] = System.Environment.ProcessId.ToString();
            start.Environment["NA_NEW"] = source;
            start.Environment["NA_HOME"] = home;
            start.Environment["NA_EXE"] = exe;
            Process.Start(start);
            app.GetTree().Quit();
        }
        catch (Exception e)
        {
            // No internet, no releases, no rights: play the version we have
            GD.PrintErr($"Update skipped: {e.Message}");
            cover?.QueueFree();
        }
    }
}
