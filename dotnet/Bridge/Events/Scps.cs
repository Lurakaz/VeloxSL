// What SCPs do.
using System;
using System.Collections.Generic;
using System.Linq;
using Interactables.Interobjects;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Modules.Scp127;
using LabApi.Events.Arguments.Scp049Events;
using LabApi.Events.Arguments.Scp079Events;
using LabApi.Events.Arguments.Scp939Events;
using LabApi.Events.Handlers;
using MapGeneration;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp079;
using PlayerRoles.PlayableScps.Scp079.Cameras;
using PlayerRoles.PlayableScps.Scp096;
using PlayerRoles.PlayableScps.Scp939;
using VeloxSL.Bridge.Game;
using UnityEngine;
using P = Patina;
using W = LabApi.Features.Wrappers;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        private static void Scps()
        {
            Before(Scp049Events.Attacking, (P.Scp049Attacking e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.InstantKill, More(Yes), 1.5f), (a, e) =>
            {
                e.InstantKill = a.InstantKill;
                if (a.IsSenseTarget != More(Yes) || a.CooldownTime != 1.5f) Give(w => { w.Bool(a.IsSenseTarget); w.Float(a.CooldownTime); });
            });
            After(Scp049Events.Attacked, (P.Scp049Attacked e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.InstantKill, More(Yes)));
            Before(Scp049Events.StartingResurrection, (P.Scp049StartingResurrection e) => new(Marked, Of.Ragdoll(e.Ragdoll), Of.Hub(e.Target), Of.Hub(e.Player)), (a, e) =>
            {
                if (a.CanResurrect != Marked) Give(w => w.Bool(a.CanResurrect));
            });
            Before(Scp049Events.ResurrectingBody, (P.Scp049Resurrecting e) => new(W.Ragdoll.Get(Of.Ragdoll(e.Ragdoll)), Of.Hub(e.Target), Of.Hub(e.Player)), (a, e) =>
            {
                if (a.Target != null && a.Target.NetworkId != e.Target.Id) Give(w => w.UInt(a.Target.NetworkId));
            });
            After(Scp049Events.ResurrectedBody, (P.Scp049Resurrected e) => new(Of.Hub(e.Target), Of.Hub(e.Player)));
            Before(Scp049Events.UsingDoctorsCall, (P.Scp049UsingCall e) => new(Of.Hub(e.Player)));
            After(Scp049Events.UsedDoctorsCall, (P.Scp049UsedCall e) => new(Of.Hub(e.Player)));
            // The game says nothing if it was for nobody.
            Before(Scp049Events.UsingSense, (P.Scp049UsingSense e) => e.Target is null ? null : new(Of.Hub(e.Player), Of.Hub(e.Target)), (a, e) =>
            {
                if (a.Target != null && a.Target.NetworkId != e.Target?.Id) Give(w => w.UInt(a.Target.NetworkId));
            });
            After(Scp049Events.UsedSense, (P.Scp049UsedSense e) => e.Target is null ? null : new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(Scp049Events.SenseLostTarget, (P.Scp049LostTarget e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(Scp049Events.SenseKilledTarget, (P.Scp049KilledTarget e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            Before(Scp0492Events.ConsumingCorpse, (P.CorpseFinishing e) => new(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll), e.Heal), (a, e) =>
                (e.Heal, e.Add, e.Again) = (a.HealAmount, a.AddToConsumedRagdollList, a.HealIfAlreadyConsumed));
#if !V14
            After(Scp0492Events.StareTimeUpdated, (P.StareChanged e) => new(Of.Hub(e.Player), e.Looking));
#endif
            After(Scp0492Events.ConsumedCorpse, (P.Scp0492ConsumedCorpse e) => new(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll)));

            Before(Scp079Events.ChangingCamera, (P.Scp079ChangingCamera e) => new(Of.Hub(e.Player), Of.Camera(e.Camera)), (a, e) => e.Camera = a.Camera == null ? e.Camera : new P.Camera(a.Camera.Base.SyncId));
#if V14
            After(Scp079Events.ChangedCamera, (P.Scp079ChangedCamera e) => new(Of.Hub(e.Player), Of.Camera(e.Camera)));
#else
            Add<P.Scp079ChangedCamera>(e =>
            {
                Speaker(Of.Hub(e.Player), Of.Camera(e.Camera));
                Scp079Events.OnChangedCamera(new(Of.Hub(e.Player), Of.Camera(e.Camera)));
            }, Scp079Events.ChangedCamera, Scp079Events.SpeakerChanged);
#endif
            Before(Scp079Events.GainingExperience, (P.Scp079GainingExperience e) => { var (reason, subject) = More(Gain); return new(Of.Hub(e.Player), e.Amount, reason, subject); }, (a, e) =>
            {
                e.Amount = Math.Max(0, (int)a.Amount);
                if ((a.Reason, a.Subject) != More(Gain)) Give(w => { w.Byte((byte)a.Reason); w.Byte((byte)(sbyte)a.Subject); });
            });
            After(Scp079Events.GainedExperience, (P.Scp079GainedExperience e) => { var (reason, subject) = More(Gain); return new(Of.Hub(e.Player), e.Amount, reason, subject); });
            Before(Scp079Events.LevelingUp, (P.Scp079LevelingUp e) => new(Of.Hub(e.Player), (int)e.Tier));
            After(Scp079Events.LeveledUp, (P.Scp079LeveledUp e) => new(Of.Hub(e.Player), (int)e.Tier));
            Before(Scp079Events.LockingDoor, (P.Scp079LockingDoor e) => new(Of.Hub(e.Player), Of.Door(e.Door)), (a, e) => Other(Map.To(a.Door?.Base)?.Id, e.Door.Id));
            After(Scp079Events.LockedDoor, (P.Scp079LockedDoor e) => new(Of.Hub(e.Player), Of.Door(e.Door)));
            Before(Scp079Events.UnlockingDoor, (P.Scp079UnlockingDoor e) => new(Of.Hub(e.Player), Of.Door(e.Door)), (a, e) => Other(Map.To(a.Door?.Base)?.Id, e.Door.Id));
            After(Scp079Events.UnlockedDoor, (P.Scp079UnlockedDoor e) => new(Of.Hub(e.Player), Of.Door(e.Door)));
            Before(Scp079Events.LockingDownRoom, (P.Scp079LockingRoom e) => new(Of.Hub(e.Player), Of.Room(e.Room)), (a, e) => Other(Copies.Number(a.Room?.Base), e.Room.Id));
            After(Scp079Events.LockedDownRoom, (P.Scp079LockedRoom e) => new(Of.Hub(e.Player), Of.Room(e.Room)));
            After(Scp079Events.CancelledRoomLockdown, (P.Scp079UnlockedRoom e) => new(Of.Hub(e.Player), Of.Room(e.Room)));
#if !V14
            Before(Scp079Events.BlackingOutRoom, (P.Scp079BlackingOutRoom e) => new(Of.Hub(e.Player), Lamp(e.Room)), (a, e) => Other(Map.To(a.LightsController?.Base), More(Number)));
            After(Scp079Events.BlackedOutRoom, (P.Scp079BlackedOutRoom e) => new(Of.Hub(e.Player), Lamp(e.Room)));
#else
            Before(Scp079Events.BlackingOutRoom, (P.Scp079BlackingOutRoom e) => new(Of.Hub(e.Player), Of.Room(e.Room)));
            After(Scp079Events.BlackedOutRoom, (P.Scp079BlackedOutRoom e) => new(Of.Hub(e.Player), Of.Room(e.Room)));
#endif
            Before(Scp079Events.BlackingOutZone, (P.Scp079BlackingOutZone e) => new(Of.Hub(e.Player), (FacilityZone)(int)e.Zone), (a, e) =>
            {
                if (a.Zone != (FacilityZone)(int)e.Zone) Give(w => w.Byte((byte)a.Zone));
            });
            After(Scp079Events.BlackedOutZone, (P.Scp079BlackedOutZone e) => new(Of.Hub(e.Player), (FacilityZone)(int)e.Zone));
            Before(Scp079Events.UsingTesla, (P.Scp079UsingTesla e) => new(Of.Hub(e.Player), Of.Tesla(e.Tesla)), (a, e) => Other(Map.To(a.Tesla?.Base)?.Id, e.Tesla.Id));
            After(Scp079Events.UsedTesla, (P.Scp079UsedTesla e) => new(Of.Hub(e.Player), Of.Tesla(e.Tesla)));
            Before(Scp079Events.Pinging, (P.Scp079Pinging e) => new(Of.Hub(e.Player), e.Position, More(Vector), (byte)(int)e.Ping), (a, e) =>
            {
                e.Position = a.Position;
                e.Ping = (P.PingType)(int)a.PingType;
                if (a.Normal != More(Vector)) Give(w => w.Vector3(a.Normal));
            });
            After(Scp079Events.Pinged, (P.Scp079Pinged e) => new(Of.Hub(e.Player), e.Position, More(Vector), (byte)(int)e.Ping));
            Before(Scp079Events.Recontaining, (P.Scp079Recontaining e) => new(Of.Hub(e.Player), Of.Hub(e.Activator)));
            After(Scp079Events.Recontained, (P.Scp079Recontained e) => new(Of.Hub(e.Player), Of.Hub(e.Activator)));
#if !V14
            Before(Scp079Events.LostSignalChanging, (P.Scp079LosingSignal e) => { var (lamp, lost) = More(Shattered); return new(Of.Hub(e.Player), lamp, lost, e.Seconds); }, (a, e) => e.Seconds = a.LockoutDuration);
            After(Scp079Events.LostSignalChanged, (P.Scp079LostSignal e) => { var (lamp, lost) = More(Shattered); return new(Of.Hub(e.Player), lamp, lost, e.Seconds); });
            After(Scp079Events.ScanStarted, (P.Scp079StartedScan e) => { var (teams, zones) = More(Scan); return new(Of.Hub(e.Player), teams, zones); });
            Add<P.ScanWaiting>(e =>
            {
                var a = new Scp079ScanCountdownRestartedEventArgs(Of.Hub(e.Player), Teams(e.Teams), Zones(e.Zones), e.Cooldown);
                Scp079Events.OnScanCountdownRestarted(a);
                e.Cooldown = a.Cooldown;
            }, Scp079Events.ScanCountdownRestarted);
            After(Scp079Events.ScanTeamSelected, (P.ScanTeamChosen e) => new(Of.Hub(e.Player), Teams(1 << e.Place)[0], e.On));
            After(Scp079Events.ScanZoneSelected, (P.ScanZoneChosen e) => new(Of.Hub(e.Player), Zones(1 << e.Place)[0], e.On));
            After(Scp079Events.MapToggled, (P.MapShown e) => new(Of.Hub(e.Player), e.Open));
            Before(Scp079Events.AuxChanging, (P.EnergyChanging e) => new(Of.Hub(e.Player), e.Old, e.Value), (a, e) => e.Value = a.NewAux);
            After(Scp079Events.AuxChanged, (P.EnergyChanged e) => new(Of.Hub(e.Player), e.Old, e.Value));
            Add<P.Scp079FinishedScan>(e =>
            {
                var (teams, zones) = More(Scan);
                if (Of.Hub(e.Target) is ReferenceHub target) Scp079Events.OnScanSuccessful(new(Of.Hub(e.Player), teams, zones, target));
                else Scp079Events.OnScanFailed(new(Of.Hub(e.Player), teams, zones));
            }, Scp079Events.ScanSuccessful, Scp079Events.ScanFailed);
#endif

            Before(Scp096Events.AddingTarget, (P.Scp096AddingTarget e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Looking));
            After(Scp096Events.AddedTarget, (P.Scp096AddedTarget e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Looking));
            Before(Scp096Events.Enraging, (P.Scp096Enraging e) => new(Of.Hub(e.Player), e.Seconds), (a, e) => e.Seconds = a.InitialDuration);
            After(Scp096Events.Enraged, (P.Scp096Enraged e) => new(Of.Hub(e.Player), e.Seconds));
            After(Scp096Events.ChangedState, (P.Scp096ChangedState e) => new(Of.Hub(e.Player), (Scp096RageState)(int)e.State));
            Before(Scp096Events.Charging, (P.Scp096Charging e) => new(Of.Hub(e.Player)));
            After(Scp096Events.Charged, (P.Scp096Charged e) => new(Of.Hub(e.Player)));
            Before(Scp096Events.PryingGate, (P.Scp096PryingGate e) => new(Of.Hub(e.Player), Of.Door(e.Door) as PryableDoor));
            After(Scp096Events.PriedGate, (P.Scp096PriedGate e) => new(Of.Hub(e.Player), Of.Door(e.Door) as PryableDoor));
            Before(Scp096Events.TryingNotToCry, (P.Scp096TryingNotToCry e) => new(Of.Hub(e.Player)));
            After(Scp096Events.TriedNotToCry, (P.Scp096TriedNotToCry e) => new(Of.Hub(e.Player)));
            After(Scp096Events.StartedCrying, (P.Scp096StartedCrying e) => new(Of.Hub(e.Player)));

#if !V14
            Before(Scp106Events.Attacking, (P.Scp106Attacking e) => { var (traumatized, corroding) = More(Two); return new(Of.Hub(e.Player), Of.Hub(e.Target), traumatized, corroding); }, (a, e) =>
            {
                if ((a.IsTraumatized, a.IsCorroding) != More(Two)) Give(w => { w.Bool(a.IsTraumatized); w.Bool(a.IsCorroding); });
            });
            After(Scp106Events.Attacked, (P.Scp106Attacked e) => { var (traumatized, corroding) = More(Two); return new(Of.Hub(e.Player), Of.Hub(e.Target), traumatized, corroding); });
#endif
            Before(Scp106Events.TeleportingPlayer, (P.Scp106Teleporting e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(Scp106Events.TeleportedPlayer, (P.Scp106Teleported e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            Before(Scp106Events.ChangingStalkMode, (P.Scp106ChangingStalk e) => new(Of.Hub(e.Player), e.Active));
            After(Scp106Events.ChangedStalkMode, (P.Scp106ChangedStalk e) => new(Of.Hub(e.Player), e.Active));
            Before(Scp106Events.UsingHunterAtlas, (P.Scp106UsingAtlas e) => new(Of.Hub(e.Player), e.Position), (a, e) => e.Position = a.DestinationPosition);
            After(Scp106Events.UsedHunterAtlas, (P.Scp106UsedAtlas e) => new(Of.Hub(e.Player), e.From));

            Before(Scp173Events.AddingObserver, (P.Scp173AddingObserver e) => new(Of.Hub(e.Target), Of.Hub(e.Player)));
            After(Scp173Events.AddedObserver, (P.Scp173AddedObserver e) => new(Of.Hub(e.Target), Of.Hub(e.Player)));
            After(Scp173Events.RemovedObserver, (P.Scp173RemovedObserver e) => new(Of.Hub(e.Target), Of.Hub(e.Player)));
            Before(Scp173Events.BreakneckSpeedChanging, (P.Scp173ChangingSpeed e) => new(Of.Hub(e.Player), e.Active));
            After(Scp173Events.BreakneckSpeedChanged, (P.Scp173ChangedSpeed e) => new(Of.Hub(e.Player), e.Active));
            Before(Scp173Events.CreatingTantrum, (P.Scp173PlacingTantrum e) => new(Of.Hub(e.Player)));
            After(Scp173Events.CreatedTantrum, (P.Scp173PlacedTantrum e) => Of.Hazard(e.Hazard) is Hazards.TantrumEnvironmentalHazard tantrum ? new(tantrum, Of.Hub(e.Player)) : null);
            Before(Scp173Events.Teleporting, (P.Scp173Teleporting e) => new(Of.Hub(e.Player), e.Position), (a, e) => e.Position = a.Position);
            After(Scp173Events.Teleported, (P.Scp173Teleported e) => new(Of.Hub(e.Player), e.Position));
            Add<P.Scp173Snapping>(e =>
            {
                var a = new LabApi.Events.Arguments.Scp173Events.Scp173SnappingEventArgs(Of.Hub(e.Player), Of.Hub(e.Target));
                Scp173Events.OnSnapping(a);
                e.Allowed &= a.IsAllowed;
                if (a.Target != null && a.Target.NetworkId != e.Target.Id) Give(w => w.UInt(a.Target.NetworkId));
            }, Scp173Events.Snapping);
            After(Scp173Events.Snapped, (P.Scp173Snapped e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));

            Before(Scp939Events.Attacking, (P.Scp939Attacking e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Amount), (a, e) =>
            {
                var target = a.Target?.NetworkId ?? e.Target.Id;
                if (target != e.Target.Id || a.Damage != e.Amount) Give(w => { w.UInt(target); w.Float(a.Damage); });
            });
            After(Scp939Events.Attacked, (P.Scp939Attacked e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Amount));
            Before(Scp939Events.Lunging, (P.LungeChanging e) => new(Of.Hub(e.Player), (Scp939LungeState)e.State), (a, e) => e.State = (int)a.LungeState);
            After(Scp939Events.Lunged, (P.LungeChanged e) => new(Of.Hub(e.Player), (Scp939LungeState)e.State));
            After(Scp939Events.Focused, (P.Scp939Focused e) => new(Of.Hub(e.Player), e.Focused));
            Before(Scp939Events.CreatingAmnesticCloud, (P.Scp939PlacingCloud e) => new(Of.Hub(e.Player)));
            After(Scp939Events.CreatedAmnesticCloud, (P.Scp939PlacedCloud e) => Of.Hazard(e.Hazard) is Scp939AmnesticCloudInstance cloud ? new(Of.Hub(e.Player), cloud) : null);
#if !V14
            Add<P.CloudWanting>(e =>
            {
                var a = new Scp939RequestAmnesticCloudEventArgs(Of.Hub(e.Player), e.Wanted);
                Scp939Events.OnRequestAmnesticCloud(a);
                e.Wanted = a.TargetState;
            }, Scp939Events.RequestAmnesticCloud);
#endif
            Before(Scp939Events.MimickingEnvironment, (P.SoundImitating e) => new(Of.Hub(e.Player), (byte)e.Sound, e.Cooldown), (a, e) => (e.Sound, e.Cooldown) = (a.SelectedSequence, a.CooldownTime));
            After(Scp939Events.MimickedEnvironment, (P.SoundImitated e) => new(Of.Hub(e.Player), (byte)e.Sound));
            Before(Scp3114Events.Disguising, (P.Scp3114Disguising e) => new(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll)));
            After(Scp3114Events.Disguised, (P.Scp3114Disguised e) => new(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll)));
            Before(Scp3114Events.Revealing, (P.Scp3114Revealing e) => new(Of.Hub(e.Player), e.Forced));
            After(Scp3114Events.Revealed, (P.Scp3114Revealed e) => new(Of.Hub(e.Player), e.Forced));
            Before(Scp3114Events.StrangleStarting, (P.Scp3114Strangling e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(Scp3114Events.StrangleStarted, (P.Scp3114Strangled e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(Scp3114Events.StrangleAborted, (P.Scp3114Released e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(Scp3114Events.Dance, (P.Scp3114Danced e) => new(Of.Hub(e.Player), (byte)e.Dance));

            Before(Scp127Events.GainingExperience, (P.Scp127GainingExperience e) => new(Of.Item<Firearm>(e.Item), e.Amount), (a, e) => e.Amount = a.ExperienceGain);
            After(Scp127Events.GainExperience, (P.Scp127GainedExperience e) => new(Of.Item<Firearm>(e.Item), e.Amount));
            Before(Scp127Events.LevellingUp, (P.Scp127LevelingUp e) => new(Of.Item<Firearm>(e.Item), (Scp127Tier)((int)e.Tier - 1)), (a, e) =>
            {
                if (a.Tier != (Scp127Tier)((int)e.Tier - 1)) Give(w => w.Byte((byte)a.Tier));
            });
            After(Scp127Events.LevelUp, (P.Scp127LeveledUp e) => new(Of.Item<Firearm>(e.Item), (Scp127Tier)((int)e.Tier - 1)));
        }

        // What the server adds to these events.
        private static bool Yes(ref P.Reader r) => r.Bool();
        private static uint Number(ref P.Reader r) => r.UInt();
        private static Vector3 Vector(ref P.Reader r) => r.Vector3();
        private static (bool, bool) Two(ref P.Reader r) => (r.Bool(), r.Bool());
        private static (Scp079HudTranslation, RoleTypeId) Gain(ref P.Reader r) => ((Scp079HudTranslation)r.Byte(), (RoleTypeId)(sbyte)r.Byte());
        private static (List<Team>, List<FacilityZone>) Scan(ref P.Reader r) => (Teams(r.Byte()), Zones(r.Byte()));
        private static (InventorySystem.Items.ThrowableProjectiles.Scp2176Projectile, bool) Shattered(ref P.Reader r) =>
            (Of.Get<InventorySystem.Items.ThrowableProjectiles.Scp2176Projectile>(r.UInt()), r.Bool());
        /// <summary>A plugin put something else in the place of what the event is about.</summary>
        private static void Other(uint? chosen, uint asked) { if (chosen is uint other && other != asked) Give(w => w.UInt(other)); }
        /// <summary>The lights SCP-079 turns off. A room can have several.</summary>
        private static RoomLightController Lamp(P.Room room) => Map.Part<RoomLightController>(Map.Lamps, More(Number)) ?? Map.Lights(Of.Room(room));
        private static readonly Team[] teams = { Team.ClassD, Team.Scientists, Team.FoundationForces, Team.ChaosInsurgency };
        private static List<Team> Teams(int bits) => teams.Where((_, i) => (bits & 1 << i) != 0).ToList();
        private static List<FacilityZone> Zones(int bits) => Enumerable.Range(0, 6).Where(i => (bits & 1 << i) != 0).Select(i => (FacilityZone)i).ToList();
#if !V14
        /// <summary>SCP-079 speaks through the speaker next to its camera.</summary>
        private static void Speaker(ReferenceHub hub, PlayerRoles.PlayableScps.Scp079.Cameras.Scp079Camera camera)
        {
            if (hub != null && camera != null && Any(Scp079Events.SpeakerChanged) && Scp079Speaker.TryGetSpeaker(camera, out var speaker)) Scp079Events.OnSpeakerChanged(new(hub, speaker));
        }
#endif
    }
}
