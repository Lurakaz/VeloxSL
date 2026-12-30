// Written by `cargo run -p sl-csharp`. Do not change it by hand.
#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Patina;

/// <summary>Everything that happens in the game. Subscribe with <c>+=</c> in <c>OnEnable</c>.</summary>
/// <remarks>Most things have two events. The one ending in <c>ing</c> comes before: <c>Cancel</c> keeps it from
/// happening, and the properties that can be set change it. The other one comes after it really happened.</remarks>

/// <summary>Every frame, with the seconds since the last one. A <c>timer</c> is cheaper for anything that can wait.</summary>
public sealed partial class ServerTick : Event
{
    public float Delta { get; internal init; }
    internal ServerTick() { }
    public const int Index = 0;
    public override bool CanChange => false;
    internal static ServerTick Read(ref Reader r) => new()
    {
        Delta = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.Float(Delta);
    }
}

/// <summary>The facility is there and players can join.</summary>
public sealed partial class WaitingForPlayers : Event
{
    internal WaitingForPlayers() { }
    public const int Index = 1;
    public override bool CanChange => false;
    internal static WaitingForPlayers Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>Cancelling makes everybody wait for the whole lobby time again.</summary>
public sealed partial class RoundStarting : CancellableEvent
{
    internal RoundStarting() { }
    public const int Index = 2;
    public override bool CanChange => true;
    internal static RoundStarting Read(ref Reader r) => new()
    {
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Bool(Allowed);
    }
}

public sealed partial class RoundStarted : Event
{
    internal RoundStarted() { }
    public const int Index = 3;
    public override bool CanChange => false;
    internal static RoundStarted Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>The server looks whether the round is over, every few seconds. Change <c>CanEnd</c>.</summary>
public sealed partial class RoundEndCheck : Event
{
    public bool CanEnd { get; set; }
    internal RoundEndCheck() { }
    public const int Index = 4;
    public override bool CanChange => true;
    internal static RoundEndCheck Read(ref Reader r) => new()
    {
        CanEnd = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Bool(CanEnd);
    }
}

/// <summary>Change <c>Leading</c>, the team that wins.</summary>
public sealed partial class RoundEnding : CancellableEvent
{
    public LeadingTeam Leading { get; set; }
    internal RoundEnding() { }
    public const int Index = 5;
    public override bool CanChange => true;
    internal static RoundEnding Read(ref Reader r) => new()
    {
        Leading = (LeadingTeam)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Leading);
        w.Bool(Allowed);
    }
}

public sealed partial class RoundEnded : Event
{
    public LeadingTeam Leading { get; internal init; }
    internal RoundEnded() { }
    public const int Index = 6;
    public override bool CanChange => false;
    internal static RoundEnded Read(ref Reader r) => new()
    {
        Leading = (LeadingTeam)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Leading);
    }
}

/// <summary>The round is over and everybody reconnects. Handles of this round stop working.</summary>
public sealed partial class RoundRestarted : Event
{
    internal RoundRestarted() { }
    public const int Index = 7;
    public override bool CanChange => false;
    internal static RoundRestarted Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

public sealed partial class ServerShutdown : Event
{
    internal ServerShutdown() { }
    public const int Index = 8;
    public override bool CanChange => false;
    internal static ServerShutdown Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>Change <c>Seed</c>. Cancelling keeps the random one.</summary>
public sealed partial class MapGenerating : CancellableEvent
{
    public int Seed { get; set; }
    internal MapGenerating() { }
    public const int Index = 9;
    public override bool CanChange => true;
    internal static MapGenerating Read(ref Reader r) => new()
    {
        Seed = r.Int(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Int(Seed);
        w.Bool(Allowed);
    }
}

public sealed partial class MapGenerated : Event
{
    public int Seed { get; internal init; }
    internal MapGenerated() { }
    public const int Index = 10;
    public override bool CanChange => false;
    internal static MapGenerated Read(ref Reader r) => new()
    {
        Seed = r.Int(),
    };
    internal override void Write(Writer w)
    {
        w.Int(Seed);
    }
}

/// <summary>Somebody uses a command, of the game or of a plugin. Change <c>Name</c> and <c>Args</c>.</summary>
public sealed partial class CommandExecuting : CancellableEvent
{
    public Player? Player { get; internal init; }
    public CommandOrigin Origin { get; internal init; }
    public string Name { get; set; } = "";
    public List<string> Args { get; set; } = [];
    internal CommandExecuting() { }
    public const int Index = 11;
    public override bool CanChange => true;
    internal static CommandExecuting Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Origin = (CommandOrigin)r.UInt(),
        Name = r.Text(),
        Args = r.List(static (ref Reader r) => r.Text()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)Origin);
        w.Text(Name);
        w.UInt((uint)Args.Count); foreach (var v0 in Args) { w.Text(v0); }
        w.Bool(Allowed);
    }
}

/// <summary>Change <c>Response</c>, what the sender gets to read.</summary>
public sealed partial class CommandExecuted : Event
{
    public Player? Player { get; internal init; }
    public CommandOrigin Origin { get; internal init; }
    public string Name { get; internal init; } = "";
    public List<string> Args { get; internal init; } = [];
    public bool Success { get; internal init; }
    public string Response { get; set; } = "";
    internal CommandExecuted() { }
    public const int Index = 12;
    public override bool CanChange => true;
    internal static CommandExecuted Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Origin = (CommandOrigin)r.UInt(),
        Name = r.Text(),
        Args = r.List(static (ref Reader r) => r.Text()),
        Success = r.Bool(),
        Response = r.Text(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)Origin);
        w.Text(Name);
        w.UInt((uint)Args.Count); foreach (var v0 in Args) { w.Text(v0); }
        w.Bool(Success);
        w.Text(Response);
    }
}

/// <summary>A ban goes to the list. Change <c>Ban</c>.</summary>
public sealed partial class BanIssuing : CancellableEvent
{
    public Ban Ban { get; set; } = null!;
    internal BanIssuing() { }
    public const int Index = 13;
    public override bool CanChange => true;
    internal static BanIssuing Read(ref Reader r) => new()
    {
        Ban = Ban.Read(ref r),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        Ban.Write(w);
        w.Bool(Allowed);
    }
}

public sealed partial class BanIssued : Event
{
    public Ban Ban { get; internal init; } = null!;
    internal BanIssued() { }
    public const int Index = 14;
    public override bool CanChange => false;
    internal static BanIssued Read(ref Reader r) => new()
    {
        Ban = Ban.Read(ref r),
    };
    internal override void Write(Writer w)
    {
        Ban.Write(w);
    }
}

public sealed partial class BanRevoking : CancellableEvent
{
    public BanKind Kind { get; internal init; }
    public string Id { get; internal init; } = "";
    internal BanRevoking() { }
    public const int Index = 15;
    public override bool CanChange => true;
    internal static BanRevoking Read(ref Reader r) => new()
    {
        Kind = (BanKind)r.UInt(),
        Id = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Kind);
        w.Text(Id);
        w.Bool(Allowed);
    }
}

public sealed partial class BanRevoked : Event
{
    public BanKind Kind { get; internal init; }
    public string Id { get; internal init; } = "";
    internal BanRevoked() { }
    public const int Index = 16;
    public override bool CanChange => false;
    internal static BanRevoked Read(ref Reader r) => new()
    {
        Kind = (BanKind)r.UInt(),
        Id = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Kind);
        w.Text(Id);
    }
}

/// <summary>An admin writes in the admin chat. Change <c>Message</c>.</summary>
public sealed partial class AdminChatSending : CancellableEvent
{
    public Player? Player { get; internal init; }
    public string Message { get; set; } = "";
    internal AdminChatSending() { }
    public const int Index = 17;
    public override bool CanChange => true;
    internal static AdminChatSending Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Message = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Text(Message);
        w.Bool(Allowed);
    }
}

public sealed partial class AdminChatSent : Event
{
    public Player? Player { get; internal init; }
    public string Message { get; internal init; } = "";
    internal AdminChatSent() { }
    public const int Index = 18;
    public override bool CanChange => false;
    internal static AdminChatSent Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Message = r.Text(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Text(Message);
    }
}

/// <summary>Another plugin called <c>Server.Publish</c>.</summary>
public sealed partial class PluginMessage : Event
{
    public string Topic { get; internal init; } = "";
    public byte[] Data { get; internal init; } = [];
    internal PluginMessage() { }
    public const int Index = 19;
    public override bool CanChange => false;
    internal static PluginMessage Read(ref Reader r) => new()
    {
        Topic = r.Text(),
        Data = r.Bytes(),
    };
    internal override void Write(Writer w)
    {
        w.Text(Topic);
        w.Bytes(Data);
    }
}

/// <summary>Somebody asks to join and the server is about to let them. Change <c>Reason</c>, the text they get when this is cancelled.</summary>
public sealed partial class PlayerPreAuthenticating : CancellableEvent
{
    public string UserId { get; internal init; } = "";
    public string IpAddress { get; internal init; } = "";
    public string Country { get; internal init; } = "";
    public string Reason { get; set; } = "";
    internal PlayerPreAuthenticating() { }
    public const int Index = 20;
    public override bool CanChange => true;
    internal static PlayerPreAuthenticating Read(ref Reader r) => new()
    {
        UserId = r.Text(),
        IpAddress = r.Text(),
        Country = r.Text(),
        Reason = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Text(UserId);
        w.Text(IpAddress);
        w.Text(Country);
        w.Text(Reason);
        w.Bool(Allowed);
    }
}

/// <summary>A player is in and their account is checked.</summary>
public sealed partial class PlayerJoined : Event
{
    public Player Player { get; internal init; } = null!;
    internal PlayerJoined() { }
    public const int Index = 21;
    public override bool CanChange => false;
    internal static PlayerJoined Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

/// <summary>The player is leaving but still there.</summary>
public sealed partial class PlayerLeft : Event
{
    public Player Player { get; internal init; } = null!;
    internal PlayerLeft() { }
    public const int Index = 22;
    public override bool CanChange => false;
    internal static PlayerLeft Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

/// <summary>Change <c>Reason</c>.</summary>
public sealed partial class PlayerKicking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Issuer { get; internal init; }
    public string Reason { get; set; } = "";
    internal PlayerKicking() { }
    public const int Index = 23;
    public override bool CanChange => true;
    internal static PlayerKicking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Issuer = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Reason = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Issuer is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Text(Reason);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerKicked : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Issuer { get; internal init; }
    public string Reason { get; internal init; } = "";
    internal PlayerKicked() { }
    public const int Index = 24;
    public override bool CanChange => false;
    internal static PlayerKicked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Issuer = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Reason = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Issuer is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Text(Reason);
    }
}

/// <summary>Change <c>Seconds</c> and <c>Reason</c>.</summary>
public sealed partial class PlayerBanning : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Issuer { get; internal init; }
    public long Seconds { get; set; }
    public string Reason { get; set; } = "";
    internal PlayerBanning() { }
    public const int Index = 25;
    public override bool CanChange => true;
    internal static PlayerBanning Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Issuer = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Seconds = (long)r.ULong(),
        Reason = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Issuer is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.ULong((ulong)Seconds);
        w.Text(Reason);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerBanned : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Issuer { get; internal init; }
    public long Seconds { get; internal init; }
    public string Reason { get; internal init; } = "";
    internal PlayerBanned() { }
    public const int Index = 26;
    public override bool CanChange => false;
    internal static PlayerBanned Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Issuer = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Seconds = (long)r.ULong(),
        Reason = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Issuer is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.ULong((ulong)Seconds);
        w.Text(Reason);
    }
}

