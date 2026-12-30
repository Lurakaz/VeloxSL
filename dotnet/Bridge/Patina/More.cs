// Written by `cargo run -p sl-csharp`. Do not change it by hand.
#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Patina;

/// <summary>The round has started, and nobody has a role yet.</summary>
public sealed partial class RoundBegan : Event
{
    internal RoundBegan() { }
    public const int Index = 512;
    public override bool CanChange => true;
    internal static RoundBegan Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

/// <summary>A weapon was fired, with the barrels that had a round, or the state of a disruptor.</summary>
public sealed partial class ShotsFired : Event
{
    public Item Item { get; internal init; } = null!;
    public byte[] Barrels { get; internal init; } = [];
    public int State { get; internal init; }
    internal ShotsFired() { }
    public const int Index = 513;
    public override bool CanChange => false;
    internal static ShotsFired Read(ref Reader r) => new()
    {
        Item = new Item(r.UInt()),
        Barrels = r.Bytes(),
        State = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Item.Id);
        w.Bytes(Barrels);
        w.Byte((byte)Math.Clamp(State, 0, 0xff));
    }
}

/// <summary>A packet of a voice before anybody gets it. Change <c>Channel</c> and <c>Data</c>.</summary>
public sealed partial class VoiceSending : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Channel { get; set; }
    public byte[] Data { get; set; } = [];
    internal VoiceSending() { }
    public const int Index = 514;
    public override bool CanChange => true;
    internal static VoiceSending Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Channel = (int)r.Byte(),
        Data = r.Bytes(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Channel, 0, 0xff));
        w.Bytes(Data);
        w.Bool(Allowed);
    }
}

/// <summary>Who is about to get it, and in which channel. 0 is none. <c>Own</c> is for those who get something else.</summary>
public sealed partial class VoiceReceiving : Event
{
    public Player Player { get; internal init; } = null!;
    public int Channel { get; internal init; }
    public byte[] Data { get; internal init; } = [];
    public List<(Player, int)> Listeners { get; internal init; } = [];
    public List<(Player, Player, int, byte[])> Own { get; internal init; } = [];
    internal VoiceReceiving() { }
    public const int Index = 515;
    public override bool CanChange => true;
    internal static VoiceReceiving Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Channel = (int)r.Byte(),
        Data = r.Bytes(),
        Listeners = r.List(static (ref Reader r) => (new Player(r.UInt()), (int)r.Byte())),
        Own = r.List(static (ref Reader r) => (new Player(r.UInt()), new Player(r.UInt()), (int)r.Byte(), r.Bytes())),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Channel, 0, 0xff));
        w.Bytes(Data);
        w.UInt((uint)Listeners.Count); foreach (var v0 in Listeners) { w.UInt(v0.Item1.Id); w.Byte((byte)Math.Clamp(v0.Item2, 0, 0xff)); }
        w.UInt((uint)Own.Count); foreach (var v0 in Own) { w.UInt(v0.Item1.Id); w.UInt(v0.Item2.Id); w.Byte((byte)Math.Clamp(v0.Item3, 0, 0xff)); w.Bytes(v0.Item4); }
    }
}

/// <summary>Change <c>Drain</c>.</summary>
public sealed partial class RadioDraining : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public float Drain { get; set; }
    internal RadioDraining() { }
    public const int Index = 516;
    public override bool CanChange => true;
    internal static RadioDraining Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Drain = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Float(Drain);
        w.Bool(Allowed);
    }
}

public sealed partial class RadioDrained : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public float Drain { get; internal init; }
    internal RadioDrained() { }
    public const int Index = 517;
    public override bool CanChange => false;
    internal static RadioDrained Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Drain = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Float(Drain);
    }
}

public sealed partial class TeslaIdling : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Tesla Tesla { get; internal init; } = null!;
    internal TeslaIdling() { }
    public const int Index = 518;
    public override bool CanChange => true;
    internal static TeslaIdling Read(ref Reader r) => new()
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

public sealed partial class TeslaIdled : Event
{
    public Player Player { get; internal init; } = null!;
    public Tesla Tesla { get; internal init; } = null!;
    internal TeslaIdled() { }
    public const int Index = 519;
    public override bool CanChange => false;
    internal static TeslaIdled Read(ref Reader r) => new()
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

/// <summary>Change <c>Position</c> and <c>Start</c>.</summary>
public sealed partial class BloodPlacing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player? Attacker { get; internal init; }
    public Vector3 Position { get; set; }
    public Vector3 Start { get; set; }
    internal BloodPlacing() { }
    public const int Index = 520;
    public override bool CanChange => true;
    internal static BloodPlacing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Attacker = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
        Start = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Attacker is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
        w.Vector3(Start);
        w.Bool(Allowed);
    }
}

public sealed partial class BloodPlaced : Event
{
    public Player Player { get; internal init; } = null!;
    public Player? Attacker { get; internal init; }
    public Vector3 Position { get; internal init; }
    public Vector3 Start { get; internal init; }
    internal BloodPlaced() { }
    public const int Index = 521;
    public override bool CanChange => false;
    internal static BloodPlaced Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Attacker = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
        Start = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        { if (Attacker is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
        w.Vector3(Start);
    }
}

/// <summary>Change <c>Decal</c>, <c>Position</c> and <c>Start</c>.</summary>
public sealed partial class BulletHolePlacing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Decal { get; set; }
    public Vector3 Position { get; set; }
    public Vector3 Start { get; set; }
    internal BulletHolePlacing() { }
    public const int Index = 522;
    public override bool CanChange => true;
    internal static BulletHolePlacing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Decal = (int)r.Byte(),
        Position = r.Vector3(),
        Start = r.Vector3(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Decal, 0, 0xff));
        w.Vector3(Position);
        w.Vector3(Start);
        w.Bool(Allowed);
    }
}

public sealed partial class BulletHolePlaced : Event
{
    public Player Player { get; internal init; } = null!;
    public int Decal { get; internal init; }
    public Vector3 Position { get; internal init; }
    public Vector3 Start { get; internal init; }
    internal BulletHolePlaced() { }
    public const int Index = 523;
    public override bool CanChange => false;
    internal static BulletHolePlaced Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Decal = (int)r.Byte(),
        Position = r.Vector3(),
        Start = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Decal, 0, 0xff));
        w.Vector3(Position);
        w.Vector3(Start);
    }
}

/// <summary>Comes with every frame. Change <c>Players</c>: whom the hazard goes on to do something to.</summary>
public sealed partial class HazardStaying : Event
{
    public Hazard Hazard { get; internal init; } = null!;
    public List<Player> Players { get; set; } = [];
    internal HazardStaying() { }
    public const int Index = 524;
    public override bool CanChange => true;
    internal static HazardStaying Read(ref Reader r) => new()
    {
        Hazard = new Hazard(r.UInt()),
        Players = r.List(static (ref Reader r) => new Player(r.UInt())),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Hazard.Id);
        w.UInt((uint)Players.Count); foreach (var v0 in Players) { w.UInt(v0.Id); }
    }
}

