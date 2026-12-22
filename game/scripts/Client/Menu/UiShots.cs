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
            menu.OpenSiege();
            await Frames(6);
            Shot("menu_siege");
            menu.OpenAchievements();
            await Frames(6);
            Shot("menu_achievements");
            menu.OpenForm(settings: true);
            await Frames(6);
            Shot("menu_settings");
            menu.OpenForm(settings: false, multiplayer: true);
            await Frames(30);
            Shot("menu_multiplayer");

            // With an account service (NA_LIST points at it): the sign-in screen and the account tab
            if (OS.GetEnvironment("NA_LIST") != "")
            {
                app.AskToSignIn();
                await Frames(6);
                Shot("login");
                var login = app.FindChild("Login", true, false) as LoginScreen;
                login!.OpenDeclaration(() => { });
                await Frames(6);
                foreach (var box in login.FindChildren("*", "CheckBox", true, false)) { ((CheckBox)box).ButtonPressed = true; break; }
                await Frames(3);
                Shot("declaration");
                var mail = $"shot{OS.GetProcessId()}@example.com";
                var reply = await AccountService.Call("register", new { email = mail, nick = $"Shot{OS.GetProcessId()}", password = "shot-password" });
                var friend = await AccountService.Call("register", new { email = "f" + mail, nick = $"Pal{OS.GetProcessId()}", password = "shot-password" });
                await AccountService.Call("friend", new { nick = reply.Me!.Nick }, friend.Token!);
                app.SignedIn(reply, registered: true);
                await app.Account.Act("friend", new { nick = friend.Me!.Nick });
                await app.Account.Chat(friend.Me.Id, "Привіт, граємо ввечері?");
                ((MainMenu)app.Current!).OpenAccount();
                await Frames(30);
                Shot("account");
                app.Current!.FindChild("AccountPanel", true, false)?.Call(nameof(AccountPanel.OpenFirstChat));
                await Frames(40);
                Shot("account_chat");
                await app.SignOut();
                await Frames(2); // deferred focus calls need their screens still there
                app.GetNode("Login").QueueFree();
                await Frames(2);
            }

            // Host a server and wait for UPnP to give up or succeed
            app.HostGame("Vlad", 7795, 6, new MapStyle(Biome.Desert, DayTime.Day));
            for (int i = 0; i < 60 && app.Net.Upnp.State == Net.PortMapper.Status.Working; i++) await Frames(10);
            await Frames(20);
            app.Net.Client!.Send(new Say("Привіт! Я за синіх [b]тест[/b]", false));
            await Frames(60);
            Shot("lobby_host");
            ((LobbyScreen)app.Current!).ShowProfile(true);
            await Frames(20);
            Shot("lobby_customize");
            var editor = (ProfilePanel)app.Current!.FindChild("Profile", true, false);
            editor.SelectPage(1);
            await Frames(15);
            Shot("lobby_castle");
            editor.SelectPage(2);
            await Frames(15);
            Shot("lobby_flag");
            ((LobbyScreen)app.Current!).ShowProfile(false);

            // The same lobby starts a networked match: chat, map and scoreboard with teams
            app.Net.Client.Send(new StartRequest());
            for (int i = 0; i < 60 && app.Current is not Main; i++) await Frames(10);
            var online = (Main)app.Current!;
            app.Net.Client.Send(new Say("Наводжу на точку 4", true));
            await Frames(60);
            online.GetNode<ChatBox>("UI/Chat").Open(teamOnly: true);
            await Frames(6);
            Shot("battle_chat");
            online.Map.Visible = true;
            await Frames(60);
            Shot("battle_map");
            app.ShowMenu();
            await Frames(10);

            // The defence mode with the first-match hints
            var waves = app.ArgsFromSettings();
            (waves.Seed, waves.Mode) = (2024, GameMode.Waves);
            app.StartMatch(waves);
            await Frames(30);
            Shot("waves_break");
            ((Main)app.Current!).Host.Run(20);
            await Frames(10);
            Shot("waves_fight");
            ((Main)app.Current!).Hud.ShowAchievement(Achievements.All[0]);
            await Frames(6);
            Shot("achievement");

            var args = app.ArgsFromSettings();
            args.Mode = GameMode.Battle;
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
