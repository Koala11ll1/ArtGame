namespace Artillery.Core;

public enum WeaponId { Mortar82 = 0, Mortar120 = 1, Howitzer152 = 2, RocketLauncher = 3 }

public enum SquadKind : byte { Scouts, Assault }

/// <param name="WallDamage">Integrity the whole squad takes off a castle per second while it stands under the walls.</param>
/// <param name="Exposure">How easy the men are to hit for the sentries (1 = usual).</param>
public sealed record SquadDef(SquadKind Kind, string Key, int Men, int Price, double Speed, double ManHp, double WallDamage, double Exposure);

public enum UpgradeKind { Accuracy = 0, Reload = 1, Power = 2, Radius = 3 }

/// <param name="Range">Maximum firing distance, m. Also defines launch speed: v = √(Range·G).</param>
/// <param name="BlastRadius">Damage falloff distance beyond the castle radius, m.</param>
/// <param name="SpreadDeg">Angular spread, degrees.</param>
/// <param name="Rounds">Shots (salvoes) in one ammunition crate.</param>
/// <param name="SalvoInterval">Delay between shells of one salvo, s.</param>
public sealed record WeaponDef(
    WeaponId Id,
    string Key,
    double Range,
    double BlastRadius,
    double Damage,
    double Reload,
    double SpreadDeg,
    int ShellCount,
    int Price,
    int Rounds,
    double SalvoInterval = 0);

/// <summary>Every gameplay number lives here. Values come from the browser prototype.</summary>
public static class Balance
{
    // Map
    public const double MapSize = 2700;
    public const double MapHalf = MapSize / 2;
    public const int MaxPlayers = 10;
    /// <summary>More than <see cref="MaxPlayers"/>, so a destroyed base always has somewhere new to go.</summary>
    public const int SpotCount = 12;
    public const double MinSpotDistance = 600;
    public const double SpotMargin = 180;

    // Bases
    public const double CastleRadius = 30;
    public const double CircleRadius = 90;
    public const double CircleMaxOffset = 45;
    /// <summary>Keep (main building) integrity: the base is destroyed when it reaches zero.</summary>
    public const double BaseHp = 600;
    /// <summary>Curtain wall integrity. Keep + walls = the prototype's 1000.</summary>
    public const double BaseWallHp = 400;
    /// <summary>Share of a hit from outside the yard the standing walls take; the rest reaches the keep.
    /// With 600/400 a base hit only from outside needs the prototype's 1000 damage; shells into the yard
    /// go straight to the keep and kill faster.</summary>
    public const double WallAbsorb = 0.7;
    /// <summary>Half-size of the square curtain wall and its thickness (matches the castle model).</summary>
    public const double WallHalf = 24;
    public const double WallThickness = 2.4;
    /// <summary>Builders work along the inner face of the walls, this far from the centre.</summary>
    public const double BuilderLine = 21.6;
    /// <summary>A shell kills one gunner (at the weapon pit in the centre) or one working builder this close.</summary>
    public static double CasualtyRadius(double blastRadius) => 3 + 0.25 * blastRadius;
    /// <summary>Paid to the attacker per gunner or builder killed.</summary>
    public const double CoinsPerManKilled = 50;
    /// <summary>Height above the ground the shells leave the barrel.</summary>
    public const double MuzzleHeight = 4;

    // Terrain flattening around spots
    /// <summary>The whole circle is flat: the castle may stand anywhere in its middle, up to <see cref="CircleMaxOffset"/>.</summary>
    public const double SpotFlatRadius = CircleRadius;
    public const double SpotBlendRadius = 180;
    /// <summary>Mountain map: summit under each base (height range and radius of its slope).</summary>
    public const double PeakMinHeight = 140;
    public const double PeakMaxHeight = 220;
    public const double PeakRadius = 230;

    // Economy
    public const double PassiveIncomePerSec = 2;
    public const double CoinsPerDamage = 0.6;
    public const double KillBonus = 250;
    public const double DeathCoinPenalty = 0.25;
    public const double RespawnDelay = 5;
    public const double StartCoins = 0;