public sealed partial class ItemThrowing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Pickup Pickup { get; internal init; } = null!;
    internal ItemThrowing() { }
    public const int Index = 525;
    public override bool CanChange => true;
    internal static ItemThrowing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Pickup = new Pickup(r.UInt()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Pickup.Id);
        w.Bool(Allowed);
    }
}

public sealed partial class ItemThrown : Event
{
    public Player Player { get; internal init; } = null!;
    public Pickup Pickup { get; internal init; } = null!;
    internal ItemThrown() { }
    public const int Index = 526;
    public override bool CanChange => false;
    internal static ItemThrown Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Pickup = new Pickup(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Pickup.Id);
    }
}

/// <summary><c>Kind</c>: 0 killing an enemy, 1 escaping, 2 a generator, 3 damage to an SCP, 4 an item of an SCP. Change <c>Player</c>, <c>Faction</c>, <c>Influence</c>, <c>Time</c> and <c>Show</c>.</summary>
public sealed partial class ObjectiveCompleting : CancellableEvent
{
    public Player Player { get; set; } = null!;
    public int Kind { get; internal init; }
    public Faction Faction { get; set; }
    public float Influence { get; set; }
    public float Time { get; set; }
    public Player? Target { get; internal init; }
    public Generator? Generator { get; internal init; }
    public Item? Item { get; internal init; }
    public RoleTypeId Old { get; internal init; }
    public RoleTypeId New { get; internal init; }
    public bool Show { get; set; }
    internal ObjectiveCompleting() { }
    public const int Index = 527;
    public override bool CanChange => true;
    internal static ObjectiveCompleting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Kind = (int)r.Byte(),
        Faction = (Faction)r.UInt(),
        Influence = r.Float(),
        Time = r.Float(),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Generator = (r.Bool() ? new Generator(r.UInt()) : (Generator?)null),
        Item = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        New = (RoleTypeId)((int)r.UInt() - 1),
        Show = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Kind, 0, 0xff));
        w.UInt((uint)Faction);
        w.Float(Influence);
        w.Float(Time);
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Generator is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Item is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)((int)New + 1));
        w.Bool(Show);
        w.Bool(Allowed);
    }
}

public sealed partial class ObjectiveCompleted : Event
{
    public Player Player { get; internal init; } = null!;
    public int Kind { get; internal init; }
    public Faction Faction { get; internal init; }
    public float Influence { get; internal init; }
    public float Time { get; internal init; }
    public Player? Target { get; internal init; }
    public Generator? Generator { get; internal init; }
    public Item? Item { get; internal init; }
    public RoleTypeId Old { get; internal init; }
    public RoleTypeId New { get; internal init; }
    public bool Show { get; internal init; }
    internal ObjectiveCompleted() { }
    public const int Index = 528;
    public override bool CanChange => false;
    internal static ObjectiveCompleted Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Kind = (int)r.Byte(),
        Faction = (Faction)r.UInt(),
        Influence = r.Float(),
        Time = r.Float(),
        Target = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Generator = (r.Bool() ? new Generator(r.UInt()) : (Generator?)null),
        Item = (r.Bool() ? new Item(r.UInt()) : (Item?)null),
        Old = (RoleTypeId)((int)r.UInt() - 1),
        New = (RoleTypeId)((int)r.UInt() - 1),
        Show = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Kind, 0, 0xff));
        w.UInt((uint)Faction);
        w.Float(Influence);
        w.Float(Time);
        { if (Target is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Generator is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Item is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)((int)Old + 1));
        w.UInt((uint)((int)New + 1));
        w.Bool(Show);
    }
}

public sealed partial class CassieCleared : Event
{
    internal CassieCleared() { }
    public const int Index = 529;
    public override bool CanChange => false;
    internal static CassieCleared Read(ref Reader r) => new()
    {
    };
    internal override void Write(Writer w)
    {
    }
}

public sealed partial class GrenadeExploded : Event
{
    public Pickup Pickup { get; internal init; } = null!;
    public Player? Player { get; internal init; }
    public Vector3 Position { get; internal init; }
    internal GrenadeExploded() { }
    public const int Index = 530;
    public override bool CanChange => false;
    internal static GrenadeExploded Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Position = r.Vector3(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Vector3(Position);
    }
}

/// <summary>Change <c>Open</c>.</summary>
public sealed partial class BlastDoorChanging : CancellableEvent
{
    public int Object { get; internal init; }
    public bool Open { get; set; }
    internal BlastDoorChanging() { }
    public const int Index = 531;
    public override bool CanChange => true;
    internal static BlastDoorChanging Read(ref Reader r) => new()
    {
        Object = (int)r.UInt(),
        Open = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Object);
        w.Bool(Open);
        w.Bool(Allowed);
    }
}

public sealed partial class BlastDoorChanged : Event
{
    public int Object { get; internal init; }
    public bool Open { get; internal init; }
    internal BlastDoorChanged() { }
    public const int Index = 532;
    public override bool CanChange => false;
    internal static BlastDoorChanged Read(ref Reader r) => new()
    {
        Object = (int)r.UInt(),
        Open = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Object);
        w.Bool(Open);
    }
}

public sealed partial class CheckpointChanged : Event
{
    public Door Door { get; internal init; } = null!;
    public int Sequence { get; internal init; }
    internal CheckpointChanged() { }
    public const int Index = 533;
    public override bool CanChange => false;
    internal static CheckpointChanged Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Sequence = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.Byte((byte)Math.Clamp(Sequence, 0, 0xff));
    }
}

/// <summary>Change <c>Sound</c>.</summary>
public sealed partial class PeanutSounding : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Sound { get; set; }
    internal PeanutSounding() { }
    public const int Index = 534;
    public override bool CanChange => true;
    internal static PeanutSounding Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Sound = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Sound, 0, 0xff));
        w.Bool(Allowed);
    }
}

public sealed partial class PeanutSounded : Event
{
    public Player Player { get; internal init; } = null!;
    public int Sound { get; internal init; }
    internal PeanutSounded() { }
    public const int Index = 535;
    public override bool CanChange => false;
    internal static PeanutSounded Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Sound = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Sound, 0, 0xff));
    }
}

public sealed partial class ShootingTargetUsing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    internal ShootingTargetUsing() { }
    public const int Index = 536;
    public override bool CanChange => true;
    internal static ShootingTargetUsing Read(ref Reader r) => new()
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