public sealed partial class PlayerMuting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Intercom { get; internal init; }
    internal PlayerMuting() { }
    public const int Index = 27;
    public override bool CanChange => true;
    internal static PlayerMuting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Intercom = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Intercom);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerMuted : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Intercom { get; internal init; }
    internal PlayerMuted() { }
    public const int Index = 28;
    public override bool CanChange => false;
    internal static PlayerMuted Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Intercom = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Intercom);
    }
}

public sealed partial class PlayerUnmuting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Intercom { get; internal init; }
    internal PlayerUnmuting() { }
    public const int Index = 29;
    public override bool CanChange => true;
    internal static PlayerUnmuting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Intercom = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Intercom);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUnmuted : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Intercom { get; internal init; }
    internal PlayerUnmuted() { }
    public const int Index = 30;
    public override bool CanChange => false;
    internal static PlayerUnmuted Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Intercom = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Intercom);
    }
}

/// <summary>A player reports another one to the admins of the server. Change <c>Reason</c>.</summary>
public sealed partial class PlayerReporting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public string Reason { get; set; } = "";
    internal PlayerReporting() { }
    public const int Index = 31;
    public override bool CanChange => true;
    internal static PlayerReporting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Reason = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Text(Reason);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerReported : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public string Reason { get; internal init; } = "";
    internal PlayerReported() { }
    public const int Index = 32;
    public override bool CanChange => false;
    internal static PlayerReported Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Reason = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Text(Reason);
    }
}

/// <summary>A player reports a cheater to the global moderators.</summary>
public sealed partial class CheaterReporting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public string Reason { get; internal init; } = "";
    internal CheaterReporting() { }
    public const int Index = 33;
    public override bool CanChange => true;
    internal static CheaterReporting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Reason = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Text(Reason);
        w.Bool(Allowed);
    }
}

public sealed partial class CheaterReported : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public string Reason { get; internal init; } = "";
    internal CheaterReported() { }
    public const int Index = 34;
    public override bool CanChange => false;
    internal static CheaterReported Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Reason = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Text(Reason);
    }
}

/// <summary>Change <c>Name</c>, the display name.</summary>
public sealed partial class PlayerChangingNickname : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public string? Old { get; internal init; }
    public string? Name { get; set; }
    internal PlayerChangingNickname() { }
    public const int Index = 35;
    public override bool CanChange => true;
    internal static PlayerChangingNickname Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (r.Bool() ? r.Text() : (string?)null),
        Name = (r.Bool() ? r.Text() : (string?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Old is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
        { if (Name is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedNickname : Event
{
    public Player Player { get; internal init; } = null!;
    public string? Old { get; internal init; }
    public string? Name { get; internal init; }
    internal PlayerChangedNickname() { }
    public const int Index = 36;
    public override bool CanChange => false;
    internal static PlayerChangedNickname Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (r.Bool() ? r.Text() : (string?)null),
        Name = (r.Bool() ? r.Text() : (string?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Old is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
        { if (Name is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
    }
}

/// <summary>Change <c>Group</c>, the name in the Remote Admin config.</summary>
public sealed partial class PlayerChangingGroup : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public string? Group { get; set; }
    internal PlayerChangingGroup() { }
    public const int Index = 37;
    public override bool CanChange => true;
    internal static PlayerChangingGroup Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Group = (r.Bool() ? r.Text() : (string?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Group is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedGroup : Event
{
    public Player Player { get; internal init; } = null!;
    public string? Group { get; internal init; }
    internal PlayerChangedGroup() { }
    public const int Index = 38;
    public override bool CanChange => false;
    internal static PlayerChangedGroup Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Group = (r.Bool() ? r.Text() : (string?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Group is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
    }
}

public sealed partial class PlayerChangingBadge : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Visible { get; internal init; }
    internal PlayerChangingBadge() { }
    public const int Index = 39;
    public override bool CanChange => true;
    internal static PlayerChangingBadge Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Visible = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Visible);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedBadge : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Visible { get; internal init; }
    internal PlayerChangedBadge() { }
    public const int Index = 40;
    public override bool CanChange => false;
    internal static PlayerChangedBadge Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Visible = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Visible);
    }
}

/// <summary>A player changed one of the settings of <c>Settings.Define</c>, or sends what they have chosen before.</summary>
public sealed partial class PlayerChangedSetting : Event
{
    public Player Player { get; internal init; } = null!;
    public int Id { get; internal init; }
    public SettingAnswer Answer { get; internal init; } = null!;
    internal PlayerChangedSetting() { }
    public const int Index = 41;
    public override bool CanChange => false;
    internal static PlayerChangedSetting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Id = r.Int(),
        Answer = SettingAnswer.Read(ref r),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Int(Id);
        Answer.Write(w);
    }
}

public sealed partial class PlayerGotAchievement : Event
{
    public Player Player { get; internal init; } = null!;
    public Achievement Achievement { get; internal init; }
    internal PlayerGotAchievement() { }
    public const int Index = 42;
    public override bool CanChange => false;
    internal static PlayerGotAchievement Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Achievement = (Achievement)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Achievement);
    }
}

/// <summary>Change <c>Role</c>, <c>Reason</c> and <c>Flags</c>.</summary>
public sealed partial class PlayerChangingRole : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Old { get; internal init; }
    public RoleTypeId Role { get; set; }
    public RoleChangeReason Reason { get; set; }
    public SpawnFlags Flags { get; set; }
    internal PlayerChangingRole() { }
    public const int Index = 43;
    public override bool CanChange => true;
    internal static PlayerChangingRole Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Reason = (RoleChangeReason)r.UInt(),
        Flags = (SpawnFlags)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)((int)Role + 1));
        w.UInt((uint)Reason);
        w.Byte((byte)Flags);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedRole : Event
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Old { get; internal init; }
    public RoleTypeId Role { get; internal init; }
    public RoleChangeReason Reason { get; internal init; }
    public SpawnFlags Flags { get; internal init; }
    internal PlayerChangedRole() { }
    public const int Index = 44;
    public override bool CanChange => false;
    internal static PlayerChangedRole Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Reason = (RoleChangeReason)r.UInt(),
        Flags = (SpawnFlags)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)((int)Role + 1));
        w.UInt((uint)Reason);
        w.Byte((byte)Flags);
    }
}

/// <summary>Change <c>Position</c> and <c>Yaw</c>. Cancelling leaves the player where they are.</summary>
public sealed partial class PlayerSpawning : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Role { get; internal init; }
    public Vector3 Position { get; set; }
    public float Yaw { get; set; }
    internal PlayerSpawning() { }
    public const int Index = 45;
    public override bool CanChange => true;
    internal static PlayerSpawning Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Position = r.Vector3(),
        Yaw = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Role + 1));
        w.Vector3(Position);
        w.Float(Yaw);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerSpawned : Event
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Role { get; internal init; }
    public Vector3 Position { get; internal init; }
    public float Yaw { get; internal init; }
    internal PlayerSpawned() { }
    public const int Index = 46;
    public override bool CanChange => false;
    internal static PlayerSpawned Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Position = r.Vector3(),
        Yaw = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Role + 1));
        w.Vector3(Position);
        w.Float(Yaw);
    }
}

/// <summary>A new role brings items and ammo. Change <c>Items</c>, <c>Ammo</c> and <c>Clear</c>, whether the old items go away.</summary>
public sealed partial class PlayerReceivingLoadout : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public List<ItemType> Items { get; set; } = [];
    public List<(ItemType, int)> Ammo { get; set; } = [];
    public bool Clear { get; set; }
    internal PlayerReceivingLoadout() { }
    public const int Index = 47;
    public override bool CanChange => true;
    internal static PlayerReceivingLoadout Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Items = r.List(static (ref Reader r) => (ItemType)((int)r.UInt() - 1)),
        Ammo = r.List(static (ref Reader r) => ((ItemType)((int)r.UInt() - 1), (int)r.UInt())),
        Clear = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Items.Count); foreach (var v0 in Items) { w.UInt((uint)((int)v0 + 1)); }
        w.UInt((uint)Ammo.Count); foreach (var v0 in Ammo) { w.UInt((uint)((int)v0.Item1 + 1)); w.UInt((uint)Math.Clamp(v0.Item2, 0, 0xffff)); }
        w.Bool(Clear);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerReceivedLoadout : Event
{
    public Player Player { get; internal init; } = null!;
    public List<ItemType> Items { get; internal init; } = [];
    public List<(ItemType, int)> Ammo { get; internal init; } = [];
    public bool Clear { get; internal init; }
    internal PlayerReceivedLoadout() { }
    public const int Index = 48;
    public override bool CanChange => false;
    internal static PlayerReceivedLoadout Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Items = r.List(static (ref Reader r) => (ItemType)((int)r.UInt() - 1)),
        Ammo = r.List(static (ref Reader r) => ((ItemType)((int)r.UInt() - 1), (int)r.UInt())),
        Clear = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Items.Count); foreach (var v0 in Items) { w.UInt((uint)((int)v0 + 1)); }
        w.UInt((uint)Ammo.Count); foreach (var v0 in Ammo) { w.UInt((uint)((int)v0.Item1 + 1)); w.UInt((uint)Math.Clamp(v0.Item2, 0, 0xffff)); }
        w.Bool(Clear);
    }
}

/// <summary>Change <c>Damage.Amount</c>.</summary>
public sealed partial class PlayerHurting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Attacker { get; internal init; }
    public Damage Damage { get; internal init; } = null!;
    internal PlayerHurting() { }
    public const int Index = 49;
    public override bool CanChange => true;
    internal static PlayerHurting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Attacker = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Damage = Damage.Read(ref r),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Attacker is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        Damage.Write(w);
        w.Bool(Allowed);
    }
}

/// <summary><c>Damage.Amount</c> is what was left after armour and effects.</summary>
public sealed partial class PlayerHurt : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Attacker { get; internal init; }
    public Damage Damage { get; internal init; } = null!;
    internal PlayerHurt() { }
    public const int Index = 50;
    public override bool CanChange => false;
    internal static PlayerHurt Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Attacker = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Damage = Damage.Read(ref r),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Attacker is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        Damage.Write(w);
    }
}

/// <summary>Cancelling keeps the player alive, with 1 health if nothing is left.</summary>
public sealed partial class PlayerDying : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Attacker { get; internal init; }
    public Damage Damage { get; internal init; } = null!;
    internal PlayerDying() { }
    public const int Index = 51;
    public override bool CanChange => true;
    internal static PlayerDying Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Attacker = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Damage = Damage.Read(ref r),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Attacker is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        Damage.Write(w);
        w.Bool(Allowed);
    }
}

/// <summary>The player is a spectator now. <c>Old</c> and <c>Position</c> are from before.</summary>
public sealed partial class PlayerDied : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Attacker { get; internal init; }
    public Damage Damage { get; internal init; } = null!;
    public RoleTypeId Old { get; internal init; }
    public Vector3 Position { get; internal init; }
    internal PlayerDied() { }
    public const int Index = 52;
    public override bool CanChange => false;
    internal static PlayerDied Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Attacker = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Damage = Damage.Read(ref r),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        Position = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Attacker is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        Damage.Write(w);
        w.UInt((uint)((int)Old + 1));
        w.Vector3(Position);
    }
}

public sealed partial class RagdollSpawning : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Role { get; internal init; }
    public Damage Damage { get; internal init; } = null!;
    internal RagdollSpawning() { }
    public const int Index = 53;
    public override bool CanChange => true;
    internal static RagdollSpawning Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Damage = Damage.Read(ref r),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Role + 1));
        Damage.Write(w);
        w.Bool(Allowed);
    }
}

public sealed partial class RagdollSpawned : Event
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    public Damage Damage { get; internal init; } = null!;
    internal RagdollSpawned() { }
    public const int Index = 54;
    public override bool CanChange => false;
    internal static RagdollSpawned Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Damage = Damage.Read(ref r),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        Damage.Write(w);
    }
}