    // Physics
    public const double Gravity = 80;
    public const double Dt = 1.0 / 60.0;
    public const double MaxShellFlightTime = 60;
    public const double MinFireDistance = 80;
    /// <summary>Enemy shells predicted to land this close to a base trigger the "incoming" warning.</summary>
    public const double IncomingWarningRadius = 150;

    // Wind (acceleration, m/s²)
    public const double WindMin = 0.4;
    public const double WindMax = 3.0;
    public const double WindPeriod = 40;

    // Match end (not in the prototype table: chosen so a bot match finishes in ~10 min)
    public const double MatchDuration = 15 * 60;
    public const int KillsToWin = 10;

    public static readonly WeaponDef[] Weapons =
    {
        new(WeaponId.Mortar82,       "weapon.mortar82",   1200, 28, 110,  3, 1.1, 1,    0, 12),
        new(WeaponId.Mortar120,      "weapon.mortar120",  1650, 42, 190,  5, 0.9, 1,  350, 8),
        new(WeaponId.Howitzer152,    "weapon.howitzer152",2250, 55, 300,  7, 0.7, 1,  900, 6),
        new(WeaponId.RocketLauncher, "weapon.rockets",    2900, 34,  95, 12, 1.8, 6, 1600, 3, SalvoInterval: 0.22),
    };

    public static WeaponDef Weapon(WeaponId id) => Weapons[(int)id];

    // Upgrades: 3 levels each
    public const int MaxUpgradeLevel = 3;
    public static readonly int[] UpgradePrices = { 150, 300, 520 };
    /// <summary>Spread multiplier per level (multiplicative): −18%.</summary>
    public const double UpgradeAccuracyStep = 0.18;
    /// <summary>Reload multiplier per level (multiplicative): −15%.</summary>
    public const double UpgradeReloadStep = 0.15;
    /// <summary>Damage bonus per level (additive): +20%.</summary>
    public const double UpgradePowerStep = 0.20;
    /// <summary>Blast radius bonus per level (additive): +15%.</summary>
    public const double UpgradeRadiusStep = 0.15;

    // Crew: hired gunners keep firing the player's last aim on their own.
    // Not in the prototype: chosen so a full crew costs about as much as the howitzer + one upgrade.
    public const int MaxCrew = 3;
    public static readonly int[] CrewPrices = { 400, 650, 950 };
    /// <summary>Seconds a reloaded weapon waits before the crew fires it, for 1, 2, 3 hired gunners.
    /// The player always gets this window to fire (and re-aim) first.</summary>
    public static readonly double[] CrewDelay = { 3.0, 1.6, 0.6 };

    // Gun drill: three well-timed actions (shell, charge, breech) while the weapon reloads.
    public const int LoadSteps = 3;
    /// <summary>Reload progress at which each action is due, and how far off it may be.</summary>
    public static readonly double[] LoadMarks = { 0.25, 0.5, 0.75 };
    public const double LoadWindow = 0.09;
    /// <summary>Share of the reload a good action saves and a bad one costs (a bad one also ends the drill).</summary>
    public const double LoadBonus = 0.12;
    public const double LoadPenalty = 0.10;
    /// <summary>Spread multiplier of a shot loaded without a mistake.</summary>
    public const double PerfectLoadSpread = 0.7;
    /// <summary>Network delay the server forgives when it judges an action, s.</summary>
    public const double LoadLagTolerance = 0.3;

    // Ammunition: a crate stands at the gun; a new one comes from the depot under the yard.
    /// <summary>Seconds a man needs to the depot and back. Without hired gunners nobody serves the gun meanwhile.</summary>
    public const double RestockTime = 15;
    /// <summary>Hired gunners go for the next crate by themselves once this share of the last one is left.</summary>
    public const double RestockAt = 0.5;
    /// <summary>The player walking with a crate can't be back at the gun sooner than this, s.</summary>
    public const double CarryMinTime = 1.5;

    // Cover: everyone hides. Nobody in the yard dies and hits hurt less, but the gun and the works stand still.
    public const double CoverDamage = 0.6;
    public const double CoverLeaveTime = 1.0;