public sealed partial class ShootingTargetUsed : Event
{
    public Player Player { get; internal init; } = null!;
    public Toy Toy { get; internal init; } = null!;
    internal ShootingTargetUsed() { }
    public const int Index = 537;
    public override bool CanChange => false;
    internal static ShootingTargetUsed Read(ref Reader r) => new()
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

public sealed partial class MilestoneReaching : CancellableEvent
{
    public Faction Faction { get; internal init; }
    public int Threshold { get; internal init; }
    public int Number { get; internal init; }
    internal MilestoneReaching() { }
    public const int Index = 538;
    public override bool CanChange => true;
    internal static MilestoneReaching Read(ref Reader r) => new()
    {
        Faction = (Faction)r.UInt(),
        Threshold = r.Int(),
        Number = r.Int(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Faction);
        w.Int(Threshold);
        w.Int(Number);
        w.Bool(Allowed);
    }
}

public sealed partial class MilestoneReached : Event
{
    public Faction Faction { get; internal init; }
    public int Threshold { get; internal init; }
    public int Number { get; internal init; }
    internal MilestoneReached() { }
    public const int Index = 539;
    public override bool CanChange => false;
    internal static MilestoneReached Read(ref Reader r) => new()
    {
        Faction = (Faction)r.UInt(),
        Threshold = r.Int(),
        Number = r.Int(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Faction);
        w.Int(Threshold);
        w.Int(Number);
    }
}

public sealed partial class DoorAttacking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    public int Hand { get; internal init; }
    internal DoorAttacking() { }
    public const int Index = 540;
    public override bool CanChange => true;
    internal static DoorAttacking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        Hand = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Byte((byte)Math.Clamp(Hand, 0, 0xff));
        w.Bool(Allowed);
    }
}

public sealed partial class DoorAttacked : Event
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    public int Hand { get; internal init; }
    internal DoorAttacked() { }
    public const int Index = 541;
    public override bool CanChange => false;
    internal static DoorAttacked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        Hand = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Byte((byte)Math.Clamp(Hand, 0, 0xff));
    }
}

public sealed partial class WindowAttacking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Window Window { get; internal init; } = null!;
    public int Hand { get; internal init; }
    internal WindowAttacking() { }
    public const int Index = 542;
    public override bool CanChange => true;
    internal static WindowAttacking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Window = new Window(r.UInt()),
        Hand = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Window.Id);
        w.Byte((byte)Math.Clamp(Hand, 0, 0xff));
        w.Bool(Allowed);
    }
}

public sealed partial class WindowAttacked : Event
{
    public Player Player { get; internal init; } = null!;
    public Window Window { get; internal init; } = null!;
    public int Hand { get; internal init; }
    internal WindowAttacked() { }
    public const int Index = 543;
    public override bool CanChange => false;
    internal static WindowAttacked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Window = new Window(r.UInt()),
        Hand = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Window.Id);
        w.Byte((byte)Math.Clamp(Hand, 0, 0xff));
    }
}

/// <summary>Who sees whom: a pair for every place in the lists. What plugins say about it counts from the next frame on.</summary>
public sealed partial class Seeing : Event
{
    public List<Player> Viewers { get; internal init; } = [];
    public List<Player> Targets { get; internal init; } = [];
    public List<bool> Visible { get; internal init; } = [];
    internal Seeing() { }
    public const int Index = 544;
    public override bool CanChange => true;
    internal static Seeing Read(ref Reader r) => new()
    {
        Viewers = r.List(static (ref Reader r) => new Player(r.UInt())),
        Targets = r.List(static (ref Reader r) => new Player(r.UInt())),
        Visible = r.List(static (ref Reader r) => r.Bool()),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Viewers.Count); foreach (var v0 in Viewers) { w.UInt(v0.Id); }
        w.UInt((uint)Targets.Count); foreach (var v0 in Targets) { w.UInt(v0.Id); }
        w.UInt((uint)Visible.Count); foreach (var v0 in Visible) { w.Bool(v0); }
    }
}

/// <summary>The list of players in the Remote Admin panel of <c>Player</c>. Change <c>Text</c>.</summary>
public sealed partial class AdminListing : Event
{
    public Player Player { get; internal init; } = null!;
    public string Text { get; set; } = "";
    internal AdminListing() { }
    public const int Index = 545;
    public override bool CanChange => true;
    internal static AdminListing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Text = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Text(Text);
    }
}

/// <summary>One line of it. Change <c>Prefix</c>, <c>Overwatch</c>, <c>Muted</c>, <c>Body</c> and <c>After</c>.</summary>
public sealed partial class AdminListLine : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    public string Prefix { get; set; } = "";
    public bool Overwatch { get; set; }
    public bool Muted { get; set; }
    public string Body { get; set; } = "";
    public string After { get; set; } = "";
    internal AdminListLine() { }
    public const int Index = 546;
    public override bool CanChange => true;
    internal static AdminListLine Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Target = new Player(r.UInt()),
        Prefix = r.Text(),
        Overwatch = r.Bool(),
        Muted = r.Bool(),
        Body = r.Text(),
        After = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Target.Id);
        w.Text(Prefix);
        w.Bool(Overwatch);
        w.Bool(Muted);
        w.Text(Body);
        w.Text(After);
        w.Bool(Allowed);
    }
}

/// <summary>Somebody wants to read about players. Change <c>Sensitive</c>: whether that is more than everybody may see, <c>Permitted</c>: whether he may see that, <c>UserIds</c>: whether he may see those, or <c>Text</c>, which comes before everything else.</summary>
public sealed partial class AdminInfoAsking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public List<Player> Targets { get; internal init; } = [];
    public bool Sensitive { get; set; }
    public bool Permitted { get; set; }
    public bool UserIds { get; set; }
    public string Text { get; set; } = "";
    internal AdminInfoAsking() { }
    public const int Index = 547;
    public override bool CanChange => true;
    internal static AdminInfoAsking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Targets = r.List(static (ref Reader r) => new Player(r.UInt())),
        Sensitive = r.Bool(),
        Permitted = r.Bool(),
        UserIds = r.Bool(),
        Text = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Targets.Count); foreach (var v0 in Targets) { w.UInt(v0.Id); }
        w.Bool(Sensitive);
        w.Bool(Permitted);
        w.Bool(UserIds);
        w.Text(Text);
        w.Bool(Allowed);
    }
}

/// <summary>The page about players, or about something else plugins put into the list. Change <c>Text</c>, or what its links copy: <c>Id</c>, <c>Ip</c> and <c>User</c>.</summary>
public sealed partial class AdminInfoAsked : Event
{
    public Player Player { get; internal init; } = null!;
    public List<Player> Targets { get; internal init; } = [];
    public string Selection { get; internal init; } = "";
    public bool Sensitive { get; internal init; }
    public bool UserIds { get; internal init; }
    public string Text { get; set; } = "";
    public string Id { get; set; } = "";
    public string Ip { get; set; } = "";
    public string User { get; set; } = "";
    internal AdminInfoAsked() { }
    public const int Index = 548;
    public override bool CanChange => true;
    internal static AdminInfoAsked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Targets = r.List(static (ref Reader r) => new Player(r.UInt())),
        Selection = r.Text(),
        Sensitive = r.Bool(),
        UserIds = r.Bool(),
        Text = r.Text(),
        Id = r.Text(),
        Ip = r.Text(),
        User = r.Text(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)Targets.Count); foreach (var v0 in Targets) { w.UInt(v0.Id); }
        w.Text(Selection);
        w.Bool(Sensitive);
        w.Bool(UserIds);
        w.Text(Text);
        w.Text(Id);
        w.Text(Ip);
        w.Text(User);
    }
}