/// <summary>Change <c>Role</c>, or <c>Scenario</c>, which is what the player reads about it. With <c>null</c> nobody escapes. If this is cancelled it comes again in every frame the player stays there.</summary>
public sealed partial class PlayerEscaping : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Old { get; internal init; }
    public RoleTypeId Role { get; set; }
    public EscapeScenario Scenario { get; set; }
    internal PlayerEscaping() { }
    public const int Index = 55;
    public override bool CanChange => true;
    internal static PlayerEscaping Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Scenario = (EscapeScenario)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)((int)Role + 1));
        w.UInt((uint)Scenario);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerEscaped : Event
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Old { get; internal init; }
    public RoleTypeId Role { get; internal init; }
    public EscapeScenario Scenario { get; internal init; }
    internal PlayerEscaped() { }
    public const int Index = 56;
    public override bool CanChange => false;
    internal static PlayerEscaped Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Scenario = (EscapeScenario)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)((int)Role + 1));
        w.UInt((uint)Scenario);
    }
}

public sealed partial class PlayerCuffing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal PlayerCuffing() { }
    public const int Index = 57;
    public override bool CanChange => true;
    internal static PlayerCuffing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerCuffed : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal PlayerCuffed() { }
    public const int Index = 58;
    public override bool CanChange => false;
    internal static PlayerCuffed Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

/// <summary><c>Player</c> is <c>null</c> if nobody unties them, like when the captor is gone.</summary>
public sealed partial class PlayerUncuffing : CancellableEvent
{
    public Player? Player { get; internal init; }
    public Player Target { get; internal init; } = null!;
    internal PlayerUncuffing() { }
    public const int Index = 59;
    public override bool CanChange => true;
    internal static PlayerUncuffing Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUncuffed : Event
{
    public Player? Player { get; internal init; }
    public Player Target { get; internal init; } = null!;
    internal PlayerUncuffed() { }
    public const int Index = 60;
    public override bool CanChange => false;
    internal static PlayerUncuffed Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt(Target.Id);
    }
}

/// <summary>Change <c>Intensity</c> and <c>Seconds</c>.</summary>
public sealed partial class PlayerUpdatingEffect : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Effect Effect { get; internal init; }
    public int Old { get; internal init; }
    public int Intensity { get; set; }
    public float Seconds { get; set; }
    internal PlayerUpdatingEffect() { }
    public const int Index = 61;
    public override bool CanChange => true;
    internal static PlayerUpdatingEffect Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Effect = (Effect)r.UInt(),
        Old = (int)r.Byte(),
        Intensity = (int)r.Byte(),
        Seconds = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Effect);
        w.Byte((byte)Math.Clamp(Old, 0, 0xff));
        w.Byte((byte)Math.Clamp(Intensity, 0, 0xff));
        w.Float(Seconds);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUpdatedEffect : Event
{
    public Player Player { get; internal init; } = null!;
    public Effect Effect { get; internal init; }
    public int Old { get; internal init; }
    public int Intensity { get; internal init; }
    public float Seconds { get; internal init; }
    internal PlayerUpdatedEffect() { }
    public const int Index = 62;
    public override bool CanChange => false;
    internal static PlayerUpdatedEffect Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Effect = (Effect)r.UInt(),
        Old = (int)r.Byte(),
        Intensity = (int)r.Byte(),
        Seconds = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Effect);
        w.Byte((byte)Math.Clamp(Old, 0, 0xff));
        w.Byte((byte)Math.Clamp(Intensity, 0, 0xff));
        w.Float(Seconds);
    }
}

public sealed partial class HumeShieldBroken : Event
{
    public Player Player { get; internal init; } = null!;
    internal HumeShieldBroken() { }
    public const int Index = 63;
    public override bool CanChange => false;
    internal static HumeShieldBroken Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class PlayerChangedSpectator : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Old { get; internal init; }
    public Player? Target { get; internal init; }
    internal PlayerChangedSpectator() { }
    public const int Index = 64;
    public override bool CanChange => false;
    internal static PlayerChangedSpectator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Old is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

public sealed partial class PlayerJumped : Event
{
    public Player Player { get; internal init; } = null!;
    public float Strength { get; internal init; }
    internal PlayerJumped() { }
    public const int Index = 65;
    public override bool CanChange => false;
    internal static PlayerJumped Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Strength = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Strength);
    }
}

public sealed partial class PlayerChangedMovement : Event
{
    public Player Player { get; internal init; } = null!;
    public MovementState Old { get; internal init; }
    public MovementState State { get; internal init; }
    internal PlayerChangedMovement() { }
    public const int Index = 66;
    public override bool CanChange => false;
    internal static PlayerChangedMovement Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (MovementState)r.UInt(),
        State = (MovementState)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Old);
        w.UInt((uint)State);
    }
}

public sealed partial class PlayerChangedRoom : Event
{
    public Player Player { get; internal init; } = null!;
    public Room? Old { get; internal init; }
    public Room? Room { get; internal init; }
    internal PlayerChangedRoom() { }
    public const int Index = 67;
    public override bool CanChange => false;
    internal static PlayerChangedRoom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (r.Bool() ? new Room(r.UInt()) : (Room?)null),
        Room = (r.Bool() ? new Room(r.UInt()) : (Room?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Old is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Room is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

public sealed partial class PlayerChangedZone : Event
{
    public Player Player { get; internal init; } = null!;
    public FacilityZone Old { get; internal init; }
    public FacilityZone Zone { get; internal init; }
    internal PlayerChangedZone() { }
    public const int Index = 68;
    public override bool CanChange => false;
    internal static PlayerChangedZone Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (FacilityZone)r.UInt(),
        Zone = (FacilityZone)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Zone);
    }
}

public sealed partial class PlayerTogglingNoclip : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerTogglingNoclip() { }
    public const int Index = 69;
    public override bool CanChange => true;
    internal static PlayerTogglingNoclip Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Enabled = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Enabled);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerToggledNoclip : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerToggledNoclip() { }
    public const int Index = 70;
    public override bool CanChange => false;
    internal static PlayerToggledNoclip Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Enabled = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Enabled);
    }
}

public sealed partial class PlayerEnteringPocket : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal PlayerEnteringPocket() { }
    public const int Index = 71;
    public override bool CanChange => true;
    internal static PlayerEnteringPocket Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerEnteredPocket : Event
{
    public Player Player { get; internal init; } = null!;
    internal PlayerEnteredPocket() { }
    public const int Index = 72;
    public override bool CanChange => false;
    internal static PlayerEnteredPocket Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

/// <summary>A player goes through an exit. Change <c>Success</c>: a wrong exit kills.</summary>
public sealed partial class PlayerLeavingPocket : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Success { get; set; }
    internal PlayerLeavingPocket() { }
    public const int Index = 73;
    public override bool CanChange => true;
    internal static PlayerLeavingPocket Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Success = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Success);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerLeftPocket : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Success { get; internal init; }
    internal PlayerLeftPocket() { }
    public const int Index = 74;
    public override bool CanChange => false;
    internal static PlayerLeftPocket Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Success = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Success);
    }
}

/// <summary>Comes again every frame while the player stays, if it is cancelled.</summary>
public sealed partial class PlayerEnteringHazard : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Hazard Hazard { get; internal init; } = null!;
    internal PlayerEnteringHazard() { }
    public const int Index = 75;
    public override bool CanChange => true;
    internal static PlayerEnteringHazard Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Hazard = new Hazard(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Hazard.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerEnteredHazard : Event
{
    public Player Player { get; internal init; } = null!;
    public Hazard Hazard { get; internal init; } = null!;
    internal PlayerEnteredHazard() { }
    public const int Index = 76;
    public override bool CanChange => false;
    internal static PlayerEnteredHazard Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Hazard = new Hazard(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Hazard.Id);
    }
}

public sealed partial class PlayerLeftHazard : Event
{
    public Player Player { get; internal init; } = null!;
    public Hazard Hazard { get; internal init; } = null!;
    internal PlayerLeftHazard() { }
    public const int Index = 77;
    public override bool CanChange => false;
    internal static PlayerLeftHazard Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Hazard = new Hazard(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Hazard.Id);
    }
}

/// <summary>Somebody speaks. Comes with every packet, 100 times per second.</summary>
public sealed partial class PlayerSendingVoice : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal PlayerSendingVoice() { }
    public const int Index = 78;
    public override bool CanChange => true;
    internal static PlayerSendingVoice Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

/// <summary><c>Player</c> is about to hear <c>Sender</c>. Comes once per packet and listener.</summary>
public sealed partial class PlayerReceivingVoice : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Sender { get; internal init; } = null!;
    internal PlayerReceivingVoice() { }
    public const int Index = 79;
    public override bool CanChange => true;
    internal static PlayerReceivingVoice Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Sender = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Sender.Id);
        w.Bool(Allowed);
    }
}

/// <summary>Comes again every frame while the player speaks, if it is cancelled.</summary>
public sealed partial class PlayerUsingIntercom : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public IntercomState State { get; internal init; }
    internal PlayerUsingIntercom() { }
    public const int Index = 80;
    public override bool CanChange => true;
    internal static PlayerUsingIntercom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        State = (IntercomState)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)State);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUsedIntercom : Event
{
    public Player? Player { get; internal init; }
    public IntercomState State { get; internal init; }
    internal PlayerUsedIntercom() { }
    public const int Index = 81;
    public override bool CanChange => false;
    internal static PlayerUsedIntercom Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        State = (IntercomState)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)State);
    }
}

/// <summary><c>kind</c> is what the player takes in the hands.</summary>
public sealed partial class PlayerChangingItem : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item? Old { get; internal init; }
    public Item? Item { get; internal init; }
    internal PlayerChangingItem() { }
    public const int Index = 82;
    public override bool CanChange => true;
    internal static PlayerChangingItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Item = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Old is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Item is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedItem : Event
{
    public Player Player { get; internal init; } = null!;
    public Item? Old { get; internal init; }
    public Item? Item { get; internal init; }
    internal PlayerChangedItem() { }
    public const int Index = 83;
    public override bool CanChange => false;
    internal static PlayerChangedItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Item = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Old is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Item is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

/// <summary>Change <c>Throw</c>, whether the item flies away instead of falling.</summary>
public sealed partial class PlayerDroppingItem : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public bool Throw { get; set; }
    internal PlayerDroppingItem() { }
    public const int Index = 84;
    public override bool CanChange => true;
    internal static PlayerDroppingItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Throw = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Throw);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerDroppedItem : Event
{
    public Player Player { get; internal init; } = null!;
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public bool Throw { get; internal init; }
    internal PlayerDroppedItem() { }
    public const int Index = 85;
    public override bool CanChange => false;
    internal static PlayerDroppedItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Throw = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Throw);
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class PlayerDroppingAmmo : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public int Amount { get; set; }
    internal PlayerDroppingAmmo() { }
    public const int Index = 86;
    public override bool CanChange => true;
    internal static PlayerDroppingAmmo Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Amount = (int)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Kind + 1));
        w.UInt((uint)Math.Clamp(Amount, 0, 0xffff));
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerDroppedAmmo : Event
{
    public Player Player { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public int Amount { get; internal init; }
    public Pickup Pickup { get; internal init; } = null!;
    internal PlayerDroppedAmmo() { }
    public const int Index = 87;
    public override bool CanChange => false;
    internal static PlayerDroppedAmmo Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Amount = (int)r.UInt(),
        Pickup = new Pickup(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Kind + 1));
        w.UInt((uint)Math.Clamp(Amount, 0, 0xffff));
        w.UInt(Pickup.Id);
    }
}

/// <summary>A player starts to take something: items, ammo, armour or candies.</summary>
public sealed partial class PlayerSearchingPickup : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerSearchingPickup() { }
    public const int Index = 88;
    public override bool CanChange => true;
    internal static PlayerSearchingPickup Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Allowed);
    }
}

