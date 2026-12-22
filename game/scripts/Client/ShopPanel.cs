using System.Collections.Generic;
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
    private VBoxContainer _left = null!, _right = null!;
    private Label _coins = null!;
    private Button? _fortButton;
    private string _state = "";
    private bool _squadTab;
    private Button _castleTab = null!, _squadsTab = null!;
    /// <summary>A squad was chosen; where it goes is picked on the map.</summary>
    public System.Action<SquadKind>? SquadWanted;

    public static ShopPanel Create(MatchHost host, int me)
    {
        var s = new ShopPanel { _host = host, _me = me, Name = "Shop", Visible = false };
        s.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.02f, 0.03f, 0.05f, 0.92f), pad: 22));
        s.SetAnchorsPreset(LayoutPreset.Center);
        s.CustomMinimumSize = new Vector2(1500, 0);
        s.Position = new Vector2(-750, -360);
        var root = new VBoxContainer();
        var header = new HBoxContainer();
        var title = UiStyle.Label(T("shop.title"), 30, UiStyle.Accent);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        s._coins = UiStyle.Label("", 24, new Color(1f, 0.84f, 0.35f));
        header.AddChild(s._coins);
        root.AddChild(header);
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 8);
        tabs.AddChild(s._castleTab = BuyButton(T("shop.tab_castle"), false, () => s.OpenTab(false)));
        tabs.AddChild(s._squadsTab = BuyButton(T("shop.tab_squads"), false, () => s.OpenTab(true)));
        root.AddChild(tabs);
        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 36);
        s._left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        s._right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        s._left.AddThemeConstantOverride("separation", 8);
        s._right.AddThemeConstantOverride("separation", 8);
        cols.AddChild(s._left);
        cols.AddChild(new VSeparator());
        cols.AddChild(s._right);
        root.AddChild(cols);
        s.AddChild(root);
        return s;
    }

    public void OpenTab(bool squads)
    {
        _squadTab = squads;
        Rebuild();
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
        if (_fortButton != null && me.IsBuilding) _fortButton.Text = T("shop.fort_busy", (me.BuildProgress * 100).ToString("0"));
    }

    private string StateKey()
    {
        var me = _host.Match.Player(_me);
        string Can(IEnumerable<int> prices) => string.Concat(prices.Select(p => me.Coins >= p ? '1' : '0'));
        var affordable = Can(Balance.Weapons.Select(w => w.Price)) + Can(Balance.UpgradePrices) + Can(Balance.CrewPrices)
            + Can(Balance.BuilderPrices) + Can(Balance.FortPrices) + Can(Balance.AirDefensePrices);
        var squads = string.Concat(_host.Match.Squads.Where(q => q.OwnerId == _me).Select(q => $"{q.Id}{q.State}{q.MenLeft}"));
        affordable += Can(Balance.Squads.Select(q => q.Price)) + squads;
        return $"{me.Weapon}|{me.Crew}|{me.Builders}|{me.FortLevel}|{me.AirDefense}|{me.BuildingLevel}|{me.Alive}|" +
               $"{string.Join(",", me.OwnedWeapons.OrderBy(w => w))}|{string.Join(",", me.UpgradeLevels)}|{affordable}";
    }

    private static Button BuyButton(string text, bool disabled, System.Action onPress, float height = 38)
    {
        var btn = new Button { Text = text, Disabled = disabled, CustomMinimumSize = new Vector2(200, height) };
        btn.Pressed += onPress;
        Audio.Sfx.Hook(btn, click: false);
        return btn;
    }

    /// <summary>Runs a purchase: coin sound when it went through, a buzz when the server-side rules said no.</summary>
    private void Act(System.Func<ShopResult> purchase)
    {
        var r = purchase();
        Audio.Sfx.Ui(r == ShopResult.Ok ? Audio.SoundBank.UiBuy : Audio.SoundBank.UiDeny, r == ShopResult.Ok ? -3 : -6);
        Rebuild();
    }

    /// <summary>Title, description, level squares and a button.</summary>
    private static HBoxContainer Row(string title, string? desc, int level, int max, Button btn)
    {
        var row = new HBoxContainer();
        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        info.AddChild(UiStyle.Label(title, 18));
        if (desc != null)
        {
            var d = UiStyle.Label(desc, 14, UiStyle.Dim);
            d.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            d.CustomMinimumSize = new Vector2(400, 0);
            info.AddChild(d);
        }
        row.AddChild(info);
        if (max > 0) row.AddChild(UiStyle.Label(new string('■', level) + new string('□', max - level) + "   ", 20, UiStyle.Accent));
        row.AddChild(btn);
        return row;
    }

    /// <summary>Left: squads for hire. Right: the ones in the field and the sentries.</summary>
    private void RebuildSquads(MatchState m, PlayerState me)
    {
        var mine = m.Squads.Where(q => q.OwnerId == _me).ToList();
        _left.AddChild(UiStyle.Label(T("squad.hire"), 20, UiStyle.Dim));
        foreach (var d in Balance.Squads)
        {
            bool no = me.Coins < d.Price || !me.Alive || mine.Count >= Balance.SquadLimit;
            _left.AddChild(Row(T(d.Key), T($"{d.Key}_desc", d.Men, d.Speed, d.WallDamage), 0, 0,
                BuyButton(T("shop.buy", d.Price), no, () => SquadWanted?.Invoke(d.Kind), 40)));
        }
        var how = UiStyle.Label(T("squad.how", Balance.SquadLimit), 15, UiStyle.Dim);
        how.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        how.CustomMinimumSize = new Vector2(600, 0);
        _left.AddChild(how);

        _right.AddChild(UiStyle.Label(T("squad.mine", mine.Count, Balance.SquadLimit), 20, UiStyle.Dim));
        foreach (var q in mine)
        {
            var target = q.State == SquadState.Retreating ? null : m.EnemyAt(_me, q.SpotIndex);
            string doing = T($"squad.state.{(int)q.State}") + (target == null ? "" : $": {target.Name}");
            _right.AddChild(Row(T(q.Def.Key), doing, q.MenLeft, q.Men.Count,
                BuyButton(T("squad.recall"), q.State == SquadState.Retreating, () => { m.RecallSquad(_me, q.Id); Rebuild(); })));
        }
        if (mine.Count == 0) _right.AddChild(UiStyle.Label(T("squad.none"), 16, UiStyle.Dim));
        _right.AddChild(new HSeparator());
        var guards = UiStyle.Label(T("squad.guards", me.Guards, Balance.GuardCount, Balance.GuardRange, Balance.GuardReturnTime), 15, UiStyle.Dim);
        guards.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        guards.CustomMinimumSize = new Vector2(600, 0);
        _right.AddChild(guards);
    }

    private void Rebuild()
    {
        _state = StateKey();
        foreach (var c in _left.GetChildren()) c.QueueFree();
        foreach (var c in _right.GetChildren()) c.QueueFree();
        _fortButton = null;
        var m = _host.Match;
        var me = m.Player(_me);

        _castleTab.Disabled = !_squadTab;
        _squadsTab.Disabled = _squadTab;
        if (_squadTab)
        {
            RebuildSquads(m, me);
            return;
        }

        // Left: weapons and weapon upgrades
        _left.AddChild(UiStyle.Label(T("shop.weapons"), 20, UiStyle.Dim));
        foreach (var w in Balance.Weapons)
        {
            var st = WeaponStats.Compute(w.Id, me.UpgradeLevels);
            string stats = T("shop.stats", w.Range, st.BlastRadius.ToString("0"), st.Damage.ToString("0"),
                st.Reload.ToString("0.0"), st.SpreadDeg.ToString("0.00")) + (w.ShellCount > 1 ? $" · ×{w.ShellCount}" : "");
            Button btn;
            if (me.Weapon == w.Id) btn = BuyButton(T("shop.equipped"), true, () => { }, 40);
            else if (me.OwnedWeapons.Contains(w.Id)) btn = BuyButton(T("shop.equip"), false, () => { m.EquipWeapon(_me, w.Id); Audio.Sfx.Ui(Audio.SoundBank.Ready, -6); Rebuild(); }, 40);
            else btn = BuyButton(T("shop.buy", w.Price), me.Coins < w.Price, () => Act(() => m.BuyWeapon(_me, w.Id)), 40);
            _left.AddChild(Row(T(w.Key), stats, 0, 0, btn));
        }
        _left.AddChild(new HSeparator());
        _left.AddChild(UiStyle.Label(T("shop.upgrades"), 20, UiStyle.Dim));
        for (int k = 0; k < 4; k++)
        {
            var kind = (UpgradeKind)k;
            int level = me.UpgradeLevels[k];
            var btn = level >= Balance.MaxUpgradeLevel
                ? BuyButton(T("shop.max"), true, () => { })
                : BuyButton(T("shop.buy", Balance.UpgradePrices[level]), me.Coins < Balance.UpgradePrices[level], () => Act(() => m.BuyUpgrade(_me, kind)));
            _left.AddChild(Row(T($"upgrade.{k}"), null, level, Balance.MaxUpgradeLevel, btn));
        }

        // Right: people and the base
        _right.AddChild(UiStyle.Label(T("shop.crew"), 20, UiStyle.Dim));
        {
            bool full = me.Crew >= Balance.MaxCrew;
            double delay = Balance.CrewDelay[full ? Balance.MaxCrew - 1 : me.Crew];
            var btn = full
                ? BuyButton(T("shop.max"), true, () => { })
                : BuyButton(T("shop.buy", Balance.CrewPrices[me.Crew]), me.Coins < Balance.CrewPrices[me.Crew], () => Act(() => m.BuyCrew(_me)));
            _right.AddChild(Row(full ? T("shop.crew_full") : T("shop.crew_next"), T("shop.crew_desc", delay.ToString("0.0")), me.Crew, Balance.MaxCrew, btn));
        }
        _right.AddChild(new HSeparator());
        _right.AddChild(UiStyle.Label(T("shop.builders"), 20, UiStyle.Dim));
        {
            bool full = me.Builders >= Balance.MaxBuilders;
            double rate = Balance.RepairRate[full ? Balance.MaxBuilders - 1 : me.Builders];
            var btn = full
                ? BuyButton(T("shop.max"), true, () => { })
                : BuyButton(T("shop.buy", Balance.BuilderPrices[me.Builders]), me.Coins < Balance.BuilderPrices[me.Builders], () => Act(() => m.BuyBuilder(_me)));
            _right.AddChild(Row(full ? T("shop.builders_full") : T("shop.builders_next"),
                T("shop.builders_desc", rate.ToString("0"), Balance.BuilderShelterTime.ToString("0")), me.Builders, Balance.MaxBuilders, btn));
        }
        _right.AddChild(new HSeparator());
        {
            int level = me.AirDefense;
            bool full = level >= Balance.MaxAirDefense;
            int next = full ? level : level + 1;
            var btn = full ? BuyButton(T("shop.max"), true, () => { })
                : BuyButton(T("shop.buy", Balance.AirDefensePrices[level]), !me.Alive || me.Coins < Balance.AirDefensePrices[level],
                    () => Act(() => m.BuyAirDefense(_me)));
            _right.AddChild(Row(T("ad.title", next), T("ad.desc", (Balance.AirDefenseChance[next] * 100).ToString("0.#")),
                level, Balance.MaxAirDefense, btn));
        }
        _right.AddChild(new HSeparator());
        _right.AddChild(UiStyle.Label(T("shop.fort"), 20, UiStyle.Dim));
        {
            int lvl = me.FortLevel;
            if (lvl >= Balance.MaxFortLevel)
            {
                _right.AddChild(Row(T("shop.fort_3"), null, lvl, Balance.MaxFortLevel, BuyButton(T("shop.max"), true, () => { })));
            }
            else
            {
                int next = lvl + 1;
                int builders = System.Math.Max(1, me.Builders);
                string desc = T("shop.fort_desc", (Balance.MaxHp(lvl) + Balance.MaxWallHp(lvl)).ToString("0"), (Balance.MaxHp(next) + Balance.MaxWallHp(next)).ToString("0"),
                    (Balance.FortWork[lvl] / builders).ToString("0"), builders) + "\n" + T("shop.fort_lost");
                Button btn;
                if (me.IsBuilding) btn = BuyButton(T("shop.fort_busy", (me.BuildProgress * 100).ToString("0")), true, () => { });
                else if (me.Builders == 0) btn = BuyButton(T("shop.fort_need_builders"), true, () => { });
                else btn = BuyButton(T("shop.fort_build", Balance.FortPrices[lvl]), me.Coins < Balance.FortPrices[lvl] || !me.Alive,
                    () => Act(() => m.StartFortification(_me)));
                _fortButton = btn;
                _right.AddChild(Row(T($"shop.fort_{next}"), desc, lvl, Balance.MaxFortLevel, btn));
            }
        }
    }
}