    // Fire: a heavy hit on the keep can set it alight. It hurts until it is put out, but never destroys the base.
    public const double FireMinHit = 40;
    public const double FireChance = 0.35;
    /// <summary>Keep damage per second of a full fire, and how fast it dies down by itself, per builder, for a bot.</summary>
    public const double FireDamage = 10;
    public const double FireFade = 0.03;
    public const double FireFadePerBuilder = 0.05;
    public const double FireFadeBot = 0.12;
    public const double DouseStep = 0.08;
    /// <summary>Buckets can't come faster than this, however many people help.</summary>
    public const double DouseInterval = 0.12;

    // Moving to another spot: hides the base again.
    public const double MovePrice = 200;
    public const double MoveTime = 6;

    // On foot in the palace (first person)
    public const double BodyRadius = 0.35, ShoulderRoom = 0.75, ShoveSpeed = 2.5, BodyHeight = 1.8, CrouchHeight = 1.15;
    public const double WalkSpeed = 4.6, RunSpeed = 7.4, CrouchSpeed = 2.4;
    /// <summary>How fast the speed follows the keys, m/s².</summary>
    public const double GroundGrip = 60, AirGrip = 14;
    public const double BodyGravity = 20, JumpSpeed = 7;
    /// <summary>A step this high is climbed without jumping.</summary>
    public const double StepUp = 0.45;

    // Siege: one side holds the castle, the other storms it
    /// <summary>A side is divided into groups; each group has its own voice chat.</summary>
    public const int GroupsPerSide = 4, GroupSize = 5, FightersPerSide = GroupsPerSide * GroupSize;
    /// <summary>A shot over the network counts against the enemy where the shooter saw them, at most this many ticks ago.</summary>
    public const int SiegeRewind = 24;
    public const double SiegeSeconds = 600;
    /// <summary>The besiegers must hold the throne this long with no defender near it.</summary>
    public const double CaptureSeconds = 35, CaptureRadius = 9;
    /// <summary>So many bots stay to hold the throne, the others spread over the rooms around it.</summary>
    public const int BotsAtThrone = 5;
    /// <summary>The share of the besieging bots who take a way round to the throne, through another room; comrades of their group go along.</summary>
    public const double BotsRoundabout = 0.3;
    /// <summary>Of every five defending bots so many keep going round the rooms until the throne is taken to this part; the others run there at once.</summary>
    public const int BotsLateOfFive = 4;
    public const double BotsAlarmed = 0.8;
    public const double BodyHealth = 100, HealAfter = 6, HealPerSecond = 12;
    /// <summary>The fallen of a side come back together, in a wave this often: one by one they would only be shot at the door.
    /// The defenders are at home and come sooner.</summary>
    public const double RespawnWave = 18, RespawnMin = 3, DefenceWave = 8;
    // The automatic rifle; spread in degrees
    public const int Magazine = 30;
    public const double RifleDamage = 20, HeadFactor = 2, RifleInterval = 0.1, RifleReload = 2.2, RifleRange = 160;
    public const double RifleSpread = 0.3, RifleMovingSpread = 1.1, RifleBloom = 0.22, RifleBloomMax = 1.8, RifleBloomFade = 4;
    // Cannons
    public const double CannonReload = 5, CannonSpeed = 60, CannonGravity = 12, CannonReach = 2.4;
    /// <summary>At the start the cannons are still being loaded, so that the defenders reach their places.</summary>
    public const double CannonsReadyIn = 12;
    public const double CannonTurn = 0.9, CannonLow = -0.45, CannonHigh = 0.6;
    /// <summary>To walls it falls off over the first radius, to people over the second.</summary>
    public const double BallDamage = 420, BallRadius = 3.6, BallHurt = 170, BallHurtRadius = 5;
    // What lies about on the maps: powder, and things that hang
    public const double PowderDamage = 800, PowderRadius = 5, PowderHurt = 220, PowderHurtRadius = 7, PowderFuse = 0.15;
    public const double CrushDamage = 200, CrushReach = 1;
    /// <summary>Used up, they are there again after this long.</summary>
    public const double DangerBack = 60, AwningBack = 30;
    /// <summary>Speed upwards off an awning, and how fast one must come down on it.</summary>
    public const double AwningBounce = 14, AwningNeeds = 1.5;
    /// <summary>Along the ground; a ladder climbs a quarter more than that.</summary>
    public const double ClimbSpeed = 2.4;
    /// <summary>A place on the way that the besiegers can take and come back from.</summary>
    public const double OutpostSeconds = 12, OutpostRadius = 7;
    // Rebuilding
    public const double MendReach = 4, MendPerSecond = 110, StoneAtStart = 2500, StonePerSecond = 18, StoneMax = 4000;