/// <summary>The time is over and the pickup becomes the player's, whatever it is.</summary>
public sealed partial class PlayerPickingUp : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerPickingUp() { }
    public const int Index = 89;
    public override bool CanChange => true;
    internal static PlayerPickingUp Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerPickedUp : Event
{
    public Player Player { get; internal init; } = null!;
    public Item? Item { get; internal init; }
    public ItemType Kind { get; internal init; }
    internal PlayerPickedUp() { }
    public const int Index = 90;
    public override bool CanChange => false;
    internal static PlayerPickedUp Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Item is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)((int)Kind + 1));
    }
}

public sealed partial class PlayerUsingItem : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerUsingItem() { }
    public const int Index = 91;
    public override bool CanChange => true;
    internal static PlayerUsingItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUsedItem : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerUsedItem() { }
    public const int Index = 92;
    public override bool CanChange => false;
    internal static PlayerUsedItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
    }
}

public sealed partial class PlayerCancellingItem : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerCancellingItem() { }
    public const int Index = 93;
    public override bool CanChange => true;
    internal static PlayerCancellingItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerCancelledItem : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerCancelledItem() { }
    public const int Index = 94;
    public override bool CanChange => false;
    internal static PlayerCancelledItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
    }
}

/// <summary>Change <c>FullForce</c>.</summary>
public sealed partial class PlayerThrowingProjectile : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public bool FullForce { get; set; }
    internal PlayerThrowingProjectile() { }
    public const int Index = 95;
    public override bool CanChange => true;
    internal static PlayerThrowingProjectile Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        FullForce = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(FullForce);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerThrewProjectile : Event
{
    public Player Player { get; internal init; } = null!;
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public bool FullForce { get; internal init; }
    internal PlayerThrewProjectile() { }
    public const int Index = 96;
    public override bool CanChange => false;
    internal static PlayerThrewProjectile Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        FullForce = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(FullForce);
    }
}

/// <summary>Change <c>Tails</c>.</summary>
public sealed partial class PlayerFlippingCoin : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Tails { get; set; }
    internal PlayerFlippingCoin() { }
    public const int Index = 97;
    public override bool CanChange => true;
    internal static PlayerFlippingCoin Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Tails = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Tails);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerFlippedCoin : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Tails { get; internal init; }
    internal PlayerFlippedCoin() { }
    public const int Index = 98;
    public override bool CanChange => false;
    internal static PlayerFlippedCoin Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Tails = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Tails);
    }
}

public sealed partial class PlayerInspectingItem : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerInspectingItem() { }
    public const int Index = 99;
    public override bool CanChange => true;
    internal static PlayerInspectingItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerInspectedItem : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerInspectedItem() { }
    public const int Index = 100;
    public override bool CanChange => false;
    internal static PlayerInspectedItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
    }
}

/// <summary>A flashlight or lantern. Change <c>Enabled</c>.</summary>
public sealed partial class PlayerTogglingLight : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Enabled { get; set; }
    internal PlayerTogglingLight() { }
    public const int Index = 101;
    public override bool CanChange => true;
    internal static PlayerTogglingLight Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Enabled = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Enabled);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerToggledLight : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerToggledLight() { }
    public const int Index = 102;
    public override bool CanChange => false;
    internal static PlayerToggledLight Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Enabled = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Enabled);
    }
}

public sealed partial class PlayerTogglingRadio : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerTogglingRadio() { }
    public const int Index = 103;
    public override bool CanChange => true;
    internal static PlayerTogglingRadio Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Enabled = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Enabled);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerToggledRadio : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerToggledRadio() { }
    public const int Index = 104;
    public override bool CanChange => false;
    internal static PlayerToggledRadio Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Enabled = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Enabled);
    }
}

/// <summary>Change <c>Range</c>: 0 is short and 1 is long.</summary>
public sealed partial class PlayerChangingRadioRange : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Range { get; set; }
    internal PlayerChangingRadioRange() { }
    public const int Index = 105;
    public override bool CanChange => true;
    internal static PlayerChangingRadioRange Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Range = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Byte((byte)Math.Clamp(Range, 0, 0xff));
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedRadioRange : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Range { get; internal init; }
    internal PlayerChangedRadioRange() { }
    public const int Index = 106;
    public override bool CanChange => false;
    internal static PlayerChangedRadioRange Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Range = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Byte((byte)Math.Clamp(Range, 0, 0xff));
    }
}

/// <summary>Takes candies from the bowl. Change <c>Candy</c> and <c>LoseHands</c>.</summary>
public sealed partial class PlayerTakingCandy : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Uses { get; internal init; }
    public Candy Candy { get; set; }
    public bool LoseHands { get; set; }
    internal PlayerTakingCandy() { }
    public const int Index = 107;
    public override bool CanChange => true;
    internal static PlayerTakingCandy Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Uses = (int)r.UInt(),
        Candy = (Candy)r.UInt(),
        LoseHands = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Uses);
        w.UInt((uint)Candy);
        w.Bool(LoseHands);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerTookCandy : Event
{
    public Player Player { get; internal init; } = null!;
    public int Uses { get; internal init; }
    public Candy Candy { get; internal init; }
    public bool LoseHands { get; internal init; }
    internal PlayerTookCandy() { }
    public const int Index = 108;
    public override bool CanChange => false;
    internal static PlayerTookCandy Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Uses = (int)r.UInt(),
        Candy = (Candy)r.UInt(),
        LoseHands = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Uses);
        w.UInt((uint)Candy);
        w.Bool(LoseHands);
    }
}

public sealed partial class PlayerShooting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerShooting() { }
    public const int Index = 109;
    public override bool CanChange => true;
    internal static PlayerShooting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerShot : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PlayerShot() { }
    public const int Index = 110;
    public override bool CanChange => false;
    internal static PlayerShot Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
    }
}

public sealed partial class PlayerDryFiring : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerDryFiring() { }
    public const int Index = 111;
    public override bool CanChange => true;
    internal static PlayerDryFiring Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerDryFired : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerDryFired() { }
    public const int Index = 112;
    public override bool CanChange => false;
    internal static PlayerDryFired Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
    }
}

public sealed partial class PlayerReloading : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerReloading() { }
    public const int Index = 113;
    public override bool CanChange => true;
    internal static PlayerReloading Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerReloaded : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerReloaded() { }
    public const int Index = 114;
    public override bool CanChange => false;
    internal static PlayerReloaded Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
    }
}

public sealed partial class PlayerUnloading : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerUnloading() { }
    public const int Index = 115;
    public override bool CanChange => true;
    internal static PlayerUnloading Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUnloaded : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal PlayerUnloaded() { }
    public const int Index = 116;
    public override bool CanChange => false;
    internal static PlayerUnloaded Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
    }
}

public sealed partial class PlayerAimed : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Aiming { get; internal init; }
    internal PlayerAimed() { }
    public const int Index = 117;
    public override bool CanChange => false;
    internal static PlayerAimed Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Aiming = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Aiming);
    }
}

/// <summary>Change <c>Code</c>.</summary>
public sealed partial class PlayerChangingAttachments : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Old { get; internal init; }
    public int Code { get; set; }
    internal PlayerChangingAttachments() { }
    public const int Index = 118;
    public override bool CanChange => true;
    internal static PlayerChangingAttachments Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Old = (int)r.UInt(),
        Code = (int)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Code);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerChangedAttachments : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Old { get; internal init; }
    public int Code { get; internal init; }
    internal PlayerChangedAttachments() { }
    public const int Index = 119;
    public override bool CanChange => false;
    internal static PlayerChangedAttachments Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Old = (int)r.UInt(),
        Code = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Code);
    }
}

/// <summary>The light of a firearm. Change <c>Enabled</c>.</summary>
public sealed partial class PlayerTogglingWeaponLight : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Enabled { get; set; }
    internal PlayerTogglingWeaponLight() { }
    public const int Index = 120;
    public override bool CanChange => true;
    internal static PlayerTogglingWeaponLight Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Enabled = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Enabled);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerToggledWeaponLight : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerToggledWeaponLight() { }
    public const int Index = 121;
    public override bool CanChange => false;
    internal static PlayerToggledWeaponLight Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Enabled = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Enabled);
    }
}

/// <summary>Change <c>Size</c>.</summary>
public sealed partial class HitmarkerSending : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public float Size { get; set; }
    internal HitmarkerSending() { }
    public const int Index = 122;
    public override bool CanChange => true;
    internal static HitmarkerSending Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Size = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Size);
        w.Bool(Allowed);
    }
}

public sealed partial class HitmarkerSent : Event
{
    public Player Player { get; internal init; } = null!;
    public float Size { get; internal init; }
    internal HitmarkerSent() { }
    public const int Index = 123;
    public override bool CanChange => false;
    internal static HitmarkerSent Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Size = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Size);
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class WindowDamaging : CancellableEvent
{
    public Player? Player { get; internal init; }
    public Window Window { get; internal init; } = null!;
    public float Amount { get; set; }
    internal WindowDamaging() { }
    public const int Index = 124;
    public override bool CanChange => true;
    internal static WindowDamaging Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Window = new Window(r.UInt()),
        Amount = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt(Window.Id);
        w.Float(Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class WindowDamaged : Event
{
    public Player? Player { get; internal init; }
    public Window Window { get; internal init; } = null!;
    public float Amount { get; internal init; }
    internal WindowDamaged() { }
    public const int Index = 125;
    public override bool CanChange => false;
    internal static WindowDamaged Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Window = new Window(r.UInt()),
        Amount = r.Float(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt(Window.Id);
        w.Float(Amount);
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class ShootingTargetDamaging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    public float Amount { get; set; }
    internal ShootingTargetDamaging() { }
    public const int Index = 126;
    public override bool CanChange => true;
    internal static ShootingTargetDamaging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Toy = new Toy(r.UInt()),
        Amount = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Toy.Id);
        w.Float(Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class ShootingTargetDamaged : Event
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    public float Amount { get; internal init; }
    internal ShootingTargetDamaged() { }
    public const int Index = 127;
    public override bool CanChange => false;
    internal static ShootingTargetDamaged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Toy = new Toy(r.UInt()),
        Amount = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Toy.Id);
        w.Float(Amount);
    }
}

/// <summary>Change <c>CanOpen</c>, whether the player's cards and role are enough. Cancelling does nothing at all, not even the sound of a refusal.</summary>
public sealed partial class PlayerInteractingDoor : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    public bool CanOpen { get; set; }
    internal PlayerInteractingDoor() { }
    public const int Index = 128;
    public override bool CanChange => true;
    internal static PlayerInteractingDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        CanOpen = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Bool(CanOpen);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerInteractedDoor : Event
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    public bool CanOpen { get; internal init; }
    internal PlayerInteractedDoor() { }
    public const int Index = 129;
    public override bool CanChange => false;
    internal static PlayerInteractedDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        CanOpen = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Bool(CanOpen);
    }
}

public sealed partial class PlayerInteractingElevator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Elevator Elevator { get; internal init; } = null!;
    internal PlayerInteractingElevator() { }
    public const int Index = 130;
    public override bool CanChange => true;
    internal static PlayerInteractingElevator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Elevator = new Elevator(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Elevator.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerInteractedElevator : Event
{
    public Player Player { get; internal init; } = null!;
    public Elevator Elevator { get; internal init; } = null!;
    internal PlayerInteractedElevator() { }
    public const int Index = 131;
    public override bool CanChange => false;
    internal static PlayerInteractedElevator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Elevator = new Elevator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Elevator.Id);
    }
}

