using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Server;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>B: buy and equip weapons, buy upgrades. Sends intents to the host only.</summary>
public partial class ShopPanel : PanelContainer
{
    private MatchHost _host = null!;
    private int _me;
    private VBoxContainer _list = null!;
    private Label _coins = null!;
    private string _state = "";

    public static ShopPanel Create(MatchHost host, int me)
    {
        var s = new ShopPanel { _host = host, _me = me, Name = "Shop", Visible = false };
        s.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.02f, 0.03f, 0.05f, 0.92f), pad: 22));
        s.SetAnchorsPreset(LayoutPreset.Center);
        s.CustomMinimumSize = new Vector2(820, 0);
        s.Position = new Vector2(-410, -385);
        var root = new VBoxContainer();
        var header = new HBoxContainer();
        var title = UiStyle.Label(T("shop.title"), 30, UiStyle.Accent);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        s._coins = UiStyle.Label("", 24, new Color(1f, 0.84f, 0.35f));
        header.AddChild(s._coins);
        root.AddChild(header);
        s._list = new VBoxContainer();
        s._list.AddThemeConstantOverride("separation", 8);
        root.AddChild(s._list);
        s.AddChild(root);
        return s;
    }

    public void Toggle()
    {
        Visible = !Visible;
        if (Visible) Rebuild();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        var me = _host.Match.Player(_me);
        _coins.Text = $"◉ {me.Coins:0}";
        // Rebuild only when something a button depends on changed; rebuilding under the cursor eats clicks.
        string state = StateKey();
        if (state != _state) Rebuild();
    }

    private string StateKey()
    {
        var me = _host.Match.Player(_me);
        var affordable = string.Concat(Balance.Weapons.Select(w => me.Coins >= w.Price ? '1' : '0'))
            + string.Concat(Balance.UpgradePrices.Select(p => me.Coins >= p ? '1' : '0'))
            + string.Concat(Balance.CrewPrices.Select(p => me.Coins >= p ? '1' : '0'));
        return $"{me.Weapon}|{me.Crew}|{string.Join(",", me.OwnedWeapons.OrderBy(w => w))}|{string.Join(",", me.UpgradeLevels)}|{affordable}";
    }

    private void Rebuild()
    {
        _state = StateKey();
        foreach (var c in _list.GetChildren()) c.QueueFree();
        var m = _host.Match;
        var me = m.Player(_me);
        _list.AddChild(UiStyle.Label(T("shop.weapons"), 20, UiStyle.Dim));
        foreach (var w in Balance.Weapons)
        {
            var row = new HBoxContainer();
            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddChild(UiStyle.Label(T(w.Key), 20));
            var st = WeaponStats.Compute(w.Id, me.UpgradeLevels);
            info.AddChild(UiStyle.Label(T("shop.stats", w.Range, st.BlastRadius.ToString("0"), st.Damage.ToString("0"),
                st.Reload.ToString("0.0"), st.SpreadDeg.ToString("0.00")) + (w.ShellCount > 1 ? $" · ×{w.ShellCount}" : ""), 14, UiStyle.Dim));
            row.AddChild(info);
            Button btn;
            if (me.Weapon == w.Id) btn = new Button { Text = T("shop.equipped"), Disabled = true };
            else if (me.OwnedWeapons.Contains(w.Id))
            {
                btn = new Button { Text = T("shop.equip") };
                btn.Pressed += () => { m.EquipWeapon(_me, w.Id); Rebuild(); };
            }
            else
            {
                btn = new Button { Text = T("shop.buy", w.Price), Disabled = me.Coins < w.Price };
                btn.Pressed += () => { m.BuyWeapon(_me, w.Id); Rebuild(); };
            }
            btn.CustomMinimumSize = new Vector2(170, 40);
            row.AddChild(btn);
            _list.AddChild(row);
        }
        _list.AddChild(new HSeparator());
        _list.AddChild(UiStyle.Label(T("shop.crew"), 20, UiStyle.Dim));
        {
            var row = new HBoxContainer();
            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            bool full = me.Crew >= Balance.MaxCrew;
            double delay = Balance.CrewDelay[full ? Balance.MaxCrew - 1 : me.Crew];
            info.AddChild(UiStyle.Label(full ? T("shop.crew_full") : T("shop.crew_next"), 18));
            info.AddChild(UiStyle.Label(T("shop.crew_desc", delay.ToString("0.0")), 14, UiStyle.Dim));
            row.AddChild(info);
            row.AddChild(UiStyle.Label(new string('■', me.Crew) + new string('□', Balance.MaxCrew - me.Crew) + "   ", 20, UiStyle.Accent));
            Button btn = full
                ? new Button { Text = T("shop.max"), Disabled = true }
                : new Button { Text = T("shop.buy", Balance.CrewPrices[me.Crew]), Disabled = me.Coins < Balance.CrewPrices[me.Crew] };
            btn.Pressed += () => { m.BuyCrew(_me); Rebuild(); };
            btn.CustomMinimumSize = new Vector2(170, 38);
            row.AddChild(btn);
            _list.AddChild(row);
        }
        _list.AddChild(new HSeparator());
        _list.AddChild(UiStyle.Label(T("shop.upgrades"), 20, UiStyle.Dim));
        for (int k = 0; k < 4; k++)
        {
            var kind = (UpgradeKind)k;
            int level = me.UpgradeLevels[k];
            var row = new HBoxContainer();
            var name = UiStyle.Label(T($"upgrade.{k}"), 18);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            row.AddChild(UiStyle.Label(new string('■', level) + new string('□', Balance.MaxUpgradeLevel - level) + "   ", 20, UiStyle.Accent));
            Button btn = level >= Balance.MaxUpgradeLevel
                ? new Button { Text = T("shop.max"), Disabled = true }
                : new Button { Text = T("shop.buy", Balance.UpgradePrices[level]), Disabled = me.Coins < Balance.UpgradePrices[level] };
            btn.Pressed += () => { m.BuyUpgrade(_me, kind); Rebuild(); };
            btn.CustomMinimumSize = new Vector2(170, 38);
            row.AddChild(btn);
            _list.AddChild(row);
        }
    }
}