/// <summary>The use of an item is over. Change <c>Again</c>: whether it starts to count anew every frame if this is not allowed.</summary>
public sealed partial class ItemEffectsApplying : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Again { get; set; }
    internal ItemEffectsApplying() { }
    public const int Index = 549;
    public override bool CanChange => true;
    internal static ItemEffectsApplying Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Again = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Again);
        w.Bool(Allowed);
    }
}

public sealed partial class RevolverSpinning : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal RevolverSpinning() { }
    public const int Index = 550;
    public override bool CanChange => true;
    internal static RevolverSpinning Read(ref Reader r) => new()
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

public sealed partial class RevolverSpun : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    internal RevolverSpun() { }
    public const int Index = 551;
    public override bool CanChange => false;
    internal static RevolverSpun Read(ref Reader r) => new()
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

public sealed partial class DisruptorModeChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public bool Single { get; internal init; }
    internal DisruptorModeChanged() { }
    public const int Index = 552;
    public override bool CanChange => false;
    internal static DisruptorModeChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Single = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Bool(Single);
    }
}

/// <summary>The attachments a player wants a kind of firearm to have. Change <c>Code</c>.</summary>
public sealed partial class AttachmentsWanting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public int Old { get; internal init; }
    public int Code { get; set; }
    internal AttachmentsWanting() { }
    public const int Index = 553;
    public override bool CanChange => true;
    internal static AttachmentsWanting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Old = (int)r.UInt(),
        Code = (int)r.UInt(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Kind + 1));
        w.UInt((uint)Old);
        w.UInt((uint)Code);
        w.Bool(Allowed);
    }
}

public sealed partial class AttachmentsWanted : Event
{
    public Player Player { get; internal init; } = null!;
    public ItemType Kind { get; internal init; }
    public int Old { get; internal init; }
    public int Code { get; internal init; }
    internal AttachmentsWanted() { }
    public const int Index = 554;
    public override bool CanChange => false;
    internal static AttachmentsWanted Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Kind = (ItemType)((int)r.UInt() - 1),
        Old = (int)r.UInt(),
        Code = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt((uint)((int)Kind + 1));
        w.UInt((uint)Old);
        w.UInt((uint)Code);
    }
}

/// <summary>What a client does with a Jailbird or SCP-1509, by the numbers of the game. Change <c>Message</c>, <c>Attack</c> and <c>Inspect</c>.</summary>
public sealed partial class BladeUsing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Message { get; set; }
    public bool Attack { get; set; }
    public bool Inspect { get; set; }
    internal BladeUsing() { }
    public const int Index = 555;
    public override bool CanChange => true;
    internal static BladeUsing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Message = (int)r.Byte(),
        Attack = r.Bool(),
        Inspect = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Byte((byte)Math.Clamp(Message, 0, 0xff));
        w.Bool(Attack);
        w.Bool(Inspect);
        w.Bool(Allowed);
    }
}

public sealed partial class BladeUsed : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Message { get; internal init; }
    internal BladeUsed() { }
    public const int Index = 556;
    public override bool CanChange => false;
    internal static BladeUsed Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Message = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Byte((byte)Math.Clamp(Message, 0, 0xff));
    }
}

/// <summary>SCP-1509 brings somebody back. Change <c>Revived</c> and <c>Role</c>.</summary>
public sealed partial class Resurrecting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public Player Victim { get; internal init; } = null!;
    public Player? Revived { get; set; }
    public RoleTypeId Role { get; set; }
    internal Resurrecting() { }
    public const int Index = 557;
    public override bool CanChange => true;
    internal static Resurrecting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Victim = new Player(r.UInt()),
        Revived = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Role = (RoleTypeId)((int)r.UInt() - 1),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt(Victim.Id);
        { if (Revived is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.UInt((uint)((int)Role + 1));
        w.Bool(Allowed);
    }
}

public sealed partial class Resurrected : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public Player Victim { get; internal init; } = null!;
    public Player Revived { get; internal init; } = null!;
    public RoleTypeId Role { get; internal init; }
    internal Resurrected() { }
    public const int Index = 558;
    public override bool CanChange => false;
    internal static Resurrected Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Victim = new Player(r.UInt()),
        Revived = new Player(r.UInt()),
        Role = (RoleTypeId)((int)r.UInt() - 1),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt(Victim.Id);
        w.UInt(Revived.Id);
        w.UInt((uint)((int)Role + 1));
    }
}

/// <summary>A thrown keycard hit the button of a door. Change <c>CanOpen</c>.</summary>
public sealed partial class ThrownCardUsing : CancellableEvent
{
    public Pickup Pickup { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    public bool CanOpen { get; set; }
    internal ThrownCardUsing() { }
    public const int Index = 559;
    public override bool CanChange => true;
    internal static ThrownCardUsing Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Door = new Door(r.UInt()),
        CanOpen = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt(Door.Id);
        w.Bool(CanOpen);
        w.Bool(Allowed);
    }
}

public sealed partial class ThrownCardUsed : Event
{
    public Pickup Pickup { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    internal ThrownCardUsed() { }
    public const int Index = 560;
    public override bool CanChange => false;
    internal static ThrownCardUsed Read(ref Reader r) => new()
    {
        Pickup = new Pickup(r.UInt()),
        Door = new Door(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Pickup.Id);
        w.UInt(Door.Id);
    }
}

/// <summary>SCP-127 says something, by the numbers of the game. Change <c>Line</c> and <c>Priority</c>.</summary>
public sealed partial class GunTalking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Line { get; set; }
    public int Priority { get; set; }
    internal GunTalking() { }
    public const int Index = 561;
    public override bool CanChange => true;
    internal static GunTalking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Line = (int)r.Byte(),
        Priority = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Byte((byte)Math.Clamp(Line, 0, 0xff));
        w.Byte((byte)Math.Clamp(Priority, 0, 0xff));
        w.Bool(Allowed);
    }
}

public sealed partial class GunTalked : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public int Line { get; internal init; }
    public int Priority { get; internal init; }
    internal GunTalked() { }
    public const int Index = 562;
    public override bool CanChange => false;
    internal static GunTalked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Line = (int)r.Byte(),
        Priority = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.Byte((byte)Math.Clamp(Line, 0, 0xff));
        w.Byte((byte)Math.Clamp(Priority, 0, 0xff));
    }
}

/// <summary>Somebody does not see SCP-173 anymore.</summary>
public sealed partial class ObserverRemoving : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal ObserverRemoving() { }
    public const int Index = 563;
    public override bool CanChange => true;
    internal static ObserverRemoving Read(ref Reader r) => new()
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