/// <summary>Change <c>CanOpen</c>.</summary>
public sealed partial class PlayerInteractingLocker : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Locker Locker { get; internal init; } = null!;
    public int Chamber { get; internal init; }
    public bool CanOpen { get; set; }
    internal PlayerInteractingLocker() { }
    public const int Index = 132;
    public override bool CanChange => true;
    internal static PlayerInteractingLocker Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Locker = new Locker(r.UInt()),
        Chamber = (int)r.UInt(),
        CanOpen = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Locker.Id);
        w.UInt((uint)Chamber);
        w.Bool(CanOpen);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerInteractedLocker : Event
{
    public Player Player { get; internal init; } = null!;
    public Locker Locker { get; internal init; } = null!;
    public int Chamber { get; internal init; }
    public bool CanOpen { get; internal init; }
    internal PlayerInteractedLocker() { }
    public const int Index = 133;
    public override bool CanChange => false;
    internal static PlayerInteractedLocker Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Locker = new Locker(r.UInt()),
        Chamber = (int)r.UInt(),
        CanOpen = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Locker.Id);
        w.UInt((uint)Chamber);
        w.Bool(CanOpen);
    }
}

/// <summary>A player touches a generator, before the events below.</summary>
public sealed partial class PlayerInteractingGenerator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    public bool Lever { get; internal init; }
    internal PlayerInteractingGenerator() { }
    public const int Index = 134;
    public override bool CanChange => true;
    internal static PlayerInteractingGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        Lever = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(Lever);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerInteractedGenerator : Event
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    public bool Lever { get; internal init; }
    internal PlayerInteractedGenerator() { }
    public const int Index = 135;
    public override bool CanChange => false;
    internal static PlayerInteractedGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        Lever = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(Lever);
    }
}

/// <summary>Change <c>CanOpen</c>.</summary>
public sealed partial class PlayerUnlockingGenerator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    public bool CanOpen { get; set; }
    internal PlayerUnlockingGenerator() { }
    public const int Index = 136;
    public override bool CanChange => true;
    internal static PlayerUnlockingGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        CanOpen = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(CanOpen);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUnlockedGenerator : Event
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerUnlockedGenerator() { }
    public const int Index = 137;
    public override bool CanChange => false;
    internal static PlayerUnlockedGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
    }
}

public sealed partial class PlayerOpeningGenerator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerOpeningGenerator() { }
    public const int Index = 138;
    public override bool CanChange => true;
    internal static PlayerOpeningGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerOpenedGenerator : Event
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerOpenedGenerator() { }
    public const int Index = 139;
    public override bool CanChange => false;
    internal static PlayerOpenedGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
    }
}

public sealed partial class PlayerClosingGenerator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerClosingGenerator() { }
    public const int Index = 140;
    public override bool CanChange => true;
    internal static PlayerClosingGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerClosedGenerator : Event
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerClosedGenerator() { }
    public const int Index = 141;
    public override bool CanChange => false;
    internal static PlayerClosedGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
    }
}

public sealed partial class PlayerActivatingGenerator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerActivatingGenerator() { }
    public const int Index = 142;
    public override bool CanChange => true;
    internal static PlayerActivatingGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerActivatedGenerator : Event
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerActivatedGenerator() { }
    public const int Index = 143;
    public override bool CanChange => false;
    internal static PlayerActivatedGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
    }
}

public sealed partial class PlayerDeactivatingGenerator : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerDeactivatingGenerator() { }
    public const int Index = 144;
    public override bool CanChange => true;
    internal static PlayerDeactivatingGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerDeactivatedGenerator : Event
{
    public Player Player { get; internal init; } = null!;
    public Generator Generator { get; internal init; } = null!;
    internal PlayerDeactivatedGenerator() { }
    public const int Index = 145;
    public override bool CanChange => false;
    internal static PlayerDeactivatedGenerator Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Generator = new Generator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Generator.Id);
    }
}

/// <summary>The countdown of a generator is over. Cancelling switches it off again.</summary>
public sealed partial class GeneratorEngaging : CancellableEvent
{
    public Generator Generator { get; internal init; } = null!;
    internal GeneratorEngaging() { }
    public const int Index = 146;
    public override bool CanChange => true;
    internal static GeneratorEngaging Read(ref Reader r) => new()
    {
        Generator = new Generator(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Generator.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class GeneratorEngaged : Event
{
    public Generator Generator { get; internal init; } = null!;
    internal GeneratorEngaged() { }
    public const int Index = 147;
    public override bool CanChange => false;
    internal static GeneratorEngaged Read(ref Reader r) => new()
    {
        Generator = new Generator(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Generator.Id);
    }
}

/// <summary>A player uses an interactable toy.</summary>
public sealed partial class PlayerInteractingToy : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    internal PlayerInteractingToy() { }
    public const int Index = 148;
    public override bool CanChange => true;
    internal static PlayerInteractingToy Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Toy = new Toy(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Toy.Id);
        w.Bool(Allowed);
    }
}

/// <summary>The player used it, for as long as it asks for.</summary>
public sealed partial class PlayerInteractedToy : Event
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    internal PlayerInteractedToy() { }
    public const int Index = 149;
    public override bool CanChange => false;
    internal static PlayerInteractedToy Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Toy = new Toy(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Toy.Id);
    }
}

public sealed partial class PlayerAbortedToy : Event
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    internal PlayerAbortedToy() { }
    public const int Index = 150;
    public override bool CanChange => false;
    internal static PlayerAbortedToy Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Toy = new Toy(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Toy.Id);
    }
}

/// <summary>A Tesla gate sees a player close enough to shock.</summary>
public sealed partial class TeslaTriggering : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Tesla Tesla { get; internal init; } = null!;
    internal TeslaTriggering() { }
    public const int Index = 151;
    public override bool CanChange => true;
    internal static TeslaTriggering Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Tesla = new Tesla(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Tesla.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class TeslaTriggered : Event
{
    public Player Player { get; internal init; } = null!;
    public Tesla Tesla { get; internal init; } = null!;
    internal TeslaTriggered() { }
    public const int Index = 152;
    public override bool CanChange => false;
    internal static TeslaTriggered Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Tesla = new Tesla(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Tesla.Id);
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class DoorDamaging : CancellableEvent
{
    public Door Door { get; internal init; } = null!;
    public float Amount { get; set; }
    internal DoorDamaging() { }
    public const int Index = 153;
    public override bool CanChange => true;
    internal static DoorDamaging Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Amount = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.Float(Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class DoorDamaged : Event
{
    public Door Door { get; internal init; } = null!;
    public float Amount { get; internal init; }
    internal DoorDamaged() { }
    public const int Index = 154;
    public override bool CanChange => false;
    internal static DoorDamaged Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Amount = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.Float(Amount);
    }
}

public sealed partial class DoorRepairing : CancellableEvent
{
    public Door Door { get; internal init; } = null!;
    internal DoorRepairing() { }
    public const int Index = 155;
    public override bool CanChange => true;
    internal static DoorRepairing Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class DoorRepaired : Event
{
    public Door Door { get; internal init; } = null!;
    internal DoorRepaired() { }
    public const int Index = 156;
    public override bool CanChange => false;
    internal static DoorRepaired Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
    }
}

public sealed partial class DoorLockChanged : Event
{
    public Door Door { get; internal init; } = null!;
    public DoorLock Old { get; internal init; }
    public DoorLock Locks { get; internal init; }
    internal DoorLockChanged() { }
    public const int Index = 157;
    public override bool CanChange => false;
    internal static DoorLockChanged Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Old = (DoorLock)r.UInt(),
        Locks = (DoorLock)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Locks);
    }
}

public sealed partial class ElevatorChanged : Event
{
    public Elevator Elevator { get; internal init; } = null!;
    public ElevatorSequence Old { get; internal init; }
    public ElevatorSequence Sequence { get; internal init; }
    internal ElevatorChanged() { }
    public const int Index = 158;
    public override bool CanChange => false;
    internal static ElevatorChanged Read(ref Reader r) => new()
    {
        Elevator = new Elevator(r.UInt()),
        Old = (ElevatorSequence)r.UInt(),
        Sequence = (ElevatorSequence)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Elevator.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Sequence);
    }
}

public sealed partial class RoomLightsChanged : Event
{
    public Room Room { get; internal init; } = null!;
    public bool On { get; internal init; }
    internal RoomLightsChanged() { }
    public const int Index = 159;
    public override bool CanChange => false;
    internal static RoomLightsChanged Read(ref Reader r) => new()
    {
        Room = new Room(r.UInt()),
        On = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Room.Id);
        w.Bool(On);
    }
}

public sealed partial class RoomColorChanged : Event
{
    public Room Room { get; internal init; } = null!;
    public Color? Color { get; internal init; }
    internal RoomColorChanged() { }
    public const int Index = 160;
    public override bool CanChange => false;
    internal static RoomColorChanged Read(ref Reader r) => new()
    {
        Room = new Room(r.UInt()),
        Color = (r.Bool() ? r.Color() : (Color?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Room.Id);
        { if (Color is { } v0) { w.Bool(true); w.Color(v0); } else { w.Bool(false); } }
    }
}

public sealed partial class PickupCreated : Event
{
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PickupCreated() { }
    public const int Index = 161;
    public override bool CanChange => false;
    internal static PickupCreated Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
    }
}

public sealed partial class PickupDestroyed : Event
{
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal PickupDestroyed() { }
    public const int Index = 162;
    public override bool CanChange => false;
    internal static PickupDestroyed Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
    }
}

/// <summary>The map places an item. Change <c>Kind</c>.</summary>
public sealed partial class ItemSpawning : CancellableEvent
{
    public ItemType Kind { get; set; }
    public Vector3 Position { get; internal init; }
    internal ItemSpawning() { }
    public const int Index = 163;
    public override bool CanChange => true;
    internal static ItemSpawning Read(ref Reader r) => new()
    {
        Kind = (ItemType)((int)r.UInt() - 1),
        Position = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)((int)Kind + 1));
        w.Vector3(Position);
        w.Bool(Allowed);
    }
}

public sealed partial class ItemSpawned : Event
{
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    internal ItemSpawned() { }
    public const int Index = 164;
    public override bool CanChange => false;
    internal static ItemSpawned Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
    }
}

/// <summary>The fuse of a grenade or another projectile is over. Change <c>Position</c>.</summary>
public sealed partial class ProjectileExploding : CancellableEvent
{
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public Player? Player { get; internal init; }
    public Vector3 Position { get; set; }
    internal ProjectileExploding() { }
    public const int Index = 165;
    public override bool CanChange => true;
    internal static ProjectileExploding Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
        w.Bool(Allowed);
    }
}

public sealed partial class ProjectileExploded : Event
{
    public ItemType Kind { get; internal init; }
    public Player? Player { get; internal init; }
    public Vector3 Position { get; internal init; }
    internal ProjectileExploded() { }
    public const int Index = 166;
    public override bool CanChange => false;
    internal static ProjectileExploded Read(ref Reader r) => new()
    {
        Kind = (ItemType)((int)r.UInt() - 1),
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)((int)Kind + 1));
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
    }
}

/// <summary>Change <c>Position</c>.</summary>
public sealed partial class ExplosionSpawning : CancellableEvent
{
    public Player? Player { get; internal init; }
    public Vector3 Position { get; set; }
    public ExplosionKind Kind { get; internal init; }
    internal ExplosionSpawning() { }
    public const int Index = 167;
    public override bool CanChange => true;
    internal static ExplosionSpawning Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
        Kind = (ExplosionKind)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
        w.UInt((uint)Kind);
        w.Bool(Allowed);
    }
}

public sealed partial class ExplosionSpawned : Event
{
    public Player? Player { get; internal init; }
    public Vector3 Position { get; internal init; }
    public ExplosionKind Kind { get; internal init; }
    internal ExplosionSpawned() { }
    public const int Index = 168;
    public override bool CanChange => false;
    internal static ExplosionSpawned Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
        Kind = (ExplosionKind)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
        w.UInt((uint)Kind);
    }
}

