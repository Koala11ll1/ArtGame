namespace Artillery.Core;

/// <summary>What a client asks the server to do. Only intents travel from clients; the server decides the outcome.</summary>
public abstract record Intent;

public sealed record FireIntent(double Azimuth, double Distance) : Intent;
public sealed record BuyWeaponIntent(WeaponId Weapon) : Intent;
public sealed record EquipWeaponIntent(WeaponId Weapon) : Intent;
public sealed record BuyUpgradeIntent(UpgradeKind Kind) : Intent;
public sealed record BuyCrewIntent : Intent;
public sealed record SetCrewHoldIntent(bool Hold) : Intent;
public sealed record BuyBuilderIntent : Intent;
public sealed record StartFortificationIntent : Intent;