/// <summary>The rage of SCP-096: 0 docile, 1 distressed, 2 enraged, 3 calming.</summary>
public sealed partial class RageChanging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int State { get; internal init; }
    internal RageChanging() { }
    public const int Index = 564;
    public override bool CanChange => true;
    internal static RageChanging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        State = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(State, 0, 0xff));
        w.Bool(Allowed);
    }
}

/// <summary>SCP-096 stops trying not to cry.</summary>
public sealed partial class CryingStarting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    internal CryingStarting() { }
    public const int Index = 565;
    public override bool CanChange => true;
    internal static CryingStarting Read(ref Reader r) => new()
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

/// <summary>A zombie wants to eat a corpse. Change <c>Error</c>, by the numbers of the game. 0 is none.</summary>
public sealed partial class CorpseTrying : Event
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    public int Error { get; set; }
    internal CorpseTrying() { }
    public const int Index = 566;
    public override bool CanChange => true;
    internal static CorpseTrying Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Error = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        w.Byte((byte)Math.Clamp(Error, 0, 0xff));
    }
}

public sealed partial class CorpseEating : Event
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    internal CorpseEating() { }
    public const int Index = 567;
    public override bool CanChange => false;
    internal static CorpseEating Read(ref Reader r) => new()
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

/// <summary>Change <c>Dance</c>.</summary>
public sealed partial class DanceStarting : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Dance { get; set; }
    internal DanceStarting() { }
    public const int Index = 568;
    public override bool CanChange => true;
    internal static DanceStarting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Dance = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Dance, 0, 0xff));
        w.Bool(Allowed);
    }
}

/// <summary>SCP-3114 lets go of somebody.</summary>
public sealed partial class StrangleEnding : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal StrangleEnding() { }
    public const int Index = 569;
    public override bool CanChange => true;
    internal static StrangleEnding Read(ref Reader r) => new()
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

public sealed partial class LockdownEnding : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Room Room { get; internal init; } = null!;
    internal LockdownEnding() { }
    public const int Index = 570;
    public override bool CanChange => true;
    internal static LockdownEnding Read(ref Reader r) => new()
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

/// <summary>Somebody who is banned already is banned again. Change <c>Ban</c>.</summary>
public sealed partial class BanReplacing : CancellableEvent
{
    public Ban Ban { get; set; } = null!;
    public Ban Old { get; internal init; } = null!;
    internal BanReplacing() { }
    public const int Index = 571;
    public override bool CanChange => true;
    internal static BanReplacing Read(ref Reader r) => new()
    {
        Ban = Ban.Read(ref r),
        Old = Ban.Read(ref r),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        Ban.Write(w);
        Old.Write(w);
        w.Bool(Allowed);
    }
}

public sealed partial class BanReplaced : Event
{
    public Ban Ban { get; internal init; } = null!;
    public Ban Old { get; internal init; } = null!;
    internal BanReplaced() { }
    public const int Index = 572;
    public override bool CanChange => false;
    internal static BanReplaced Read(ref Reader r) => new()
    {
        Ban = Ban.Read(ref r),
        Old = Ban.Read(ref r),
    };
    internal override void Write(Writer w)
    {
        Ban.Write(w);
        Old.Write(w);
    }
}

/// <summary>CASSIE will say that an SCP is gone. Change <c>Text</c> or <c>Parts</c>, the kinds and words of the subtitles.</summary>
public sealed partial class TerminationQueuing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public string Text { get; set; } = "";
    public List<(int, List<string?>)> Parts { get; set; } = [];
    public Damage Damage { get; internal init; } = null!;
    internal TerminationQueuing() { }
    public const int Index = 573;
    public override bool CanChange => true;
    internal static TerminationQueuing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Text = r.Text(),
        Parts = r.List(static (ref Reader r) => ((int)r.Byte(), r.List(static (ref Reader r) => (r.Bool() ? r.Text() : (string?)null)))),
        Damage = Damage.Read(ref r),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Text(Text);
        w.UInt((uint)Parts.Count); foreach (var v0 in Parts) { w.Byte((byte)Math.Clamp(v0.Item1, 0, 0xff)); w.UInt((uint)v0.Item2.Count); foreach (var v2 in v0.Item2) { { if (v2 is { } v3) { w.Bool(true); w.Text(v3); } else { w.Bool(false); } } } }
        Damage.Write(w);
        w.Bool(Allowed);
    }
}

public sealed partial class TerminationQueued : Event
{
    public Player Player { get; internal init; } = null!;
    public string Text { get; internal init; } = "";
    public List<(int, List<string?>)> Parts { get; internal init; } = [];
    public Damage Damage { get; internal init; } = null!;
    internal TerminationQueued() { }
    public const int Index = 574;
    public override bool CanChange => false;
    internal static TerminationQueued Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Text = r.Text(),
        Parts = r.List(static (ref Reader r) => ((int)r.Byte(), r.List(static (ref Reader r) => (r.Bool() ? r.Text() : (string?)null)))),
        Damage = Damage.Read(ref r),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Text(Text);
        w.UInt((uint)Parts.Count); foreach (var v0 in Parts) { w.Byte((byte)Math.Clamp(v0.Item1, 0, 0xff)); w.UInt((uint)v0.Item2.Count); foreach (var v2 in v0.Item2) { { if (v2 is { } v3) { w.Bool(true); w.Text(v3); } else { w.Bool(false); } } } }
        Damage.Write(w);
    }
}

/// <summary>Somebody leaves the reach of a hazard, which keeps them if this is not allowed.</summary>
public sealed partial class HazardLeaving : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Hazard Hazard { get; internal init; } = null!;
    internal HazardLeaving() { }
    public const int Index = 575;
    public override bool CanChange => true;
    internal static HazardLeaving Read(ref Reader r) => new()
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

/// <summary>Change <c>Sequence</c>.</summary>
public sealed partial class CheckpointChanging : CancellableEvent
{
    public Door Door { get; internal init; } = null!;
    public int Old { get; internal init; }
    public int Sequence { get; set; }
    internal CheckpointChanging() { }
    public const int Index = 576;
    public override bool CanChange => true;
    internal static CheckpointChanging Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Old = (int)r.Byte(),
        Sequence = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.Byte((byte)Math.Clamp(Old, 0, 0xff));
        w.Byte((byte)Math.Clamp(Sequence, 0, 0xff));
        w.Bool(Allowed);
    }
}

/// <summary>SCP-106 has more or less vigor, from 0 to 1. Change <c>Value</c>.</summary>
public sealed partial class VigorChanging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public float Old { get; internal init; }
    public float Value { get; set; }
    internal VigorChanging() { }
    public const int Index = 577;
    public override bool CanChange => true;
    internal static VigorChanging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = r.Float(),
        Value = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Old);
        w.Float(Value);
        w.Bool(Allowed);
    }
}