    /// <summary>A wall panel by its thickness.</summary>
    public static double WallStrength(double thick) => thick * 360;
    // The frame of a castle: what carries it breaks too, only slower than a partition
    public const double StairStrength = 380, TreadStrength = 260, LadderStrength = 90;
    /// <summary>Weight goes sideways to a wall or a pillar this many metres at most, or this much farther than it was built to.</summary>
    public const double FrameReach = 4.5, FrameSlack = 3.2;
    /// <summary>Bigger pieces are made of panels about this wide.</summary>
    public const double PanelSize = 3.6;
    /// <summary>A part of the frame by what it is of and its thinnest side.</summary>
    public static double FrameStrength(Stuff s, double thin) => s switch
    {
        Stuff.Planks => 260,
        Stuff.Palisade or Stuff.Trunk or Stuff.Beam => 160,
        Stuff.Tomb or Stuff.Anvil or Stuff.Altar or Stuff.Hearth or Stuff.Throne => 260,
        Stuff.Paving => 340,
        Stuff.Steps => 300,
        Stuff.Column => 420,
        _ => WallStrength(Math.Clamp(thin, 0.6, 1.6)),
    };
    public static double StrengthOf(Stuff s) => s switch
    {
        Stuff.Glass => 1,
        Stuff.Powder => 15,
        Stuff.Awning => 80,
        Stuff.Chandelier or Stuff.Bell or Stuff.Load => 60,
        Stuff.Gate => 1000,
        Stuff.Merlon => 130,
        Stuff.Sandbags => 260,
        Stuff.Bars => 200,
        Stuff.Rail or Stuff.Bench or Stuff.Armour or Stuff.Rack => 60,
        Stuff.Table or Stuff.Shelf or Stuff.Bed or Stuff.Barrel or Stuff.Crate or Stuff.Counter or Stuff.Hedge => 100,
        _ => 0,
    };

    // Several people at one gun
    public const int MaxGunCrew = 4;
    /// <summary>A shell landing this close to an enemy base gives the spotter a correction, rounded to the step.</summary>
    public const double SpotRadius = 220;
    public const double SpotStep = 25;

    // Waves: everyone together against bots
    public const int WaveCount = 8;
    /// <summary>Castles people may have in <see cref="GameMode.Waves"/>: the attackers need the other places. The rest serve in crews.</summary>
    public const int MaxWaveDefenders = 5;
    public const double WaveBreakTime = 15;
    /// <summary>Attackers still standing after this long withdraw, so a wave always ends.</summary>
    public const double WaveTime = 150;
    /// <summary>Spare castles, shared by all defenders.</summary>
    public static int WaveLives(int defenders) => 2 + defenders;
    /// <summary>Share of the normal integrity an attacker's base has.</summary>
    public const double AttackerHp = 0.5;
    public const double WaveHeal = 0.5;
    public static int WaveSize(int wave, int defenders) => (wave * defenders + 2) / 3;
    public static double WaveReward(int wave) => 150 + 50 * wave;

    public static readonly int[] AirDefensePrices = [300, 550, 900, 1500];
    public static readonly double[] AirDefenseChance = [0, .075, .15, .25, .45];
    public static int MaxAirDefense => AirDefensePrices.Length;
    public const double InterceptLead = .18;
    public const int AirDefenseLoss = 1;

    // Builders: repair the base between hits and build fortifications. Not in the prototype.
    public const int MaxBuilders = 3;
    public static readonly int[] BuilderPrices = { 300, 500, 750 };
    /// <summary>Integrity repaired per second by 1, 2, 3 builders.</summary>
    public static readonly double[] RepairRate = { 4, 7, 10 };
    /// <summary>Builders take cover after a hit and go back to work this many seconds later.</summary>
    public const double BuilderShelterTime = 5;

