// What plugins do with the abilities of SCPs. The server has them, and tells the copies what they are doing.
using System.Collections.Generic;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp079;
using PlayerRoles.PlayableScps.Scp079.Cameras;
using PlayerRoles.PlayableScps.Scp096;
using VeloxSL.Bridge;
using VeloxSL.Bridge.Events;
using P = Patina;

// The server decides about these alone.
[assembly: Deaf("LabApi|LabApi.Events.Arguments.Scp096Events.Scp096ChangingStateEventArgs", "set_State")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.Subroutines.SubroutineBase", "ServerSendRpc")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp049.Scp049SenseAbility", "ServerLoseTarget")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp049.Scp049CallAbility", "ServerRefreshDuration")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp096.Scp096StateController", "SetRageState SetAbilityState")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp106.Scp106SinkholeController", "ServerSetSubmerged")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp106.Scp106StalkAbility", "ServerSetStalk")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp173.Scp173BlinkTimer", "ServerBlink")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp173.Scp173BreakneckSpeedsAbility", "set_IsActive")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp3114.Scp3114Dance", "set_IsDancing")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp3114.Scp3114Strangle", "set_SyncTarget")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp939.Scp939AmnesticCloudAbility", "set_TargetState")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp939.Scp939FocusAbility", "set_TargetState")]
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp939.Scp939LungeAbility", "set_State")]
#if !V14
[assembly: Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp953.Scp953DisguiseController", "ApplyDisguise")]
#endif

namespace VeloxSL.Bridge.Acts
{
    [On(typeof(Scp079TierManager))]
    internal static class LevelPatches
    {
        [Replace] static int get_TotalExp(Scp079TierManager self) => Of.To(self.Owner) is P.Player player ? P.Scp079.GetExperience(player) : 0;
        [Replace] static void set_TotalExp(Scp079TierManager self, int value) { if (Of.To(self.Owner) is P.Player player) P.Scp079.SetExperience(player, value); }
        [Replace] static int get_AccessTierIndex(Scp079TierManager self) => Of.To(self.Owner) is P.Player player ? System.Math.Max(0, P.Scp079.GetLevel(player) - 1) : 0;
        [Replace] static void set_AccessTierIndex(Scp079TierManager self, int value) { if (Of.To(self.Owner) is P.Player player) P.Scp079.SetLevel(player, value + 1); }
        [Replace] static void ServerGrantExperience(Scp079TierManager self, int amount, Scp079HudTranslation reason, RoleTypeId subject)
        {
            if (amount <= 0 || !(Of.To(self.Owner) is P.Player player)) return;
            Act.Do(Act.GrantExperience, w => { w.UInt(player.Id); w.UInt((uint)System.Math.Min(amount, ushort.MaxValue)); w.Byte((byte)reason); w.Byte((byte)(sbyte)subject); });
        }
    }
    [On(typeof(Scp079AuxManager))]
    internal static class PowerPatches
    {
        [Replace] static float get_CurrentAux(Scp079AuxManager self) => Of.To(self.Owner) is P.Player player ? P.Scp079.GetEnergy(player) : 0;
        [Replace] static void set_CurrentAux(Scp079AuxManager self, float value) { if (Of.To(self.Owner) is P.Player player) P.Scp079.SetEnergy(player, value); }
        [Replace] static float get_MaxAux(Scp079AuxManager self) => Of.To(self.Owner) is P.Player player ? P.Scp079.GetMaxEnergy(player) : 0;
    }
    [On(typeof(Scp079LostSignalHandler))]
    internal static class SignalPatches
    {
        [Replace] static void ServerLoseSignal(Scp079LostSignalHandler self, float duration) { if (self.Role.TryGetOwner(out var hub) && Of.To(hub) is P.Player player) P.Scp079.CutSignal(player, duration); }
    }
    [On(typeof(Scp079CurrentCameraSync))]
    internal static class CameraPatches
    {
        /// <summary>The server knows it from the beginning, the first message comes with the first change.</summary>
        [Before] static void TryGetCurrentCamera(Scp079CurrentCameraSync self, out Scp079Camera cam)
        {
            cam = null;
            if (!(Of.To(self.Owner) is P.Player player) || !(Of.Camera(P.Scp079.GetCamera(player)) is Scp079Camera camera) || camera == null) return;
            self._lastCam = camera;
            self._camSet = true;
        }
#if V14
        [Replace("set_CurrentCamera")]
#else
        [Replace]
#endif
        static void SetCurrentCamera(Scp079CurrentCameraSync self, Scp079Camera camera)
        {
            if (camera != null && Of.To(self.Owner) is P.Player player) P.Scp079.SetCamera(player, new P.Camera(camera.SyncId));
        }
    }

    /// <summary>A zombie that eats lowers its head for whoever sees it. Here nobody does.</summary>
    [On(typeof(PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConsumeAbility))]
    internal static class MealPatches
    {
        [Replace] static UnityEngine.Vector3 ProcessCamPos(PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConsumeAbility self, UnityEngine.Vector3 original) => original;
        [Replace] static UnityEngine.Vector3 ProcessRotation(PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConsumeAbility self) => self.Owner.PlayerCameraReference.eulerAngles;
    }
#if !V14
    /// <summary>What SCP-953 looks like, or is about to.</summary>
    [On(typeof(PlayerRoles.PlayableScps.Scp953.Scp953DisguiseController))]
    internal static class FoxPatches
    {
        [Replace] static PlayerRoles.PlayableScps.Scp953.Disguises.Scp953DisguiseProcess get_CurDisguiseProcess(PlayerRoles.PlayableScps.Scp953.Scp953DisguiseController self)
        {
            var process = default(PlayerRoles.PlayableScps.Scp953.Disguises.Scp953DisguiseProcess);
            var all = PlayerRoles.PlayableScps.Scp953.Disguises.Scp953DisguiseRegistry.All;
            process.Target = PlayerRoles.PlayableScps.Scp953.Disguises.Scp953DisguiseRegistry.RevealForm;
            if (!(Of.To(self.Owner) is P.Player player)) return process;
            var form = (int)Shared.Ask(Shared.Person, player.Id, Stats.Form);
            if (form < all.Length) process.Target = all[form];
            process.CompleteTime = Mirror.NetworkTime.time + Shared.Ask(Shared.Person, player.Id, Stats.Changing);
            process.StartTime = process.CompleteTime - (process.Target is PlayerRoles.PlayableScps.Scp953.Disguises.Scp953RevealForm ? self.RevealTransitionDuration : self.DisguiseTransitionDuration);
            return process;
        }
    }
#endif
    /// <summary>Whom and where SCP-079 looks for.</summary>
    internal static class Filters
    {
        public static void Fill(ref bool[] chosen, int count, ReferenceHub owner, int shift)
        {
            if (chosen == null || chosen.Length != count) chosen = new bool[count];
            var bits = Of.To(owner) is P.Player player ? (int)Shared.Ask(Shared.Person, player.Id, Stats.Filters) >> shift : 0;
            for (var i = 0; i < count; i++) chosen[i] = (bits & 1 << i) != 0;
        }
    }
    [On(typeof(Scp079ScannerTeamFilterSelector))]
    internal static class TeamPatches
    {
        [Before] static void get_SelectedTeams(Scp079ScannerTeamFilterSelector self) => Filters.Fill(ref self._selectedTeams, self._availableFilters.Length, self.Owner, 0);
        [Before] static void get_AnySelected(Scp079ScannerTeamFilterSelector self) => Filters.Fill(ref self._selectedTeams, self._availableFilters.Length, self.Owner, 0);
        [Before] static void GetTeamStatus(Scp079ScannerTeamFilterSelector self, Team team) => Filters.Fill(ref self._selectedTeams, self._availableFilters.Length, self.Owner, 0);
    }
    [On(typeof(Scp079ScannerZoneSelector))]
    internal static class ZonePatches
    {
        [Before] static void get_SelectedZonesCnt(Scp079ScannerZoneSelector self) => Filters.Fill(ref self._selectedZones, Scp079ScannerZoneSelector.AllZones.Length, self.Owner, 8);
        [Before] static void get_SelectedZones(Scp079ScannerZoneSelector self) => Filters.Fill(ref self._selectedZones, Scp079ScannerZoneSelector.AllZones.Length, self.Owner, 8);
        [Before] static void GetZoneStatus(Scp079ScannerZoneSelector self, MapGeneration.FacilityZone zone) => Filters.Fill(ref self._selectedZones, Scp079ScannerZoneSelector.AllZones.Length, self.Owner, 8);
    }
    [On(typeof(PlayerRoles.PlayableScps.Scp3114.Scp3114History))]
    internal static class HistoryPatches
    {
        /// <summary>The server writes this down itself.</summary>
        [Replace] static List<PlayerRoles.PlayableScps.Scp3114.Scp3114History.LoggedIdentity> get_History(PlayerRoles.PlayableScps.Scp3114.Scp3114History self) => new List<PlayerRoles.PlayableScps.Scp3114.Scp3114History.LoggedIdentity>();
    }
#if !V14
    [On(typeof(PlayerRoles.ChaosCar.ChaosCarRole))]
    internal static class CarPatches
    {
        /// <summary>There is no car here, only whoever drives it.</summary>
        [Replace] static UnityEngine.Vector3 get_CameraPosition(PlayerRoles.ChaosCar.ChaosCarRole self) => self.TryGetOwner(out var hub) ? hub.transform.position : UnityEngine.Vector3.zero;
    }
#endif
    /// <summary>What a client would see that watches somebody.</summary>
    [On(typeof(PlayerRoles.Spectating.SpectatorTargetTracker))]
    internal static class WatchPatches
    {
        [Replace] static Offset get_CurrentOffset() => new Offset { position = PlayerRoles.Spectating.SpectatorTargetTracker.DefaultOffsetPos, rotation = PlayerRoles.Spectating.SpectatorTargetTracker.DefaultOffsetRot };
    }

    /// <summary>The rage of SCP-096, by the numbers of `World::command_scp096`.</summary>
    internal static class Rage
    {
        public const byte Begin = 0, End = 1, Add = 2, Remove = 3, Clear = 4, Left = 5, Extend = 6;
        public static void Do(ReferenceHub hub, byte what, ReferenceHub target = null, float value = 0)
        {
            if (Of.To(hub) is P.Player player) Act.Do(Act.Rage, w => { w.UInt(player.Id); w.Byte(what); w.UInt(target == null ? 0 : target.netId); w.Float(value); });
        }
    }
    [On(typeof(Scp096RageManager))]
    internal static class RagePatches
    {
        [Replace] static float get_EnragedTimeLeft(Scp096RageManager self) => Of.To(self.Owner) is P.Player player ? (float)Shared.Ask(Shared.Person, player.Id, Stats.RageLeft) : 0;
        [Replace] static void set_EnragedTimeLeft(Scp096RageManager self, float value) => Rage.Do(self.Owner, Rage.Left, null, value);
        [Replace] static float get_TotalRageTime(Scp096RageManager self) => Of.To(self.Owner) is P.Player player ? (float)Shared.Ask(Shared.Person, player.Id, Stats.RageTotal) : 0;
        [Replace] static void ServerEnrage(Scp096RageManager self, float initialDuration) => Rage.Do(self.Owner, Rage.Begin, null, initialDuration);
        [Replace] static void ServerEndEnrage(Scp096RageManager self, bool clearTime) => Rage.Do(self.Owner, Rage.End);
        [Replace] static void ServerIncreaseDuration(Scp096RageManager self, ReferenceHub ownerHub, float addedDuration) { if (ownerHub == self.Owner) Rage.Do(self.Owner, Rage.Extend, null, addedDuration); }
    }
    [On(typeof(Scp096TargetsTracker))]
    internal static class TargetPatches
    {
        [Replace] static bool AddTarget(Scp096TargetsTracker self, ReferenceHub target, bool isLooking)
        {
            if (target == null || self.Targets.Contains(target)) return false;
            Rage.Do(self.Owner, Rage.Add, target, isLooking ? 1 : 0);
            return self.Targets.Contains(target);
        }
        [Replace] static bool RemoveTarget(Scp096TargetsTracker self, ReferenceHub target)
        {
            if (target == null || !self.Targets.Contains(target)) return false;
            Rage.Do(self.Owner, Rage.Remove, target);
            return true;
        }
        [Replace] static void ClearAllTargets(Scp096TargetsTracker self) => Rage.Do(self.Owner, Rage.Clear);
    }
}