/// <summary><c>Player</c> is <c>null</c> if the server starts it.</summary>
public sealed partial class WarheadStarting : CancellableEvent
{
    public Player? Player { get; internal init; }
    public bool Automatic { get; internal init; }
    internal WarheadStarting() { }
    public const int Index = 169;
    public override bool CanChange => true;
    internal static WarheadStarting Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Automatic = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Automatic);
        w.Bool(Allowed);
    }
}

public sealed partial class WarheadStarted : Event
{
    public Player? Player { get; internal init; }
    public bool Automatic { get; internal init; }
    internal WarheadStarted() { }
    public const int Index = 170;
    public override bool CanChange => false;
    internal static WarheadStarted Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Automatic = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Automatic);
    }
}

public sealed partial class WarheadStopping : CancellableEvent
{
    public Player? Player { get; internal init; }
    internal WarheadStopping() { }
    public const int Index = 171;
    public override bool CanChange => true;
    internal static WarheadStopping Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class WarheadStopped : Event
{
    public Player? Player { get; internal init; }
    internal WarheadStopped() { }
    public const int Index = 172;
    public override bool CanChange => false;
    internal static WarheadStopped Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

public sealed partial class WarheadDetonating : CancellableEvent
{
    public Player? Player { get; internal init; }
    internal WarheadDetonating() { }
    public const int Index = 173;
    public override bool CanChange => true;
    internal static WarheadDetonating Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class WarheadDetonated : Event
{
    public Player? Player { get; internal init; }
    internal WarheadDetonated() { }
    public const int Index = 174;
    public override bool CanChange => false;
    internal static WarheadDetonated Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

/// <summary>Nobody is left to come back, so the warhead starts for good.</summary>
public sealed partial class DeadmanActivating : CancellableEvent
{
    internal DeadmanActivating() { }
    public const int Index = 175;
    public override bool CanChange => true;
    internal static DeadmanActivating Read(ref Reader r) => new()
    {
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Bool(Allowed);
    }
}

public sealed partial class DeadmanActivated : Event
{
    internal DeadmanActivated() { }
    public const int Index = 176;
    public override bool CanChange => false;
    internal static DeadmanActivated Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>Change <c>Enabled</c>.</summary>
public sealed partial class PlayerUsingWarheadLever : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Enabled { get; set; }
    internal PlayerUsingWarheadLever() { }
    public const int Index = 177;
    public override bool CanChange => true;
    internal static PlayerUsingWarheadLever Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Enabled = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Enabled);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUsedWarheadLever : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Enabled { get; internal init; }
    internal PlayerUsedWarheadLever() { }
    public const int Index = 178;
    public override bool CanChange => false;
    internal static PlayerUsedWarheadLever Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Enabled = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Enabled);
    }
}

/// <summary>The cover of the button on the surface. Change <c>CanOpen</c>.</summary>
public sealed partial class PlayerUnlockingWarhead : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool CanOpen { get; set; }
    internal PlayerUnlockingWarhead() { }
    public const int Index = 179;
    public override bool CanChange => true;
    internal static PlayerUnlockingWarhead Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        CanOpen = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(CanOpen);
        w.Bool(Allowed);
    }
}

public sealed partial class PlayerUnlockedWarhead : Event
{
    public Player Player { get; internal init; } = null!;
    internal PlayerUnlockedWarhead() { }
    public const int Index = 180;
    public override bool CanChange => false;
    internal static PlayerUnlockedWarhead Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class DecontaminationAnnounced : Event
{
    public int Phase { get; internal init; }
    internal DecontaminationAnnounced() { }
    public const int Index = 181;
    public override bool CanChange => false;
    internal static DecontaminationAnnounced Read(ref Reader r) => new()
    {
        Phase = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Phase);
    }
}

public sealed partial class DecontaminationStarting : CancellableEvent
{
    internal DecontaminationStarting() { }
    public const int Index = 182;
    public override bool CanChange => true;
    internal static DecontaminationStarting Read(ref Reader r) => new()
    {
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Bool(Allowed);
    }
}

public sealed partial class DecontaminationStarted : Event
{
    internal DecontaminationStarted() { }
    public const int Index = 183;
    public override bool CanChange => false;
    internal static DecontaminationStarted Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>Change <c>Text</c> and <c>Subtitles</c>. The death of an SCP comes as <c>ScpTerminationAnnouncing</c> instead.</summary>
public sealed partial class CassieQueuing : CancellableEvent
{
    public string Text { get; set; } = "";
    public string? Subtitles { get; set; }
    internal CassieQueuing() { }
    public const int Index = 184;
    public override bool CanChange => true;
    internal static CassieQueuing Read(ref Reader r) => new()
    {
        Text = r.Text(),
        Subtitles = (r.Bool() ? r.Text() : (string?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.Text(Text);
        { if (Subtitles is { } v0) { w.Bool(true); w.Text(v0); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class CassieQueued : Event
{
    public string Text { get; internal init; } = "";
    internal CassieQueued() { }
    public const int Index = 185;
    public override bool CanChange => false;
    internal static CassieQueued Read(ref Reader r) => new()
    {
        Text = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.Text(Text);
    }
}

public sealed partial class CassiePlaying : Event
{
    public string Text { get; internal init; } = "";
    internal CassiePlaying() { }
    public const int Index = 186;
    public override bool CanChange => false;
    internal static CassiePlaying Read(ref Reader r) => new()
    {
        Text = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.Text(Text);
    }
}

public sealed partial class CassieFinished : Event
{
    internal CassieFinished() { }
    public const int Index = 187;
    public override bool CanChange => false;
    internal static CassieFinished Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>The death of an SCP is about to be announced.</summary>
public sealed partial class ScpTerminationAnnouncing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public RoleTypeId Role { get; internal init; }
    internal ScpTerminationAnnouncing() { }
    public const int Index = 188;
    public override bool CanChange => true;
    internal static ScpTerminationAnnouncing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Role + 1));
        w.Bool(Allowed);
    }
}

/// <summary>Change <c>Players</c>, who spawns.</summary>
public sealed partial class WaveRespawning : CancellableEvent
{
    public WaveKind Wave { get; internal init; }
    public List<Player> Players { get; set; } = [];
    internal WaveRespawning() { }
    public const int Index = 189;
    public override bool CanChange => true;
    internal static WaveRespawning Read(ref Reader r) => new()
    {
        Wave = (WaveKind)r.UInt(),
        Players = r.List(static (ref Reader r) => new Player(r.UInt())),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Wave);
        w.UInt((uint)Players.Count); foreach (var v0 in Players) { w.UInt(v0.Id); }
        w.Bool(Allowed);
    }
}

public sealed partial class WaveRespawned : Event
{
    public WaveKind Wave { get; internal init; }
    public List<Player> Players { get; internal init; } = [];
    internal WaveRespawned() { }
    public const int Index = 190;
    public override bool CanChange => false;
    internal static WaveRespawned Read(ref Reader r) => new()
    {
        Wave = (WaveKind)r.UInt(),
        Players = r.List(static (ref Reader r) => new Player(r.UInt())),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Wave);
        w.UInt((uint)Players.Count); foreach (var v0 in Players) { w.UInt(v0.Id); }
    }
}

/// <summary>The vehicle of a wave is about to leave.</summary>
public sealed partial class WaveArriving : CancellableEvent
{
    public WaveKind Wave { get; internal init; }
    internal WaveArriving() { }
    public const int Index = 191;
    public override bool CanChange => true;
    internal static WaveArriving Read(ref Reader r) => new()
    {
        Wave = (WaveKind)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Wave);
        w.Bool(Allowed);
    }
}

public sealed partial class WaveArrived : Event
{
    public WaveKind Wave { get; internal init; }
    internal WaveArrived() { }
    public const int Index = 192;
    public override bool CanChange => false;
    internal static WaveArrived Read(ref Reader r) => new()
    {
        Wave = (WaveKind)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Wave);
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class InfluenceChanging : CancellableEvent
{
    public Faction Faction { get; internal init; }
    public float Amount { get; set; }
    internal InfluenceChanging() { }
    public const int Index = 193;
    public override bool CanChange => true;
    internal static InfluenceChanging Read(ref Reader r) => new()
    {
        Faction = (Faction)r.UInt(),
        Amount = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Faction);
        w.Float(Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class InfluenceChanged : Event
{
    public Faction Faction { get; internal init; }
    public float Influence { get; internal init; }
    internal InfluenceChanged() { }
    public const int Index = 194;
    public override bool CanChange => false;
    internal static InfluenceChanged Read(ref Reader r) => new()
    {
        Faction = (Faction)r.UInt(),
        Influence = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Faction);
        w.Float(Influence);
    }
}

/// <summary>Change <c>Knob</c>.</summary>
public sealed partial class Scp914Activating : CancellableEvent
{
    public Player? Player { get; internal init; }
    public KnobSetting Knob { get; set; }
    internal Scp914Activating() { }
    public const int Index = 195;
    public override bool CanChange => true;
    internal static Scp914Activating Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Knob = (KnobSetting)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)Knob);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp914Activated : Event
{
    public Player? Player { get; internal init; }
    public KnobSetting Knob { get; internal init; }
    internal Scp914Activated() { }
    public const int Index = 196;
    public override bool CanChange => false;
    internal static Scp914Activated Read(ref Reader r) => new()
    {
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Knob = (KnobSetting)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)Knob);
    }
}

/// <summary>Change <c>Knob</c>.</summary>
public sealed partial class Scp914KnobChanging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public KnobSetting Old { get; internal init; }
    public KnobSetting Knob { get; set; }
    internal Scp914KnobChanging() { }
    public const int Index = 197;
    public override bool CanChange => true;
    internal static Scp914KnobChanging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (KnobSetting)r.UInt(),
        Knob = (KnobSetting)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Knob);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp914KnobChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public KnobSetting Old { get; internal init; }
    public KnobSetting Knob { get; internal init; }
    internal Scp914KnobChanged() { }
    public const int Index = 198;
    public override bool CanChange => false;
    internal static Scp914KnobChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = (KnobSetting)r.UInt(),
        Knob = (KnobSetting)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Old);
        w.UInt((uint)Knob);
    }
}

/// <summary>Change <c>Position</c>, where it comes out.</summary>
public sealed partial class Scp914ProcessingPickup : CancellableEvent
{
    public Pickup Pickup { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public KnobSetting Knob { get; internal init; }
    public Vector3 Position { get; set; }
    internal Scp914ProcessingPickup() { }
    public const int Index = 199;
    public override bool CanChange => true;
    internal static Scp914ProcessingPickup Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Knob = (KnobSetting)r.UInt(),
        Position = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt((uint)((int)Kind + 1));
        w.UInt((uint)Knob);
        w.Vector3(Position);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp914ProcessedPickup : Event
{
    public ItemType Old { get; internal init; }
    public List<Pickup> Pickups { get; internal init; } = [];
    public KnobSetting Knob { get; internal init; }
    internal Scp914ProcessedPickup() { }
    public const int Index = 200;
    public override bool CanChange => false;
    internal static Scp914ProcessedPickup Read(ref Reader r) => new()
    {
        Old = (ItemType)((int)r.UInt() - 1),
        Pickups = r.List(static (ref Reader r) => new Pickup(r.UInt())),
        Knob = (KnobSetting)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)Pickups.Count); foreach (var v0 in Pickups) { w.UInt(v0.Id); }
        w.UInt((uint)Knob);
    }
}