    // Fortification: base upgrade, needs builders. Each level adds max integrity.
    public const int MaxFortLevel = 3;
    public static readonly int[] FortPrices = { 400, 700, 1100 };
    /// <summary>Builder-seconds of work per level: one builder needs this long, three a third of it.</summary>
    public static readonly double[] FortWork = { 60, 90, 120 };
    public const double FortHpStep = 0.25;
    /// <summary>Levels a destroyed base loses (the new spot is rebuilt partly from what was saved).</summary>
    public const int FortLevelsLostOnDestroy = 1;
    public static double MaxHp(int fortLevel) => BaseHp * (1 + FortHpStep * fortLevel);
    public static double MaxWallHp(int fortLevel) => BaseWallHp * (1 + FortHpStep * fortLevel);

    // Infantry: hired squads walk to an enemy circle, look for the castle there and attack it.
    public static readonly SquadDef[] Squads =
    {
        new(SquadKind.Scouts,  "squad.scouts",  Men: 3, Price: 250, Speed: 9.0, ManHp: 100, WallDamage: 0,  Exposure: 0.4),
        new(SquadKind.Assault, "squad.assault", Men: 6, Price: 600, Speed: 7.0, ManHp: 120, WallDamage: 28, Exposure: 1.0),
    };
    public static SquadDef Squad(SquadKind kind) => Squads[(int)kind];
    /// <summary>Squads one player may have in the field.</summary>
    public const int SquadLimit = 2;
    /// <summary>A player sees enemy squads this close to their own castle.</summary>
    public const double InfantryVisibleRange = 350;
    /// <summary>Shell damage to a man in the open: damage × this, falling to nothing at the blast radius.</summary>
    public const double ShellVsMen = 1.35;
    /// <summary>A truck brings a squad this close to the middle of its circle, from there it walks. On foot all the way
    /// it would come to a castle long destroyed.</summary>
    public const double TruckStop = 350;
    public const double TruckSpeed = 25;
    /// <summary>Metres between men of a squad on the march.</summary>
    public const double SquadSpacing = 5;
    /// <summary>Once at the circle, seconds the squad needs to find the castle in it.</summary>
    public const double SearchMin = 6;
    public const double SearchMax = 10;
    /// <summary>The squad attacks from this far outside the walls.</summary>
    public const double AssaultDistance = 25;
    /// <summary>Seconds between the squad's volleys at the walls.</summary>
    public const double VolleyTime = 1;
    /// <summary>Share of a squad's price paid to whoever kills its last man.</summary>
    public const double SquadBounty = 0.6;
    /// <summary>Chance per second of an attacking man to hit a sentry; of the squad to hit a hired gunner.</summary>
    public const double ManVsGuard = 0.05;
    public const double SquadVsCrew = 0.03;

    // Sentries on the walls: every castle has them, they shoot at enemy squads by themselves.
    public const int GuardCount = 4;
    public const double GuardRange = 250;
    /// <summary>Chance per second of one sentry to hit a man under the walls; it halves towards <see cref="GuardRange"/>.</summary>
    public const double GuardHitChance = 0.25;
    public const double GuardDamage = 13;
    /// <summary>Builders put up a new sentry this often, s.</summary>
    public const double GuardReturnTime = 40;
    public const double CoinsPerGuardKilled = 25;

    // Bots
    public const double BotFirstShotError = 85;
    /// <summary>At the start of a match every bot is still ranging in: this much extra error per shot, metres,
    /// gone after <see cref="BotRangingTime"/> seconds. Without it sharp bots flatten a castle before its owner can do anything.</summary>
    public const double BotRangingError = 130;
    public const double BotRangingTime = 75;
    /// <summary>Extra error of a bot firing at walking men, metres: they are hard to lead.</summary>
    public const double BotSquadError = 90;
    public const double BotSquadPause = 20;
    public const double BotThinkMin = 0.6;
    public const double BotThinkMax = 2.2;