public sealed partial class VigorChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public float Old { get; internal init; }
    public float Value { get; internal init; }
    internal VigorChanged() { }
    public const int Index = 578;
    public override bool CanChange => false;
    internal static VigorChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = r.Float(),
        Value = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Old);
        w.Float(Value);
    }
}

public sealed partial class SinkholeChanging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Submerged { get; internal init; }
    internal SinkholeChanging() { }
    public const int Index = 579;
    public override bool CanChange => true;
    internal static SinkholeChanging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Submerged = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Submerged);
        w.Bool(Allowed);
    }
}

public sealed partial class SinkholeChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Submerged { get; internal init; }
    internal SinkholeChanged() { }
    public const int Index = 580;
    public override bool CanChange => false;
    internal static SinkholeChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Submerged = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Submerged);
    }
}

/// <summary>The game looked whether <c>Player</c> may learn that a hit counted.</summary>
public sealed partial class HitmarkerChecked : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Victim { get; internal init; } = null!;
    public Damage Damage { get; internal init; } = null!;
    public bool Result { get; internal init; }
    internal HitmarkerChecked() { }
    public const int Index = 581;
    public override bool CanChange => false;
    internal static HitmarkerChecked Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Victim = new Player(r.UInt()),
        Damage = Damage.Read(ref r),
        Result = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Victim.Id);
        Damage.Write(w);
        w.Bool(Result);
    }
}

/// <summary>Somebody, or something that lies around, is in an elevator, or is not anymore.</summary>
public sealed partial class LiftPassenger : Event
{
    public Elevator Lift { get; internal init; } = null!;
    public Player? Player { get; internal init; }
    public Pickup? Pickup { get; internal init; }
    public bool Inside { get; internal init; }
    internal LiftPassenger() { }
    public const int Index = 582;
    public override bool CanChange => false;
    internal static LiftPassenger Read(ref Reader r) => new()
    {
        Lift = new Elevator(r.UInt()),
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Pickup = (r.Bool() ? new Pickup(r.UInt()) : (Pickup?)null),
        Inside = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Lift.Id);
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Pickup is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Inside);
    }
}

public sealed partial class ToyPassenger : Event
{
    public Toy Toy { get; internal init; } = null!;
    public Player? Player { get; internal init; }
    public Pickup? Pickup { get; internal init; }
    public bool Inside { get; internal init; }
    internal ToyPassenger() { }
    public const int Index = 583;
    public override bool CanChange => false;
    internal static ToyPassenger Read(ref Reader r) => new()
    {
        Toy = new Toy(r.UInt()),
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
        Pickup = (r.Bool() ? new Pickup(r.UInt()) : (Pickup?)null),
        Inside = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Toy.Id);
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        { if (Pickup is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
        w.Bool(Inside);
    }
}

/// <summary>Remote Admin wants the list of players. Change <c>Descending</c>, <c>Sorting</c>, <c>Local</c> or <c>Global</c>, which show hidden badges, or <c>Text</c>, with which the list begins.</summary>
public sealed partial class AdminListAsking : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public bool Descending { get; set; }
    public int Sorting { get; set; }
    public bool Local { get; set; }
    public bool Global { get; set; }
    public string Text { get; set; } = "";
    internal AdminListAsking() { }
    public const int Index = 584;
    public override bool CanChange => true;
    internal static AdminListAsking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Descending = r.Bool(),
        Sorting = (int)r.Byte(),
        Local = r.Bool(),
        Global = r.Bool(),
        Text = r.Text(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Descending);
        w.Byte((byte)Math.Clamp(Sorting, 0, 0xff));
        w.Bool(Local);
        w.Bool(Global);
        w.Text(Text);
        w.Bool(Allowed);
    }
}

/// <summary>The lunge of SCP-939, by the numbers of the game. Change <c>State</c>.</summary>
public sealed partial class LungeChanging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int State { get; set; }
    internal LungeChanging() { }
    public const int Index = 585;
    public override bool CanChange => true;
    internal static LungeChanging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        State = (int)r.Byte(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(State, 0, 0xff));
        w.Bool(Allowed);
    }
}

public sealed partial class LungeChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public int State { get; internal init; }
    internal LungeChanged() { }
    public const int Index = 586;
    public override bool CanChange => false;
    internal static LungeChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        State = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(State, 0, 0xff));
    }
}

/// <summary>SCP-939 wants to leave a cloud behind, or not anymore. Change <c>Wanted</c>.</summary>
public sealed partial class CloudWanting : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Wanted { get; set; }
    internal CloudWanting() { }
    public const int Index = 587;
    public override bool CanChange => true;
    internal static CloudWanting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Wanted = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Wanted);
    }
}

/// <summary>SCP-939 plays a sound of the facility. Change <c>Sound</c> and <c>Cooldown</c>.</summary>
public sealed partial class SoundImitating : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public int Sound { get; set; }
    public float Cooldown { get; set; }
    internal SoundImitating() { }
    public const int Index = 588;
    public override bool CanChange => true;
    internal static SoundImitating Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Sound = (int)r.Byte(),
        Cooldown = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Sound, 0, 0xff));
        w.Float(Cooldown);
        w.Bool(Allowed);
    }
}

public sealed partial class SoundImitated : Event
{
    public Player Player { get; internal init; } = null!;
    public int Sound { get; internal init; }
    internal SoundImitated() { }
    public const int Index = 589;
    public override bool CanChange => false;
    internal static SoundImitated Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Sound = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Sound, 0, 0xff));
    }
}

/// <summary>A zombie has eaten. Change <c>Heal</c>, <c>Add</c>, which makes the corpse useless for others, or <c>Again</c>, which heals even if it is.</summary>
public sealed partial class CorpseFinishing : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Ragdoll Ragdoll { get; internal init; } = null!;
    public float Heal { get; set; }
    public bool Add { get; set; }
    public bool Again { get; set; }
    internal CorpseFinishing() { }
    public const int Index = 590;
    public override bool CanChange => true;
    internal static CorpseFinishing Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Ragdoll = new Ragdoll(r.UInt()),
        Heal = r.Float(),
        Add = r.Bool(),
        Again = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Ragdoll.Id);
        w.Float(Heal);
        w.Bool(Add);
        w.Bool(Again);
        w.Bool(Allowed);
    }
}

public sealed partial class StareChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Looking { get; internal init; }
    internal StareChanged() { }
    public const int Index = 591;
    public override bool CanChange => false;
    internal static StareChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Looking = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Looking);
    }
}

/// <summary>The power of SCP-079. Change <c>Value</c>.</summary>
public sealed partial class EnergyChanging : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public float Old { get; internal init; }
    public float Value { get; set; }
    internal EnergyChanging() { }
    public const int Index = 592;
    public override bool CanChange => true;
    internal static EnergyChanging Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = r.Float(),
        Value = r.Float(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Old);
        w.Float(Value);
        w.Bool(Allowed);
    }
}

