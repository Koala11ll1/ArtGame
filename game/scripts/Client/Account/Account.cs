using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>
/// The signed-in player. Achievements and hours in <see cref="Settings"/> are a copy of this account's:
/// they are wiped on signing out, so the next account on this computer never sees them.
/// </summary>
public sealed class Account
{
    private readonly Settings _settings;
    private bool _busy;

    public Account(Settings settings) => _settings = settings;

    public bool SignedIn => _settings.Token != "";
    /// <summary>The latest answer of the service; null until the first one.</summary>
    public Profile? Profile { get; private set; }
    public double Seconds => (Profile?.Seconds ?? 0) + _settings.UnsentSeconds;
    /// <summary>The service no longer knows this session (password changed elsewhere).</summary>
    public event Action? Expired;

    public void AddPlayTime(double seconds)
    {
        if (SignedIn) _settings.UnsentSeconds += seconds;
    }

    public void SignIn(AccountReply reply, bool registered)
    {
        // A new account keeps what was earned on this computer before there were accounts
        if (!registered) Forget();
        _settings.Token = reply.Token!;
        if (reply.Me!.Look is { Length: > 0 } saved) _settings.AccountLook = LookHex; // take the account's, whatever is here
        Take(reply.Me);
        _settings.Save();
    }

    public async Task SignOut()
    {
        await Sync();
        _ = AccountService.Call("logout", new { }, _settings.Token);
        Forget();
        _settings.Save();
    }

    /// <summary>Erases the account on the service and forgets it here. Null when done, else the error key.</summary>
    public async Task<string?> Delete(string password)
    {
        var reply = await AccountService.Call("delete", new { password }, _settings.Token);
        if (reply.Error != null) return reply.Error;
        Forget();
        _settings.Save();
        return null;
    }

    /// <summary>Sends hours and achievements, gets friends back; also tells friends this player is online.</summary>
    public async Task Sync()
    {
        if (!SignedIn || _busy) return;
        _busy = true;
        try
        {
            string token = _settings.Token;
            int seconds = (int)_settings.UnsentSeconds;
            var reply = await AccountService.Call("sync", new { addSeconds = seconds, achievements = _settings.Achievements, look = LookHex == _settings.AccountLook ? null : LookHex }, token);
            if (token != _settings.Token) return; // signed out meanwhile
            if (reply.Error == "signed_out")
            {
                Forget();
                _settings.Save();
                Expired?.Invoke();
            }
            else if (reply.Me != null)
            {
                _settings.UnsentSeconds -= seconds;
                Take(reply.Me);
                _settings.Save();
            }
        }
        finally { _busy = false; }
    }

    /// <summary>For answers that carry the profile: adding and removing friends.</summary>
    public async Task<string?> Act(string action, object body)
    {
        var reply = await AccountService.Call(action, body, _settings.Token);
        if (reply.Me != null) Take(reply.Me);
        return reply.Error;
    }

    public Task<AccountReply> Chat(long friend, string? text) => AccountService.Call("chat", new { id = friend, text }, _settings.Token);

    private string LookHex => Convert.ToHexString(_settings.Look.ToBytes());

    private void Take(Profile me)
    {
        if (me.Look is { Length: > 0 } look)
        {
            // Not over a change made here that the service has not got yet
            if (LookHex == _settings.AccountLook && PlayerLook.TryRead(Convert.FromHexString(look), out var theirs)) _settings.Look = theirs;
            _settings.AccountLook = look;
        }
        Profile = me;
        _settings.Nick = _settings.Name = me.Nick;
        _settings.Email = me.Email;
        if (ulong.TryParse(me.GameKey, out var key)) _settings.RejoinKey = _settings.GameKey = key;
        foreach (var (id, value) in me.Achievements)
            _settings.Achievements[id] = Math.Max(_settings.Achievements.GetValueOrDefault(id), value);
    }

    private void Forget()
    {
        Profile = null;
        _settings.Token = _settings.Nick = _settings.Email = _settings.AccountLook = "";
        _settings.GameKey = _settings.RejoinKey = 0;
        _settings.UnsentSeconds = 0;
        _settings.Achievements.Clear(); // the same dictionary: a running match keeps writing into it
    }
}