    /// <summary>
    /// How a bot of each <see cref="BotSkill"/> aims. ErrorDecay: share of the error left after each shot (higher =
    /// slower to walk shots in). Scatter: new error added per shot, metres. Wind: share of the wind drift the bot
    /// corrects (range). Forget: chance per shot to start over with a fresh guess inside the circle (for the weakest
    /// bots that guess is better than their usual error). Slack: extra seconds of hesitation between shots.
    /// Infantry: chance to save up for an assault squad each time the bot considers it (every <see cref="BotSquadPause"/>).
    /// </summary>
    public static readonly IReadOnlyDictionary<BotSkill, BotSkillStats> BotSkills = new Dictionary<BotSkill, BotSkillStats>
    {
        [BotSkill.Recruit] = new(ErrorDecay: 0.93, Scatter: 125, WindMin: 0.0, WindMax: 0.3, Forget: 0.1, Slack: 3.0, Infantry: 0.25),
        [BotSkill.Easy] = new(ErrorDecay: 0.86, Scatter: 62, WindMin: 0.2, WindMax: 0.55, Forget: 0.08, Slack: 1.8, Infantry: 0.4),
        [BotSkill.Normal] = new(ErrorDecay: 0.82, Scatter: 42, WindMin: 0.4, WindMax: 0.7, Forget: 0.08, Slack: 1.2, Infantry: 0.55),
        [BotSkill.Hard] = new(ErrorDecay: 0.68, Scatter: 18, WindMin: 0.65, WindMax: 0.95, Forget: 0.02, Slack: 0.4, Infantry: 0.65),
        [BotSkill.Veteran] = new(ErrorDecay: 0.55, Scatter: 6, WindMin: 0.8, WindMax: 1.0, Forget: 0.0, Slack: 0.0, Infantry: 0.75),
    };

    /// <summary>
    /// How a bot of each <see cref="BotSkill"/> fights in a siege. Reaction: seconds from seeing an enemy to the first shot.
    /// FirstError: how far off it aims at first, radians (times 1–2). Steady: the error that always stays. Settle: how much
    /// better it gets per second. Turn: how fast it turns, radians per second. Shell: how far a cannon shot strays, share of the distance.
    /// </summary>
    public static readonly IReadOnlyDictionary<BotSkill, SiegeBotStats> SiegeBotSkills = new Dictionary<BotSkill, SiegeBotStats>
    {
        [BotSkill.Recruit] = new(Reaction: 1.0, FirstError: 0.16, Steady: 0.05, Settle: 0.035, Turn: 4, Shell: 0.04),
        [BotSkill.Easy] = new(Reaction: 0.7, FirstError: 0.12, Steady: 0.03, Settle: 0.05, Turn: 5.5, Shell: 0.028),
        [BotSkill.Normal] = new(Reaction: 0.45, FirstError: 0.09, Steady: 0.016, Settle: 0.07, Turn: 7, Shell: 0.018),
        [BotSkill.Hard] = new(Reaction: 0.32, FirstError: 0.07, Steady: 0.011, Settle: 0.1, Turn: 9, Shell: 0.012),
        [BotSkill.Veteran] = new(Reaction: 0.2, FirstError: 0.045, Steady: 0.007, Settle: 0.15, Turn: 12, Shell: 0.007),
    };
}

/// <summary>How a siege bot sees, aims and turns; see <see cref="Balance.SiegeBotSkills"/>.</summary>
public sealed record SiegeBotStats(double Reaction, double FirstError, double Steady, double Settle, double Turn, double Shell);

/// <summary>Weapon stats after the player's upgrades.</summary>
public readonly record struct WeaponStats(
    WeaponId Id, double Range, double BlastRadius, double Damage, double Reload,
    double SpreadDeg, int ShellCount, double SalvoInterval)
{
    public double LaunchSpeed => Ballistics.LaunchSpeed(Range);

    public static WeaponStats Compute(WeaponId id, IReadOnlyList<int> upgradeLevels)
    {
        var w = Balance.Weapon(id);
        int acc = upgradeLevels[(int)UpgradeKind.Accuracy];
        int rel = upgradeLevels[(int)UpgradeKind.Reload];
        int pow = upgradeLevels[(int)UpgradeKind.Power];
        int rad = upgradeLevels[(int)UpgradeKind.Radius];
        return new WeaponStats(
            id,
            w.Range,
            w.BlastRadius * (1 + Balance.UpgradeRadiusStep * rad),
            w.Damage * (1 + Balance.UpgradePowerStep * pow),
            w.Reload * Math.Pow(1 - Balance.UpgradeReloadStep, rel),
            w.SpreadDeg * Math.Pow(1 - Balance.UpgradeAccuracyStep, acc),
            w.ShellCount,
            w.SalvoInterval);
    }
}