public sealed partial class EnergyChanged : Event
{
    public Player Player { get; internal init; } = null!;
    public float Old { get; internal init; }
    public float Value { get; internal init; }
    internal EnergyChanged() { }
    public const int Index = 593;
    public override bool CanChange => false;
    internal static EnergyChanged Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Old = r.Float(),
        Value = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Float(Old);
        w.Float(Value);
    }
}

public sealed partial class MapShown : Event
{
    public Player Player { get; internal init; } = null!;
    public bool Open { get; internal init; }
    internal MapShown() { }
    public const int Index = 594;
    public override bool CanChange => false;
    internal static MapShown Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Open = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Bool(Open);
    }
}

/// <summary>SCP-079 waits for the next scan, with a bit for every team and zone. Change <c>Cooldown</c>.</summary>
public sealed partial class ScanWaiting : Event
{
    public Player Player { get; internal init; } = null!;
    public int Teams { get; internal init; }
    public int Zones { get; internal init; }
    public float Cooldown { get; set; }
    internal ScanWaiting() { }
    public const int Index = 595;
    public override bool CanChange => true;
    internal static ScanWaiting Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Teams = (int)r.Byte(),
        Zones = (int)r.Byte(),
        Cooldown = r.Float(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Teams, 0, 0xff));
        w.Byte((byte)Math.Clamp(Zones, 0, 0xff));
        w.Float(Cooldown);
    }
}

/// <summary>By the place in the lists of the game.</summary>
public sealed partial class ScanTeamChosen : Event
{
    public Player Player { get; internal init; } = null!;
    public int Place { get; internal init; }
    public bool On { get; internal init; }
    internal ScanTeamChosen() { }
    public const int Index = 596;
    public override bool CanChange => false;
    internal static ScanTeamChosen Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Place = (int)r.Byte(),
        On = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Place, 0, 0xff));
        w.Bool(On);
    }
}

public sealed partial class ScanZoneChosen : Event
{
    public Player Player { get; internal init; } = null!;
    public int Place { get; internal init; }
    public bool On { get; internal init; }
    internal ScanZoneChosen() { }
    public const int Index = 597;
    public override bool CanChange => false;
    internal static ScanZoneChosen Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Place = (int)r.Byte(),
        On = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.Byte((byte)Math.Clamp(Place, 0, 0xff));
        w.Bool(On);
    }
}

/// <summary>Somebody with SCP-1344 on sees <c>Target</c>.</summary>
public sealed partial class GogglesDetected : Event
{
    public Player Player { get; internal init; } = null!;
    public Player Target { get; internal init; } = null!;
    internal GogglesDetected() { }
    public const int Index = 598;
    public override bool CanChange => false;
    internal static GogglesDetected Read(ref Reader r) => new()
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

/// <summary>CASSIE is about to remember something to say, written like clients get it. <c>Kind</c> is 0 for a text, 1 for the end of the SCPs <c>Victims</c> were with the words <c>Text</c>, 2 for a <c>Wave</c>, 3 for the end of SCP-079. Change <c>Payload</c>, <c>Priority</c>, <c>Glitch</c>, or <c>Other</c>: whether this is another one now.</summary>
public sealed partial class AnnouncementQueuing : CancellableEvent
{
    public int Id { get; internal init; }
    public int Kind { get; internal init; }
    public int Wave { get; internal init; }
    public List<RoleTypeId> Victims { get; internal init; } = [];
    public string Text { get; internal init; } = "";
    public byte[] Payload { get; set; } = [];
    public float Priority { get; set; }
    public float Glitch { get; set; }
    public bool Other { get; set; }
    internal AnnouncementQueuing() { }
    public const int Index = 599;
    public override bool CanChange => true;
    internal static AnnouncementQueuing Read(ref Reader r) => new()
    {
        Id = (int)r.UInt(),
        Kind = (int)r.Byte(),
        Wave = (int)r.Byte(),
        Victims = r.List(static (ref Reader r) => (RoleTypeId)((int)r.UInt() - 1)),
        Text = r.Text(),
        Payload = r.Bytes(),
        Priority = r.Float(),
        Glitch = r.Float(),
        Other = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Id);
        w.Byte((byte)Math.Clamp(Kind, 0, 0xff));
        w.Byte((byte)Math.Clamp(Wave, 0, 0xff));
        w.UInt((uint)Victims.Count); foreach (var v0 in Victims) { w.UInt((uint)((int)v0 + 1)); }
        w.Text(Text);
        w.Bytes(Payload);
        w.Float(Priority);
        w.Float(Glitch);
        w.Bool(Other);
        w.Bool(Allowed);
    }
}

public sealed partial class AnnouncementQueued : Event
{
    public int Id { get; internal init; }
    internal AnnouncementQueued() { }
    public const int Index = 600;
    public override bool CanChange => false;
    internal static AnnouncementQueued Read(ref Reader r) => new()
    {
        Id = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Id);
    }
}

/// <summary>CASSIE says it now. Change <c>Payload</c>, <c>Priority</c>, <c>Glitch</c>, <c>Other</c>, or <c>Ready</c>: whether the text is said as it is.</summary>
public sealed partial class AnnouncementPlaying : CancellableEvent
{
    public int Id { get; internal init; }
    public byte[] Payload { get; set; } = [];
    public float Priority { get; set; }
    public float Glitch { get; set; }
    public bool Other { get; set; }
    public bool Ready { get; set; }
    internal AnnouncementPlaying() { }
    public const int Index = 601;
    public override bool CanChange => true;
    internal static AnnouncementPlaying Read(ref Reader r) => new()
    {
        Id = (int)r.UInt(),
        Payload = r.Bytes(),
        Priority = r.Float(),
        Glitch = r.Float(),
        Other = r.Bool(),
        Ready = r.Bool(),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Id);
        w.Bytes(Payload);
        w.Float(Priority);
        w.Float(Glitch);
        w.Bool(Other);
        w.Bool(Ready);
        w.Bool(Allowed);
    }
}

public sealed partial class AnnouncementPlayed : Event
{
    public int Id { get; internal init; }
    public byte[] Payload { get; internal init; } = [];
    public double Finish { get; internal init; }
    public double Next { get; internal init; }
    internal AnnouncementPlayed() { }
    public const int Index = 602;
    public override bool CanChange => false;
    internal static AnnouncementPlayed Read(ref Reader r) => new()
    {
        Id = (int)r.UInt(),
        Payload = r.Bytes(),
        Finish = r.Double(),
        Next = r.Double(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Id);
        w.Bytes(Payload);
        w.Double(Finish);
        w.Double(Next);
    }
}

public sealed partial class AnnouncementFinished : Event
{
    public int Id { get; internal init; }
    internal AnnouncementFinished() { }
    public const int Index = 603;
    public override bool CanChange => false;
    internal static AnnouncementFinished Read(ref Reader r) => new()
    {
        Id = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Id);
    }
}