public sealed partial class Scp914ProcessingPlayer : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public KnobSetting Knob { get; internal init; }
    public Vector3 Position { get; internal init; }
    internal Scp914ProcessingPlayer() { }
    public const int Index = 201;
    public override bool CanChange => true;
    internal static Scp914ProcessingPlayer Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Knob = (KnobSetting)r.UInt(),
        Position = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Knob);
        w.Vector3(Position);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp914ProcessedPlayer : Event
{
    public Player Player { get; internal init; } = null!;
    public KnobSetting Knob { get; internal init; }
    internal Scp914ProcessedPlayer() { }
    public const int Index = 202;
    public override bool CanChange => false;
    internal static Scp914ProcessedPlayer Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Knob = (KnobSetting)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Knob);
    }
}

public sealed partial class Scp914ProcessingItem : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public KnobSetting Knob { get; internal init; }
    internal Scp914ProcessingItem() { }
    public const int Index = 203;
    public override bool CanChange => true;
    internal static Scp914ProcessingItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Knob = (KnobSetting)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)((int)Kind + 1));
        w.UInt((uint)Knob);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp914ProcessedItem : Event
{
    public Player Player { get; internal init; } = null!;
    public Item? Item { get; internal init; }
    public ItemType Old { get; internal init; }
    public KnobSetting Knob { get; internal init; }
    internal Scp914ProcessedItem() { }
    public const int Index = 204;
    public override bool CanChange => false;
    internal static Scp914ProcessedItem Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Old = (ItemType)((int)r.UInt() - 1),
        Knob = (KnobSetting)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Item is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)Knob);
    }
}

/// <summary>SCP-049 hits somebody. Change <c>InstantKill</c>.</summary>
public sealed partial class Scp049Attacking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public bool InstantKill { get; set; }
    internal Scp049Attacking() { }
    public const int Index = 205;
    public override bool CanChange => true;
    internal static Scp049Attacking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        InstantKill = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(InstantKill);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp049Attacked : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public bool InstantKill { get; internal init; }
    internal Scp049Attacked() { }
    public const int Index = 206;
    public override bool CanChange => false;
    internal static Scp049Attacked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        InstantKill = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(InstantKill);
    }
}

public sealed partial class Scp049StartingResurrection : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    public Player? Target { get; internal init; }
    internal Scp049StartingResurrection() { }
    public const int Index = 207;
    public override bool CanChange => true;
    internal static Scp049StartingResurrection Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class Scp049Resurrecting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp049Resurrecting() { }
    public const int Index = 208;
    public override bool CanChange => true;
    internal static Scp049Resurrecting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp049Resurrected : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp049Resurrected() { }
    public const int Index = 209;
    public override bool CanChange => false;
    internal static Scp049Resurrected Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp049UsingCall : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal Scp049UsingCall() { }
    public const int Index = 210;
    public override bool CanChange => true;
    internal static Scp049UsingCall Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp049UsedCall : Event
{
    public Player Player { get; internal init; } = null!;
    internal Scp049UsedCall() { }
    public const int Index = 211;
    public override bool CanChange => false;
    internal static Scp049UsedCall Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class Scp049UsingSense : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Target { get; internal init; }
    internal Scp049UsingSense() { }
    public const int Index = 212;
    public override bool CanChange => true;
    internal static Scp049UsingSense Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class Scp049UsedSense : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Target { get; internal init; }
    internal Scp049UsedSense() { }
    public const int Index = 213;
    public override bool CanChange => false;
    internal static Scp049UsedSense Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

public sealed partial class Scp049LostTarget : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp049LostTarget() { }
    public const int Index = 214;
    public override bool CanChange => false;
    internal static Scp049LostTarget Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp049KilledTarget : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp049KilledTarget() { }
    public const int Index = 215;
    public override bool CanChange => false;
    internal static Scp049KilledTarget Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp0492ConsumingCorpse : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    internal Scp0492ConsumingCorpse() { }
    public const int Index = 216;
    public override bool CanChange => true;
    internal static Scp0492ConsumingCorpse Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        w.Bool(Allowed);
    }
}

/// <summary>The corpse is eaten.</summary>
public sealed partial class Scp0492ConsumedCorpse : Event
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    internal Scp0492ConsumedCorpse() { }
    public const int Index = 217;
    public override bool CanChange => false;
    internal static Scp0492ConsumedCorpse Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
    }
}

/// <summary>Change <c>Camera</c>.</summary>
public sealed partial class Scp079ChangingCamera : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Camera Camera { get; set; } = null!;
    internal Scp079ChangingCamera() { }
    public const int Index = 218;
    public override bool CanChange => true;
    internal static Scp079ChangingCamera Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Camera = new Camera(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Camera.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079ChangedCamera : Event
{
    public Player Player { get; internal init; } = null!;
    public Camera Camera { get; internal init; } = null!;
    internal Scp079ChangedCamera() { }
    public const int Index = 219;
    public override bool CanChange => false;
    internal static Scp079ChangedCamera Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Camera = new Camera(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Camera.Id);
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class Scp079GainingExperience : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Amount { get; set; }
    internal Scp079GainingExperience() { }
    public const int Index = 220;
    public override bool CanChange => true;
    internal static Scp079GainingExperience Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Amount = (int)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079GainedExperience : Event
{
    public Player Player { get; internal init; } = null!;
    public int Amount { get; internal init; }
    internal Scp079GainedExperience() { }
    public const int Index = 221;
    public override bool CanChange => false;
    internal static Scp079GainedExperience Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Amount = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Amount);
    }
}

/// <summary><c>Tier</c> counts from 1, like the levels players see.</summary>
public sealed partial class Scp079LevelingUp : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Tier { get; internal init; }
    internal Scp079LevelingUp() { }
    public const int Index = 222;
    public override bool CanChange => true;
    internal static Scp079LevelingUp Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Tier = (int)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Tier);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079LeveledUp : Event
{
    public Player Player { get; internal init; } = null!;
    public int Tier { get; internal init; }
    internal Scp079LeveledUp() { }
    public const int Index = 223;
    public override bool CanChange => false;
    internal static Scp079LeveledUp Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Tier = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Tier);
    }
}

public sealed partial class Scp079LockingDoor : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal Scp079LockingDoor() { }
    public const int Index = 224;
    public override bool CanChange => true;
    internal static Scp079LockingDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079LockedDoor : Event
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal Scp079LockedDoor() { }
    public const int Index = 225;
    public override bool CanChange => false;
    internal static Scp079LockedDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
    }
}

public sealed partial class Scp079UnlockingDoor : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal Scp079UnlockingDoor() { }
    public const int Index = 226;
    public override bool CanChange => true;
    internal static Scp079UnlockingDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079UnlockedDoor : Event
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal Scp079UnlockedDoor() { }
    public const int Index = 227;
    public override bool CanChange => false;
    internal static Scp079UnlockedDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
    }
}

public sealed partial class Scp079LockingRoom : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Room Room { get; internal init; } = null!;
    internal Scp079LockingRoom() { }
    public const int Index = 228;
    public override bool CanChange => true;
    internal static Scp079LockingRoom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Room = new Room(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Room.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079LockedRoom : Event
{
    public Player Player { get; internal init; } = null!;
    public Room Room { get; internal init; } = null!;
    internal Scp079LockedRoom() { }
    public const int Index = 229;
    public override bool CanChange => false;
    internal static Scp079LockedRoom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Room = new Room(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Room.Id);
    }
}

public sealed partial class Scp079UnlockedRoom : Event
{
    public Player Player { get; internal init; } = null!;
    public Room Room { get; internal init; } = null!;
    internal Scp079UnlockedRoom() { }
    public const int Index = 230;
    public override bool CanChange => false;
    internal static Scp079UnlockedRoom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Room = new Room(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Room.Id);
    }
}

public sealed partial class Scp079BlackingOutRoom : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Room Room { get; internal init; } = null!;
    internal Scp079BlackingOutRoom() { }
    public const int Index = 231;
    public override bool CanChange => true;
    internal static Scp079BlackingOutRoom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Room = new Room(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Room.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079BlackedOutRoom : Event
{
    public Player Player { get; internal init; } = null!;
    public Room Room { get; internal init; } = null!;
    internal Scp079BlackedOutRoom() { }
    public const int Index = 232;
    public override bool CanChange => false;
    internal static Scp079BlackedOutRoom Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Room = new Room(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Room.Id);
    }
}

public sealed partial class Scp079BlackingOutZone : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public FacilityZone Zone { get; internal init; }
    internal Scp079BlackingOutZone() { }
    public const int Index = 233;
    public override bool CanChange => true;
    internal static Scp079BlackingOutZone Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Zone = (FacilityZone)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Zone);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079BlackedOutZone : Event
{
    public Player Player { get; internal init; } = null!;
    public FacilityZone Zone { get; internal init; }
    internal Scp079BlackedOutZone() { }
    public const int Index = 234;
    public override bool CanChange => false;
    internal static Scp079BlackedOutZone Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Zone = (FacilityZone)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Zone);
    }
}

public sealed partial class Scp079UsingTesla : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Tesla Tesla { get; internal init; } = null!;
    internal Scp079UsingTesla() { }
    public const int Index = 235;
    public override bool CanChange => true;
    internal static Scp079UsingTesla Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Tesla = new Tesla(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Tesla.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079UsedTesla : Event
{
    public Player Player { get; internal init; } = null!;
    public Tesla Tesla { get; internal init; } = null!;
    internal Scp079UsedTesla() { }
    public const int Index = 236;
    public override bool CanChange => false;
    internal static Scp079UsedTesla Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Tesla = new Tesla(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Tesla.Id);
    }
}

/// <summary>Change <c>Position</c> and <c>Ping</c>.</summary>
public sealed partial class Scp079Pinging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Vector3 Position { get; set; }
    public PingType Ping { get; set; }
    internal Scp079Pinging() { }
    public const int Index = 237;
    public override bool CanChange => true;
    internal static Scp079Pinging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Position = r.Vector3(),
        Ping = (PingType)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Vector3(Position);
        w.UInt((uint)Ping);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079Pinged : Event
{
    public Player Player { get; internal init; } = null!;
    public Vector3 Position { get; internal init; }
    public PingType Ping { get; internal init; }
    internal Scp079Pinged() { }
    public const int Index = 238;
    public override bool CanChange => false;
    internal static Scp079Pinged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Position = r.Vector3(),
        Ping = (PingType)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Vector3(Position);
        w.UInt((uint)Ping);
    }
}

public sealed partial class Scp079Recontaining : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Activator { get; internal init; }
    internal Scp079Recontaining() { }
    public const int Index = 239;
    public override bool CanChange => true;
    internal static Scp079Recontaining Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Activator = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Activator is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079Recontained : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Activator { get; internal init; }
    internal Scp079Recontained() { }
    public const int Index = 240;
    public override bool CanChange => false;
    internal static Scp079Recontained Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Activator = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Activator is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

/// <summary>SCP-2176 cuts the signal, or gives it back with 0 <c>Seconds</c>. Change <c>Seconds</c>.</summary>
public sealed partial class Scp079LosingSignal : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public float Seconds { get; set; }
    internal Scp079LosingSignal() { }
    public const int Index = 241;
    public override bool CanChange => true;
    internal static Scp079LosingSignal Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Seconds = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Seconds);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp079LostSignal : Event
{
    public Player Player { get; internal init; } = null!;
    public float Seconds { get; internal init; }
    internal Scp079LostSignal() { }
    public const int Index = 242;
    public override bool CanChange => false;
    internal static Scp079LostSignal Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Seconds = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Seconds);
    }
}

