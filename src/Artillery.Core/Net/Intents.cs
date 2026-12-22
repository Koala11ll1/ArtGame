namespace Artillery.Core;

/// <summary>What a client asks the server to do. Only intents travel from clients; the server decides the outcome.</summary>
public abstract record Intent;

public sealed record FireIntent(double Azimuth, double Distance) : Intent;
public sealed record BuyWeaponIntent(WeaponId Weapon) : Intent;
public sealed record EquipWeaponIntent(WeaponId Weapon) : Intent;
public sealed record BuyUpgradeIntent(UpgradeKind Kind) : Intent;
public sealed record BuyCrewIntent : Intent;
public sealed record SetCrewHoldIntent(bool Hold) : Intent;
public sealed record BuyAirDefenseIntent : Intent;
public sealed record BuyBuilderIntent : Intent;
public sealed record StartFortificationIntent : Intent;
/// <param name="Progress">Reload progress on the client's screen when the key went down.</param>
public sealed record LoadStepIntent(double Progress) : Intent;
public sealed record SetCoverIntent(bool Cover) : Intent;
public sealed record DouseIntent : Intent;
public sealed record MoveBaseIntent : Intent;
/// <summary>Send a man to the depot for a crate.</summary>
public sealed record RestockIntent : Intent;
/// <summary>The player, on foot, took a crate in the depot / put it down at the gun.</summary>
public sealed record TakeCrateIntent : Intent;
public sealed record PlaceCrateIntent : Intent;
public sealed record HireSquadIntent(SquadKind Kind, int SpotIndex) : Intent;
/// <summary>The squad turns back and is dismissed once home.</summary>
public sealed record RecallSquadIntent(int SquadId) : Intent;