/// <summary>A shot is about to hit. Each hit is what it is, which one, which part of a body, where the ray came from, where it ends and how far that is. What it is: 0 a player, 1 a window, 2 a shooting target, 3 anything else. Change <c>Kept</c>: which of them count.</summary>
public sealed partial class ShotLanding : CancellableEvent
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public List<(int, int, int, Vector3, Vector3, float)> Hits { get; internal init; } = [];
    public List<bool> Kept { get; set; } = [];
    internal ShotLanding() { }
    public const int Index = 604;
    public override bool CanChange => true;
    internal static ShotLanding Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Hits = r.List(static (ref Reader r) => ((int)r.Byte(), (int)r.UInt(), (int)r.Byte(), r.Vector3(), r.Vector3(), r.Float())),
        Kept = r.List(static (ref Reader r) => r.Bool()),
        Allowed = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)Hits.Count); foreach (var v0 in Hits) { w.Byte((byte)Math.Clamp(v0.Item1, 0, 0xff)); w.UInt((uint)v0.Item2); w.Byte((byte)Math.Clamp(v0.Item3, 0, 0xff)); w.Vector3(v0.Item4); w.Vector3(v0.Item5); w.Float(v0.Item6); }
        w.UInt((uint)Kept.Count); foreach (var v0 in Kept) { w.Bool(v0); }
        w.Bool(Allowed);
    }
}

/// <summary>The round is over, and its summary comes next. Change <c>Show</c>.</summary>
public sealed partial class SummaryShowing : Event
{
    public LeadingTeam Leading { get; internal init; }
    public bool Show { get; set; }
    internal SummaryShowing() { }
    public const int Index = 605;
    public override bool CanChange => true;
    internal static SummaryShowing Read(ref Reader r) => new()
    {
        Leading = (LeadingTeam)r.UInt(),
        Show = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Leading);
        w.Bool(Show);
    }
}

/// <summary>Somebody is gone, who may never have been a player. A new round does not end connections.</summary>
public sealed partial class ConnectionLost : Event
{
    public int Connection { get; internal init; }
    internal ConnectionLost() { }
    public const int Index = 606;
    public override bool CanChange => false;
    internal static ConnectionLost Read(ref Reader r) => new()
    {
        Connection = r.Int(),
    };
    internal override void Write(Writer w)
    {
        w.Int(Connection);
    }
}

/// <summary>Somebody did nothing for too long and is about to be kicked.</summary>
public sealed partial class AfkKicking : Event
{
    public Player Player { get; internal init; } = null!;
    internal AfkKicking() { }
    public const int Index = 607;
    public override bool CanChange => false;
    internal static AfkKicking Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

/// <summary>DoorEvents.TriggerAction: a door opened, closed or broke, let nobody in, or was locked or unlocked.</summary>
public sealed partial class DoorActed : Event
{
    public Door Door { get; internal init; } = null!;
    public int Action { get; internal init; }
    public Player? Player { get; internal init; }
    internal DoorActed() { }
    public const int Index = 608;
    public override bool CanChange => false;
    internal static DoorActed Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Action = (int)r.Byte(),
        Player = (r.Bool() ? new Player(r.UInt()) : (Player?)null),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.Byte((byte)Math.Clamp(Action, 0, 0xff));
        { if (Player is { } v0) { w.Bool(true); w.UInt(v0.Id); } else { w.Bool(false); } }
    }
}

/// <summary>DoorVariant.ServerChangeLock, whether or not it changed something.</summary>
public sealed partial class DoorLockSet : Event
{
    public Door Door { get; internal init; } = null!;
    public int Reason { get; internal init; }
    public bool On { get; internal init; }
    internal DoorLockSet() { }
    public const int Index = 609;
    public override bool CanChange => false;
    internal static DoorLockSet Read(ref Reader r) => new()
    {
        Door = new Door(r.UInt()),
        Reason = (int)r.UInt(),
        On = r.Bool(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Door.Id);
        w.UInt((uint)Math.Clamp(Reason, 0, 0xffff));
        w.Bool(On);
    }
}

/// <summary>The warhead or the decontamination opens and locks doors.</summary>
public sealed partial class DoorsTriggered : Event
{
    public int Kind { get; internal init; }
    internal DoorsTriggered() { }
    public const int Index = 610;
    public override bool CanChange => false;
    internal static DoorsTriggered Read(ref Reader r) => new()
    {
        Kind = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.Byte((byte)Math.Clamp(Kind, 0, 0xff));
    }
}

/// <summary>SCP-079 opened or closed a door (0), or a lockdown locked one (1).</summary>
public sealed partial class ComputerUsedDoor : Event
{
    public Player Player { get; internal init; } = null!;
    public Door Door { get; internal init; } = null!;
    public int Kind { get; internal init; }
    internal ComputerUsedDoor() { }
    public const int Index = 611;
    public override bool CanChange => false;
    internal static ComputerUsedDoor Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Door = new Door(r.UInt()),
        Kind = (int)r.Byte(),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Door.Id);
        w.Byte((byte)Math.Clamp(Kind, 0, 0xff));
    }
}

/// <summary>A flamingo called.</summary>
public sealed partial class Vocalized : Event
{
    public Player Player { get; internal init; } = null!;
    internal Vocalized() { }
    public const int Index = 612;
    public override bool CanChange => false;
    internal static Vocalized Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
    }
}

/// <summary>A shot did its damage. The hits are those of ShotLanding.</summary>
public sealed partial class ShotLanded : Event
{
    public Player Player { get; internal init; } = null!;
    public Item Item { get; internal init; } = null!;
    public List<(int, int, int, Vector3, Vector3, float)> Hits { get; internal init; } = [];
    internal ShotLanded() { }
    public const int Index = 613;
    public override bool CanChange => false;
    internal static ShotLanded Read(ref Reader r) => new()
    {
        Player = new Player(r.UInt()),
        Item = new Item(r.UInt()),
        Hits = r.List(static (ref Reader r) => ((int)r.Byte(), (int)r.UInt(), (int)r.Byte(), r.Vector3(), r.Vector3(), r.Float())),
    };
    internal override void Write(Writer w)
    {
        w.UInt(Player.Id);
        w.UInt(Item.Id);
        w.UInt((uint)Hits.Count); foreach (var v0 in Hits) { w.Byte((byte)Math.Clamp(v0.Item1, 0, 0xff)); w.UInt((uint)v0.Item2); w.Byte((byte)Math.Clamp(v0.Item3, 0, 0xff)); w.Vector3(v0.Item4); w.Vector3(v0.Item5); w.Float(v0.Item6); }
    }
}

/// <summary>An item of the map was made that waits for somebody to open a door.</summary>
public sealed partial class ItemHidden : Event
{
    public int Serial { get; internal init; }
    internal ItemHidden() { }
    public const int Index = 614;
    public override bool CanChange => false;
    internal static ItemHidden Read(ref Reader r) => new()
    {
        Serial = (int)r.UInt(),
    };
    internal override void Write(Writer w)
    {
        w.UInt((uint)Serial);
    }
}