public sealed partial class Scp079StartedScan : Event
{
    public Player Player { get; internal init; } = null!;
    internal Scp079StartedScan() { }
    public const int Index = 243;
    public override bool CanChange => false;
    internal static Scp079StartedScan Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class Scp079FinishedScan : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Target { get; internal init; }
    internal Scp079FinishedScan() { }
    public const int Index = 244;
    public override bool CanChange => false;
    internal static Scp079FinishedScan Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

/// <summary>Comes again every frame while they look, if it is cancelled.</summary>
public sealed partial class Scp096AddingTarget : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public bool Looking { get; internal init; }
    internal Scp096AddingTarget() { }
    public const int Index = 245;
    public override bool CanChange => true;
    internal static Scp096AddingTarget Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Looking = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Looking);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp096AddedTarget : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public bool Looking { get; internal init; }
    internal Scp096AddedTarget() { }
    public const int Index = 246;
    public override bool CanChange => false;
    internal static Scp096AddedTarget Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Looking = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Looking);
    }
}

/// <summary>Change <c>Seconds</c>.</summary>
public sealed partial class Scp096Enraging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public float Seconds { get; set; }
    internal Scp096Enraging() { }
    public const int Index = 247;
    public override bool CanChange => true;
    internal static Scp096Enraging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Seconds = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Seconds);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp096Enraged : Event
{
    public Player Player { get; internal init; } = null!;
    public float Seconds { get; internal init; }
    internal Scp096Enraged() { }
    public const int Index = 248;
    public override bool CanChange => false;
    internal static Scp096Enraged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Seconds = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Seconds);
    }
}

public sealed partial class Scp096ChangedState : Event
{
    public Player Player { get; internal init; } = null!;
    public Scp096State State { get; internal init; }
    internal Scp096ChangedState() { }
    public const int Index = 249;
    public override bool CanChange => false;
    internal static Scp096ChangedState Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        State = (Scp096State)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)State);
    }
}

public sealed partial class Scp096Charging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal Scp096Charging() { }
    public const int Index = 250;
    public override bool CanChange => true;
    internal static Scp096Charging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp096Charged : Event
{
    public Player Player { get; internal init; } = null!;
    internal Scp096Charged() { }
    public const int Index = 251;
    public override bool CanChange => false;
    internal static Scp096Charged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class Scp096PryingGate : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal Scp096PryingGate() { }
    public const int Index = 252;
    public override bool CanChange => true;
    internal static Scp096PryingGate Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp096PriedGate : Event
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal Scp096PriedGate() { }
    public const int Index = 253;
    public override bool CanChange => false;
    internal static Scp096PriedGate Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
    }
}

public sealed partial class Scp096TryingNotToCry : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal Scp096TryingNotToCry() { }
    public const int Index = 254;
    public override bool CanChange => true;
    internal static Scp096TryingNotToCry Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp096TriedNotToCry : Event
{
    public Player Player { get; internal init; } = null!;
    internal Scp096TriedNotToCry() { }
    public const int Index = 255;
    public override bool CanChange => false;
    internal static Scp096TriedNotToCry Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class Scp096StartedCrying : Event
{
    public Player Player { get; internal init; } = null!;
    internal Scp096StartedCrying() { }
    public const int Index = 256;
    public override bool CanChange => false;
    internal static Scp096StartedCrying Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

public sealed partial class Scp096Attacking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp096Attacking() { }
    public const int Index = 257;
    public override bool CanChange => true;
    internal static Scp096Attacking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp096Attacked : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp096Attacked() { }
    public const int Index = 258;
    public override bool CanChange => false;
    internal static Scp096Attacked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp106Attacking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp106Attacking() { }
    public const int Index = 259;
    public override bool CanChange => true;
    internal static Scp106Attacking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp106Attacked : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp106Attacked() { }
    public const int Index = 260;
    public override bool CanChange => false;
    internal static Scp106Attacked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp106Teleporting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp106Teleporting() { }
    public const int Index = 261;
    public override bool CanChange => true;
    internal static Scp106Teleporting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp106Teleported : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp106Teleported() { }
    public const int Index = 262;
    public override bool CanChange => false;
    internal static Scp106Teleported Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp106ChangingStalk : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Active { get; internal init; }
    internal Scp106ChangingStalk() { }
    public const int Index = 263;
    public override bool CanChange => true;
    internal static Scp106ChangingStalk Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Active = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Active);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp106ChangedStalk : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Active { get; internal init; }
    internal Scp106ChangedStalk() { }
    public const int Index = 264;
    public override bool CanChange => false;
    internal static Scp106ChangedStalk Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Active = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Active);
    }
}

/// <summary>Change <c>Position</c>.</summary>
public sealed partial class Scp106UsingAtlas : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Vector3 Position { get; set; }
    internal Scp106UsingAtlas() { }
    public const int Index = 265;
    public override bool CanChange => true;
    internal static Scp106UsingAtlas Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Position = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Vector3(Position);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp106UsedAtlas : Event
{
    public Player Player { get; internal init; } = null!;
    public Vector3 From { get; internal init; }
    internal Scp106UsedAtlas() { }
    public const int Index = 266;
    public override bool CanChange => false;
    internal static Scp106UsedAtlas Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        From = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Vector3(From);
    }
}

/// <summary>Comes again every frame while they look, if it is cancelled.</summary>
public sealed partial class Scp173AddingObserver : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp173AddingObserver() { }
    public const int Index = 267;
    public override bool CanChange => true;
    internal static Scp173AddingObserver Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp173AddedObserver : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp173AddedObserver() { }
    public const int Index = 268;
    public override bool CanChange => false;
    internal static Scp173AddedObserver Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp173RemovedObserver : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp173RemovedObserver() { }
    public const int Index = 269;
    public override bool CanChange => false;
    internal static Scp173RemovedObserver Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp173ChangingSpeed : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Active { get; internal init; }
    internal Scp173ChangingSpeed() { }
    public const int Index = 270;
    public override bool CanChange => true;
    internal static Scp173ChangingSpeed Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Active = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Active);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp173ChangedSpeed : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Active { get; internal init; }
    internal Scp173ChangedSpeed() { }
    public const int Index = 271;
    public override bool CanChange => false;
    internal static Scp173ChangedSpeed Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Active = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Active);
    }
}

public sealed partial class Scp173PlacingTantrum : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal Scp173PlacingTantrum() { }
    public const int Index = 272;
    public override bool CanChange => true;
    internal static Scp173PlacingTantrum Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp173PlacedTantrum : Event
{
    public Player Player { get; internal init; } = null!;
    public Hazard Hazard { get; internal init; } = null!;
    internal Scp173PlacedTantrum() { }
    public const int Index = 273;
    public override bool CanChange => false;
    internal static Scp173PlacedTantrum Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Hazard = new Hazard(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Hazard.Id);
    }
}

/// <summary>Change <c>Position</c>.</summary>
public sealed partial class Scp173Teleporting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Vector3 Position { get; set; }
    internal Scp173Teleporting() { }
    public const int Index = 274;
    public override bool CanChange => true;
    internal static Scp173Teleporting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Position = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Vector3(Position);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp173Teleported : Event
{
    public Player Player { get; internal init; } = null!;
    public Vector3 Position { get; internal init; }
    internal Scp173Teleported() { }
    public const int Index = 275;
    public override bool CanChange => false;
    internal static Scp173Teleported Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Position = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Vector3(Position);
    }
}

public sealed partial class Scp173Snapping : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp173Snapping() { }
    public const int Index = 276;
    public override bool CanChange => true;
    internal static Scp173Snapping Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp173Snapped : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp173Snapped() { }
    public const int Index = 277;
    public override bool CanChange => false;
    internal static Scp173Snapped Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp939Attacking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public float Amount { get; internal init; }
    internal Scp939Attacking() { }
    public const int Index = 278;
    public override bool CanChange => true;
    internal static Scp939Attacking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Amount = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Float(Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp939Attacked : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public float Amount { get; internal init; }
    internal Scp939Attacked() { }
    public const int Index = 279;
    public override bool CanChange => false;
    internal static Scp939Attacked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Amount = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Float(Amount);
    }
}

public sealed partial class Scp939Lunging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal Scp939Lunging() { }
    public const int Index = 280;
    public override bool CanChange => true;
    internal static Scp939Lunging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp939Lunged : Event
{
    public Player Player { get; internal init; } = null!;
    public LungeState State { get; internal init; }
    internal Scp939Lunged() { }
    public const int Index = 281;
    public override bool CanChange => false;
    internal static Scp939Lunged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        State = (LungeState)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)State);
    }
}

public sealed partial class Scp939Focused : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Focused { get; internal init; }
    internal Scp939Focused() { }
    public const int Index = 282;
    public override bool CanChange => false;
    internal static Scp939Focused Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Focused = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Focused);
    }
}

public sealed partial class Scp939PlacingCloud : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal Scp939PlacingCloud() { }
    public const int Index = 283;
    public override bool CanChange => true;
    internal static Scp939PlacingCloud Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp939PlacedCloud : Event
{
    public Player Player { get; internal init; } = null!;
    public Hazard Hazard { get; internal init; } = null!;
    internal Scp939PlacedCloud() { }
    public const int Index = 284;
    public override bool CanChange => false;
    internal static Scp939PlacedCloud Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Hazard = new Hazard(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Hazard.Id);
    }
}

public sealed partial class Scp3114Disguising : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    internal Scp3114Disguising() { }
    public const int Index = 285;
    public override bool CanChange => true;
    internal static Scp3114Disguising Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp3114Disguised : Event
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    internal Scp3114Disguised() { }
    public const int Index = 286;
    public override bool CanChange => false;
    internal static Scp3114Disguised Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
    }
}

/// <summary><c>Forced</c> when the disguise ran out. It then comes again every frame if it is cancelled.</summary>
public sealed partial class Scp3114Revealing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Forced { get; internal init; }
    internal Scp3114Revealing() { }
    public const int Index = 287;
    public override bool CanChange => true;
    internal static Scp3114Revealing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Forced = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Forced);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp3114Revealed : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Forced { get; internal init; }
    internal Scp3114Revealed() { }
    public const int Index = 288;
    public override bool CanChange => false;
    internal static Scp3114Revealed Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Forced = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Forced);
    }
}

public sealed partial class Scp3114Strangling : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp3114Strangling() { }
    public const int Index = 289;
    public override bool CanChange => true;
    internal static Scp3114Strangling Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp3114Strangled : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp3114Strangled() { }
    public const int Index = 290;
    public override bool CanChange => false;
    internal static Scp3114Strangled Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp3114Released : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal Scp3114Released() { }
    public const int Index = 291;
    public override bool CanChange => false;
    internal static Scp3114Released Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
    }
}

public sealed partial class Scp3114Danced : Event
{
    public Player Player { get; internal init; } = null!;
    public int Dance { get; internal init; }
    internal Scp3114Danced() { }
    public const int Index = 292;
    public override bool CanChange => false;
    internal static Scp3114Danced Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Dance = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Dance, 0, 0xff));
    }
}

/// <summary>Change <c>Amount</c>.</summary>
public sealed partial class Scp127GainingExperience : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public float Amount { get; set; }
    internal Scp127GainingExperience() { }
    public const int Index = 293;
    public override bool CanChange => true;
    internal static Scp127GainingExperience Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Amount = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Float(Amount);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp127GainedExperience : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public float Amount { get; internal init; }
    internal Scp127GainedExperience() { }
    public const int Index = 294;
    public override bool CanChange => false;
    internal static Scp127GainedExperience Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Amount = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Float(Amount);
    }
}

/// <summary><c>Tier</c> counts from 1. Comes again with the next experience if it is cancelled.</summary>
public sealed partial class Scp127LevelingUp : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Tier { get; internal init; }
    internal Scp127LevelingUp() { }
    public const int Index = 295;
    public override bool CanChange => true;
    internal static Scp127LevelingUp Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Tier = (int)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)Tier);
        w.Bool(Allowed);
    }
}

public sealed partial class Scp127LeveledUp : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Tier { get; internal init; }
    internal Scp127LeveledUp() { }
    public const int Index = 296;
    public override bool CanChange => false;
    internal static Scp127LeveledUp Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Tier = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)Tier);
    }
}
