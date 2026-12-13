using System;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>Dev tool behind --ui-shots DIR: walks through menu, forms, pause and end screen, saving a PNG of each.</summary>
public static class UiShots
{
    public static async Task Run(App app, string dir)
    {
        try
        {
            DirAccess.MakeDirRecursiveAbsolute(dir);
            var tree = app.GetTree();
            async Task Frames(int n) { for (int i = 0; i < n; i++) await app.ToSignal(tree, SceneTree.SignalName.ProcessFrame); }
            void Shot(string name)
            {
                var path = $"{dir}/{name}.png";
                app.GetViewport().GetTexture().GetImage().SavePng(path);
                GD.Print($"Saved {path}");
            }

            app.ShowMenu();
            await Frames(40);
            Shot("menu");
            var menu = (MainMenu)app.Current!;
            menu.OpenForm(settings: false);
            await Frames(6);
            Shot("menu_new_game");
            menu.OpenForm(settings: true);
            await Frames(6);
            Shot("menu_settings");
            menu.OpenForm(settings: false, multiplayer: true);
            await Frames(30);
            Shot("menu_multiplayer");

            // Host a server and wait for UPnP to give up or succeed
            app.HostGame("Vlad", 7795, 6, new MapStyle(Biome.Desert, DayTime.Day));
            for (int i = 0; i < 60 && app.Net.Upnp.State == Net.PortMapper.Status.Working; i++) await Frames(10);
            await Frames(20);
            Shot("lobby_host");
            app.ShowMenu();
            await Frames(10);

            var args = app.ArgsFromSettings();
            args.Seed = 2024;
            args.Bots = 5;
            app.StartMatch(args);
            await Frames(30);
            var match = (Main)app.Current!;
            match.Pause.Open();
            await Frames(6);
            Shot("pause");
            match.Pause.Close();

            // Play the bots' match to its end
            for (int i = 0; i < 20 && !match.Host.Match.IsOver; i++) match.Host.Run(60);
            match.ShowEndScreen();
            await Frames(10);
            Shot("end");
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
        }
        app.GetTree().Quit();
    }
}
