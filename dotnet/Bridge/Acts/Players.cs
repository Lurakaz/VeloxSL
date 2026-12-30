// Health, movement, names, rights and punishments of players.
using System;
using System.Collections.Generic;
using CommandSystem;
using CustomPlayerEffects;
using Footprinting;
using InventorySystem;
using InventorySystem.Disarming;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp106;
#if !V14
using PlayerRoles.PlayableScps.Scp953;
#endif
using PlayerRoles.Spectating;
using PlayerStatsSystem;
using RelativePositioning;
using RemoteAdmin;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using UnityEngine;
using VoiceChat;
using P = Patina;

namespace VeloxSL.Bridge.Acts
{
    internal static class Stats
    {
        // The numbers of a player the server only tells when asked, see `crates/sl-game/src/plugins/lab/values.rs`.
        public const byte MostAhp = 0, Everywhere = 1, Vigor = 2, Essence = 3, MostEssence = 4, RageLeft = 5, RageTotal = 6, Form = 7, Changing = 8, Filters = 9, Grounded = 10, Channel = 11, Speaks = 12, Screen = 13;
        /// <summary>What plugins set while the game waited for an answer, and how much there can be at most. The server only takes it over then.</summary>
        public static readonly Dictionary<(SyncedStatBase, bool), float> Soon = new Dictionary<(SyncedStatBase, bool), float>();
        /// <summary>A number of the server, or what it will be.</summary>
        public static float Or(SyncedStatBase stat, bool most, float value) => Soon.Count > 0 && Soon.TryGetValue((stat, most), out var soon) ? soon : value;
        public static void Later(SyncedStatBase stat, bool most, float value) { if (!Copies.Calm && !Handlers.Quiet) { Soon[(stat, most)] = value; Players.Promising = true; } }
        public static float Get(SyncedStatBase stat) => Or(stat, false, Ask(stat));
        private static float Ask(SyncedStatBase stat)
        {
            var player = Of.To(stat.Hub);
            if (player is null) return stat._lastValue;
            switch (stat)
            {
                case HealthStat _: return player.Health;
                case AhpStat _: return player.ArtificialHealth;
                case HumeShieldStat _: return player.HumeShield;
                case StaminaStat _: return player.Stamina;
                case VigorStat _: return (float)Shared.Ask(Shared.Person, player.Id, Vigor);
#if !V14
                case EssenceStat _: return (float)Shared.Ask(Shared.Person, player.Id, Essence);
#endif
                case AdminFlagsStat _: return (player.IsNoclipping ? 1 : 0) | (player.GodMode ? 2 : 0) | (player.BypassMode ? 4 : 0);
                default: return stat._lastValue;
            }
        }
        public static void Set(SyncedStatBase stat, float value)
        {
            var player = Of.To(stat.Hub);
            if (player is null || Handlers.Quiet) { stat._lastValue = value; return; }
            var was = stat is AdminFlagsStat ? Get(stat) : 0;
            Later(stat, false, value);
            switch (stat)
            {
                case HealthStat _: player.Health = value; break;
                case AhpStat _: player.ClearArtificialHealth(); if (value > 0) player.AddArtificialHealth(value, Math.Max(value, AhpStat.DefaultMax), AhpStat.DefaultDecay, AhpStat.DefaultEfficacy, 0, false); break;
                case HumeShieldStat _: player.HumeShield = value; break;
                case StaminaStat _: player.Stamina = value; break;
                case VigorStat _: Shared.Tell(Shared.Person, player.Id, Vigor, value); break;
#if !V14
                case EssenceStat _: Shared.Tell(Shared.Person, player.Id, Essence, value); break;
#endif
                case AdminFlagsStat _:
                    var (now, before) = (Mathf.RoundToInt(value), Mathf.RoundToInt(was));
                    if (((now ^ before) & 1) != 0) Act.Do(Act.Noclip, w => { w.UInt(player.Id); w.Bool((now & 1) != 0); });
                    if (((now ^ before) & 2) != 0) player.GodMode = (now & 2) != 0;
                    if (((now ^ before) & 4) != 0) player.BypassMode = (now & 4) != 0;
                    break;
                default: stat._lastValue = value; break;
            }
        }
    }
    [On(typeof(SyncedStatBase))]
    internal static class StatPatches
    {
        [Replace] static float get_CurValue(SyncedStatBase self) => Stats.Get(self);
        [Replace] static void set_CurValue(SyncedStatBase self, float value) => Stats.Set(self, value);
    }
    [On(typeof(HealthStat))]
    internal static class HealthPatches
    {
        [Replace] static float get_MaxValue(HealthStat self) => Stats.Or(self, true, Of.To(self.Hub)?.MaxHealth ?? self._maxValue);
        [Replace] static void set_MaxValue(HealthStat self, float value) { if (Of.To(self.Hub) is P.Player player) { player.MaxHealth = value; Stats.Later(self, true, value); } self._maxValue = value; }
        [Replace] static void ServerHeal(HealthStat self, float healAmount)
        {
            if (!(Of.To(self.Hub) is P.Player player)) return;
            var health = Mathf.Min(self.CurValue + Mathf.Abs(healAmount), self.MaxValue);
            player.Heal(Mathf.Abs(healAmount));
            Stats.Later(self, false, health);
        }
        [Replace] static void ClassChanged(HealthStat self) { }
    }
    [On(typeof(HumeShieldStat))]
    internal static class HumePatches
    {
        [Replace] static float get_CurValue(HumeShieldStat self) => Stats.Get(self);
        [Replace] static void set_CurValue(HumeShieldStat self, float value) => Stats.Set(self, value);
        [Replace] static float get_MaxValue(HumeShieldStat self) => Stats.Or(self, true, Of.To(self.Hub)?.MaxHumeShield ?? 0);
        [Replace] static void set_MaxValue(HumeShieldStat self, float value) { if (Of.To(self.Hub) is P.Player player) { Act.Do(Act.HumeMax, w => { w.UInt(player.Id); w.Float(value); }); Stats.Later(self, true, value); } }
        [Replace] static void ClassChanged(HumeShieldStat self) { }
    }
#if !V14
    [On(typeof(PlayerRoles.PlayableScps.Scp953.EssenceStat))]
    internal static class EssencePatches
    {
        [Replace] static float get_MaxValue(PlayerRoles.PlayableScps.Scp953.EssenceStat self) => Of.To(self.Hub) is P.Player player ? (float)Shared.Ask(Shared.Person, player.Id, Stats.MostEssence) : 0;
        [Replace] static void set_MaxValue(PlayerRoles.PlayableScps.Scp953.EssenceStat self, float value) { if (Of.To(self.Hub) is P.Player player) Shared.Tell(Shared.Person, player.Id, Stats.MostEssence, value); }
    }
#endif
    [On(typeof(AhpStat))]
    internal static class AhpPatches
    {
        private static readonly System.Reflection.FieldInfo killCode = typeof(AhpProcess).GetField("<KillCode>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        [Replace] static float get_MaxValue(AhpStat self) => Stats.Or(self, true, Of.To(self.Hub)?.MaxArtificialHealth ?? AhpStat.DefaultMax);
        [Replace] static void set_MaxValue(AhpStat self, float value) { if (Of.To(self.Hub) is P.Player player) { Shared.Tell(Shared.Person, player.Id, Stats.MostAhp, value); Stats.Later(self, true, value); } }
        [Replace] static AhpProcess ServerAddProcess(AhpStat self, float amount, float limit, float decay, float efficacy, float sustain, bool persistant)
        {
            var made = new AhpProcess(amount, limit, decay, efficacy, sustain, persistant);
            if (Of.To(self.Hub) is P.Player player && Act.DoNumber(Act.AddAhp, w => { w.UInt(player.Id); w.Float(amount); w.Float(limit); w.Float(decay); w.Float(efficacy); w.Float(sustain); w.Bool(persistant); }) is uint code)
            {
                killCode.SetValue(made, (int)code);
                self._activeProcesses.Add(made);
                ProcessPatches.Link(made);
            }
            return made;
        }
        [Replace] static bool ServerKillProcess(AhpStat self, int killcode)
        {
            self._activeProcesses.RemoveAll(p => p.KillCode == killcode);
            return Of.To(self.Hub) is P.Player player && Act.DoBool(Act.KillAhp, w => { w.UInt(player.Id); w.UInt((uint)killcode); });
        }
        [Replace] static void ServerKillAllProcesses(AhpStat self)
        {
            self._activeProcesses.Clear();
            Of.To(self.Hub)?.ClearArtificialHealth();
        }
        [Replace] static void ClassChanged(AhpStat self) => self._activeProcesses.Clear();
    }
    /// <summary>A part of somebody's artificial health. Plugins keep it to see what is left of it, and to change it.</summary>
    [On(typeof(AhpProcess))]
    internal static class ProcessPatches
    {
        private sealed class Numbers
        {
            public readonly float[] At = new float[5];
            public bool Linked;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AhpProcess, Numbers> all = new System.Runtime.CompilerServices.ConditionalWeakTable<AhpProcess, Numbers>();
        public static void Link(AhpProcess process) => all.GetOrCreateValue(process).Linked = true;
        private static float Get(AhpProcess process, byte what)
        {
            var own = all.GetOrCreateValue(process);
            if (own.Linked)
            {
                var now = Shared.Ask(Shared.Process, (uint)process.KillCode, what, double.NaN);
                if (double.IsNaN(now)) { own.Linked = false; own.At[0] = 0; }
                else own.At[what] = (float)now;
            }
            return own.At[what];
        }
        private static void Set(AhpProcess process, byte what, float value)
        {
            var own = all.GetOrCreateValue(process);
            own.At[what] = value;
            if (own.Linked) Shared.Tell(Shared.Process, (uint)process.KillCode, what, value);
        }
        [Replace] static float get_CurrentAmount(AhpProcess self) => Get(self, 0);
        [Replace] static void set_CurrentAmount(AhpProcess self, float value) => Set(self, 0, value);
        [Replace] static float get_Limit(AhpProcess self) => Get(self, 1);
        [Replace] static void set_Limit(AhpProcess self, float value) => Set(self, 1, value);
        [Replace] static float get_DecayRate(AhpProcess self) => Get(self, 2);
        [Replace] static void set_DecayRate(AhpProcess self, float value) => Set(self, 2, value);
        [Replace] static float get_Efficacy(AhpProcess self) => Get(self, 3);
        [Replace] static void set_Efficacy(AhpProcess self, float value) => Set(self, 3, value);
        [Replace] static float get_SustainTime(AhpProcess self) => Get(self, 4);
        [Replace] static void set_SustainTime(AhpProcess self, float value) => Set(self, 4, value);
    }
    [On(typeof(PlayerStats))]
    internal static class DamagePatches
    {
        private static bool Hurt(PlayerStats self, DamageHandlerBase handler, bool kill)
        {
            var hub = self.GetComponent<ReferenceHub>();
            return Of.To(hub) is P.Player player && Act.DoBool(Act.Damage, w => { w.UInt(player.Id); w.Bool(kill); Damages.Write(w, handler); });
        }
        [Replace] static bool DealDamage(PlayerStats self, DamageHandlerBase handler) => Hurt(self, handler, false);
        [Replace] static bool KillPlayer(PlayerStats self, DamageHandlerBase handler) => Hurt(self, handler, true);
    }

    [On(typeof(PlayerRoleManager))]
    internal static class RolePatches
    {
        [Replace] static void ServerSetRole(PlayerRoleManager self, RoleTypeId newRole, RoleChangeReason reason, RoleSpawnFlags spawnFlags, Action<PlayerRoleBase> beforeSendAction)
        {
            if (!(Of.To(self.Hub) is P.Player player)) return;
            Rules.Loadouts();
            player.SetRole((P.RoleTypeId)(int)newRole, (P.RoleChangeReason)(int)reason, (P.SpawnFlags)(byte)spawnFlags);
            beforeSendAction?.Invoke(self.CurrentRole);
        }
    }

    internal static class Moves
    {
        public static P.Player Whose(FirstPersonMovementModule module) => Of.To(module?.Hub);
        /// <summary>Who somebody looks at the server: the sum of a full turn, and up as less than zero.</summary>
        public static void Turn(ReferenceHub hub, float horizontal, float vertical)
        {
            if (Of.To(hub) is P.Player player) player.Look = new P.Look(horizontal, -vertical);
        }
        public static P.Look At(ReferenceHub hub) => Of.To(hub)?.Look ?? default;
    }
    [On(typeof(FirstPersonMovementModule))]
    internal static class MovementPatches
    {
        [Replace] static void ServerOverridePosition(FirstPersonMovementModule self, Vector3 position) => self.Hub.transform.position = position;
        [Replace] static void ServerOverrideRotation(FirstPersonMovementModule self, Vector2 rotation) => Moves.Turn(self.Hub, rotation.y, rotation.x);
        [Replace] static Vector3 get_Position(FirstPersonMovementModule self) => self.Hub.transform.position;
        [Replace] static void set_Position(FirstPersonMovementModule self, Vector3 value) => self.Hub.transform.position = value;
        [Replace] static PlayerMovementState get_CurrentMovementState(FirstPersonMovementModule self) => (PlayerMovementState)(int)(Moves.Whose(self)?.Movement ?? P.MovementState.Walking);
        [Replace] static PlayerMovementState get_SyncMovementState(FirstPersonMovementModule self) => (PlayerMovementState)(int)(Moves.Whose(self)?.Movement ?? P.MovementState.Walking);
        // What a player does, the player's client decides.
        [Replace] static void set_CurrentMovementState(FirstPersonMovementModule self, PlayerMovementState value) => Gait(self, value);
        [Replace] static void set_SyncMovementState(FirstPersonMovementModule self, PlayerMovementState value) => Gait(self, value);
        private static void Gait(FirstPersonMovementModule self, PlayerMovementState value) { if (Moves.Whose(self) is P.Player player && player.IsDummy) Act.Do(Act.DummyGait, w => { w.UInt(player.Id); w.Byte((byte)value); }); }
        [Replace] static bool get_IsGrounded(FirstPersonMovementModule self) => Moves.Whose(self) is P.Player player && Shared.Ask(Shared.Person, player.Id, Stats.Grounded) != 0;
    }
    [On(typeof(FpcMotor))]
    internal static class MotorPatches
    {
        [Replace] static Vector3 get_Velocity(FpcMotor self) => Of.To(self.Hub)?.Velocity ?? Vector3.zero;
        [Replace] static Vector3 get_Position(FpcMotor self) => self.Hub.transform.position;
        [Replace] static void set_Position(FpcMotor self, Vector3 value) => self.Hub.transform.position = value;
        [Before] static void ResetFallDamageCooldown(FpcMotor self) { if (Of.To(self.Hub) is P.Player player) Act.Do(Act.PauseFallDamage, w => w.UInt(player.Id)); }
        [Replace] static RelativePosition get_ReceivedPosition(FpcMotor self) => new RelativePosition(self.Hub.transform.position);
        [Replace] static void set_ReceivedPosition(FpcMotor self, RelativePosition value)
        {
            if (Of.To(self.Hub) is P.Player player && player.IsDummy) Act.Do(Act.SteerDummy, w => { w.UInt(player.Id); w.Vector3(value.Position); });
        }
    }
    /// <summary>Places relative to lifts, rooms and toys. The server knows them all.</summary>
    [On(typeof(WaypointBase))]
    internal static class WaypointPatches
    {
        private static bool Ask(bool back, ref byte waypoint, ref Vector3 place, out Quaternion turned)
        {
            var w = P.Wire.Args();
            w.Bool(back); w.Byte(waypoint); w.Vector3(place);
            var r = P.Wire.Ask(Server.Native.Op.Relative, w);
            turned = Quaternion.identity;
            if (!r.Bool()) return false;
            waypoint = r.Byte();
            place = r.Vector3();
            turned = new Quaternion(r.Float(), r.Float(), r.Float(), r.Float());
            return true;
        }
        [Replace] static void ExtractWaypointData(Vector3 worldPoint, bool extractPoint, Quaternion worldRot, bool extractRot, out byte closestId, out Vector3 relPoint, out Quaternion relRot)
        {
            closestId = 0;
            var place = worldPoint;
            var found = Ask(false, ref closestId, ref place, out var turned);
            relPoint = found && extractPoint ? place : Vector3.zero;
            relRot = found && extractRot ? Quaternion.Inverse(turned) * worldRot : Quaternion.identity;
        }
        [Replace] static Vector3 GetWorldPosition(byte id, Vector3 point) { Ask(true, ref id, ref point, out _); return point; }
        [Replace] static Quaternion GetWorldRotation(byte id, Quaternion rot) { var place = Vector3.zero; return Ask(true, ref id, ref place, out var turned) ? turned * rot : rot; }
    }
    [On(typeof(FpcMouseLook))]
    internal static class LookPatches
    {
        [Replace] static float get_CurrentHorizontal(FpcMouseLook self) => Moves.At(self._hub).Yaw;
        [Replace] static float get_CurrentVertical(FpcMouseLook self) => -Moves.At(self._hub).Pitch;
        // Nothing else but the setters of CurrentHorizontal and CurrentVertical uses these on a server.
        [Before] static void ClampHorizontal(FpcMouseLook self, float f) => Moves.Turn(self._hub, f, -Moves.At(self._hub).Pitch);
        [Before] static void ClampVertical(FpcMouseLook self, float f) => Moves.Turn(self._hub, Moves.At(self._hub).Yaw, f);
    }
    [On(typeof(FpcNoclip))]
    internal static class NoclipPatches
    {
        [Replace] static bool get_IsActive(FpcNoclip self) => Of.To(self._hub)?.IsNoclipping ?? false;
        [Replace] static void set_IsActive(FpcNoclip self, bool value) { if (Of.To(self._hub) is P.Player player) Act.Do(Act.Noclip, w => { w.UInt(player.Id); w.Bool(value); }); }
        [Replace] static bool IsPermitted(ReferenceHub ply) => Of.To(ply)?.CanNoclip ?? false;
        [Replace] static void PermitPlayer(ReferenceHub ply) { if (Of.To(ply) is P.Player player) player.CanNoclip = true; }
        [Replace] static void UnpermitPlayer(ReferenceHub ply) { if (Of.To(ply) is P.Player player) player.CanNoclip = false; }
    }
    [On(typeof(FpcGravityController))]
    internal static class GravityPatches
    {
        [Replace] static Vector3 get_Gravity(FpcGravityController self) => Of.To(self.Motor?.Hub)?.Gravity ?? FpcGravityController.DefaultGravity;
        [Replace] static void set_Gravity(FpcGravityController self, Vector3 value) { if (Of.To(self.Motor?.Hub) is P.Player player) player.Gravity = value; }
        [Replace] static Vector3 GetGravity(ReferenceHub hub) => Of.To(hub)?.Gravity ?? FpcGravityController.DefaultGravity;
        [Replace] static void ServerSetGravity(ReferenceHub hub, Vector3 gravity) { if (Of.To(hub) is P.Player player) player.Gravity = gravity; }
    }
    [On(typeof(FpcScaleController))]
    internal static class ScalePatches
    {
        [Replace] static Vector3 get_Scale(FpcScaleController self) => Of.To(self.Motor?.Hub)?.Scale ?? Vector3.one;
        [Replace] static void set_Scale(FpcScaleController self, Vector3 value) { if (Of.To(self.Motor?.Hub) is P.Player player) player.Scale = value; }
    }
    [On(typeof(FpcJumpController))]
    internal static class JumpPatches
    {
        [Replace] static void ForceJump(FpcJumpController self, float jumpSpeed) => Of.To(self.Motor?.Hub)?.Jump(jumpSpeed);
    }

    [On(typeof(StatusEffectBase))]
    internal static class EffectPatches
    {
        public static bool Of(StatusEffectBase effect, out P.Player player, out P.Effect kind)
        {
            kind = default;
            player = Events.Of.To(effect.Hub);
            if (player is null || !(Events.Effects.Number(effect) is P.Effect known)) return false;
            kind = known;
            return true;
        }
        private static void Change(StatusEffectBase effect, byte intensity, float seconds)
        {
            if (!Of(effect, out var player, out var kind)) return;
            effect._intensity = intensity;
            if (intensity == 0) player.DisableEffect(kind); else player.EnableEffect(kind, intensity, seconds);
        }
        /// <summary>A new strength for as long as it lasts anyway.</summary>
        private static void Change(StatusEffectBase effect, byte intensity)
        {
            var (left, total) = (effect.TimeLeft, effect.Duration);
            Change(effect, intensity, total);
            if (intensity != 0 && left != total) effect.TimeLeft = left;
        }
        private static void Change(StatusEffectBase effect, byte intensity, float seconds, bool longer)
        {
            longer &= seconds > 0;
#if V14
            // The game for 14.2.9 adds to both times.
            var left = longer ? effect.TimeLeft + seconds : 0;
#endif
            Change(effect, intensity, longer ? effect.Duration + seconds : seconds);
#if V14
            if (longer) effect.TimeLeft = left;
#endif
        }
        [Replace] static float get_TimeLeft(StatusEffectBase self) => Of(self, out var player, out var kind) ? player.GetEffectTimeLeft(kind) : 0;
        [Replace] static void set_TimeLeft(StatusEffectBase self, float value)
        {
            if (!Of(self, out var player, out var kind) || self.Duration == 0) return;
            if (value <= 0) Change(self, 0, 0);
            else Shared.Tell(Shared.Effect, player.Id, (byte)kind, value);
        }
        [Replace] static float get_Duration(StatusEffectBase self) => Of(self, out var player, out var kind) ? (float)Shared.Ask(Shared.Effect, player.Id, (byte)kind) : 0;
        [Replace] static void set_Intensity(StatusEffectBase self, byte value) => Change(self, value);
        [Replace] static void ForceIntensity(StatusEffectBase self, byte value) => Change(self, value);
        [Replace] static void ServerSetState(StatusEffectBase self, byte intensity, float duration, bool addDuration) => Change(self, intensity, duration, addDuration);
        [Replace] static void ServerChangeDuration(StatusEffectBase self, float duration, bool addDuration) => Change(self, self._intensity, duration, addDuration);
        [Replace] static void ServerDisable(StatusEffectBase self) => Change(self, 0, 0);
    }
    [On(typeof(PlayerEffectsController))]
    internal static class EffectsPatches
    {
        [Replace] static void DisableAllEffects(PlayerEffectsController self) => Of.To(self._hub)?.ClearEffects();
    }

    [On(typeof(NicknameSync))]
    internal static class NamePatches
    {
        [Replace] static void set_DisplayName(NicknameSync self, string value) { if (Of.To(self._hub) is P.Player player) player.DisplayName = value; }
        [Replace] static void set_CustomPlayerInfo(NicknameSync self, string value) { if (Of.To(self._hub) is P.Player player) player.CustomInfo = value; }
        [Replace] static void set_Network_customPlayerInfoString(NicknameSync self, string value) { if (Of.To(self._hub) is P.Player player) player.CustomInfo = value; }
        [Replace] static void set_Network_playerInfoToShow(NicknameSync self, PlayerInfoArea value) { if (Of.To(self._hub) is P.Player player) player.InfoArea = (P.InfoArea)(uint)value; }
        [Replace] static void set_ShownPlayerInfo(NicknameSync self, PlayerInfoArea value) { if (Of.To(self._hub) is P.Player player) player.InfoArea = (P.InfoArea)(uint)value; }
    }
    [On(typeof(ServerRoles))]
    internal static class BadgePatches
    {
        [Replace] static bool get_BypassMode(ServerRoles self) => Of.To(self._hub)?.BypassMode ?? false;
        [Replace] static void set_BypassMode(ServerRoles self, bool value) { if (Of.To(self._hub) is P.Player player) player.BypassMode = value; }
        [Replace] static bool get_IsInOverwatch(ServerRoles self) => Of.To(self._hub)?.Overwatch ?? false;
        [Replace] static void set_IsInOverwatch(ServerRoles self, bool value) { if (Of.To(self._hub) is P.Player player) player.Overwatch = value; }
        [Replace] static void SetText(ServerRoles self, string i) => Show(self, i, self._myColor);
        [Replace] static void SetColor(ServerRoles self, string i) => Show(self, self._myText, i);
        private static void Show(ServerRoles self, string text, string color)
        {
            if (Handlers.Quiet) return;
            (self._myText, self._myColor) = (text, color);
            Of.To(self._hub)?.SetBadge(text ?? "", string.IsNullOrEmpty(color) ? "default" : color);
        }
        [Replace] static bool TryHideTag(ServerRoles self) => Act.DoBool(Act.HideTag, w => w.UInt(self.netId));
        [Replace] static void RefreshLocalTag(ServerRoles self) => Act.Do(Act.ShowTag, w => { w.UInt(self.netId); w.Bool(false); });
        [Replace] static bool RefreshGlobalTag(ServerRoles self) => Act.DoBool(Act.ShowTag, w => { w.UInt(self.netId); w.Bool(true); });
        [Replace] static void SetGroup(ServerRoles self, UserGroup group, bool byAdmin, bool disp)
        {
            if (!(Of.To(self._hub) is P.Player player)) return;
            var name = Groups.Name(group);
            // The server has to know the group first.
            Groups.Look(true);
            self._group = group;
            player.Group = name;
        }
    }
    [On(typeof(SpectatableVisibilityManager))]
    internal static class SpectatePatches
    {
        [Replace] static bool IsHidden(ReferenceHub hub) => !(Of.To(hub)?.CanBeSpectated ?? true);
        [Replace] static void SetHidden(ReferenceHub hub, bool hidden) { if (Of.To(hub) is P.Player player) player.CanBeSpectated = !hidden; }
    }
    [On(typeof(DisarmedPlayers))]
    internal static class CuffPatches
    {
        [Replace] static bool IsDisarmed(Inventory inv) => Of.To(inv._hub)?.IsCuffed ?? false;
        [Replace] static void SetDisarmedStatus(Inventory inv, Inventory disarmer)
        {
            if (!(Of.To(inv._hub) is P.Player player)) return;
            if (disarmer == null) player.Uncuff(); else player.Cuff(Of.To(disarmer._hub));
        }
    }
    [On(typeof(LabApi.Features.Wrappers.Player))]
    internal static class WrapperPatches
    {
        /// <summary>LabAPI writes into the list of the game and sends it to the players on its own.</summary>
        [Replace] static void set_DisarmedBy(LabApi.Features.Wrappers.Player self, LabApi.Features.Wrappers.Player value) => DisarmedPlayers.SetDisarmedStatus(self.Inventory, value?.Inventory);
        [Replace] static void set_IsDisarmed(LabApi.Features.Wrappers.Player self, bool value)
        {
            if (!(Of.To(self.ReferenceHub) is P.Player player)) return;
            if (value) player.Cuff(null); else player.Uncuff();
        }
        [Replace] static int get_ConnectionsCount() => Net.Everyone.Count;
        /// <summary>Plugins write into what LabAPI hands out.</summary>
        [Before] static void get_Ammo(LabApi.Features.Wrappers.Player self) => Game.Players.Handed(self.Inventory);
    }
    [On(typeof(PlayerRoles.Voice.VoiceModuleBase))]
    internal static class VoicePatches
    {
        private static double Ask(PlayerRoles.Voice.VoiceModuleBase self, byte what) => Of.To(self._owner) is P.Player player ? Shared.Ask(Shared.Person, player.Id, what) : 0;
        [Replace] static VoiceChatChannel get_CurrentChannel(PlayerRoles.Voice.VoiceModuleBase self) => (VoiceChatChannel)(byte)Ask(self, Stats.Channel);
        [Replace] static bool get_ServerIsSending(PlayerRoles.Voice.VoiceModuleBase self) => Ask(self, Stats.Speaks) != 0;
    }
    /// <summary>The format of a player's screen, for plugins that arrange texts on it.</summary>
    [On(typeof(AspectRatioSync))]
    internal static class ScreenPatches
    {
        [Replace] static float get_AspectRatio(AspectRatioSync self) => ReferenceHub.TryGetHubNetID(self.netId, out var hub) && Of.To(hub) is P.Player player && Shared.Ask(Shared.Person, player.Id, Stats.Screen) is var ratio && ratio >= 1 ? (float)ratio : 1;
        [Replace] static float get_XplusY(AspectRatioSync self) => self.XScreenEdge + AspectRatioSync.YScreenEdge;
    }
    [On(typeof(PlayerRoles.Voice.Intercom))]
    internal static class IntercomPatches
    {
        [Replace] static bool HasOverride(ReferenceHub hub) => Of.To(hub) is P.Player player && Shared.Ask(Shared.Person, player.Id, Stats.Everywhere) != 0;
        [Replace] static bool TrySetOverride(ReferenceHub ply, bool newState)
        {
            if (!PlayerRoles.Voice.Intercom._singletonSet || !(Of.To(ply) is P.Player player)) return false;
            if (!newState && !HasOverride(ply)) return false;
            Shared.Tell(Shared.Person, player.Id, Stats.Everywhere, newState ? 1 : 0);
            return true;
        }
    }
    [On(typeof(VoiceChatMutes))]
    internal static class MutePatches
    {
        [Replace] static VcMuteFlags GetFlags(ReferenceHub hub) => Of.To(hub) is P.Player player ? (player.IsMuted ? VcMuteFlags.LocalRegular : 0) | (player.IsIntercomMuted ? VcMuteFlags.LocalIntercom : 0) : VcMuteFlags.None;
        [Replace] static bool IsMuted(ReferenceHub hub, bool checkIntercom) => Of.To(hub) is P.Player player && (player.IsMuted || checkIntercom && player.IsIntercomMuted);
        [Replace] static void SetFlags(ReferenceHub hub, VcMuteFlags flags)
        {
            if (!(Of.To(hub) is P.Player player)) return;
            var (all, intercom) = ((flags & (VcMuteFlags.LocalRegular | VcMuteFlags.GlobalRegular)) != 0, (flags & (VcMuteFlags.LocalIntercom | VcMuteFlags.GlobalIntercom)) != 0);
            if (player.IsMuted != all) player.SetMuted(all);
            if (player.IsIntercomMuted != intercom) player.SetIntercomMuted(intercom);
        }
        [Replace] static void IssueLocalMute(string userId, bool intercom) => Lasting(userId, intercom, true);
        [Replace] static void RevokeLocalMute(string userId, bool intercom) => Lasting(userId, intercom, false);
        private static void Lasting(string userId, bool intercom, bool muted)
        {
            foreach (var hub in Players.Hubs.Values)
            {
                if (hub == null || hub.authManager.UserId != userId || !(Of.To(hub) is P.Player player)) continue;
                if (intercom) player.SetIntercomMuted(muted, true); else player.SetMuted(muted, true);
                return;
            }
            if (!string.IsNullOrEmpty(userId)) Act.Do(Act.MuteUser, w => { w.Text(userId); w.Bool(intercom); w.Bool(muted); });
        }
    }

    internal static class Punish
    {
        /// <summary>A player, or somebody with nothing but a name.</summary>
        private static void Who(P.Writer w, ICommandSender issuer)
        {
            var hub = (issuer as PlayerCommandSender)?.ReferenceHub;
            var player = hub == null || hub == Players.Host ? null : Of.To(hub);
            w.Bool(player is object);
            if (player is object) w.UInt(player.Id);
            var name = player is null && hub != Players.Host && !(issuer is ServerConsoleSender) ? issuer?.LogName : null;
            w.Bool(name != null);
            if (name != null) w.Text(name);
        }
        public static bool Kick(ReferenceHub target, ICommandSender issuer, string reason) =>
            Of.To(target) is P.Player player && Act.DoBool(Act.Kick, w => { w.UInt(player.Id); Who(w, issuer); w.Text(reason ?? ""); });
        public static bool Ban(ReferenceHub target, ICommandSender issuer, string reason, long duration) =>
            Of.To(target) is P.Player player && Act.DoBool(Act.Ban, w => { w.UInt(player.Id); Who(w, issuer); w.ULong((ulong)Math.Max(0, duration)); w.Text(reason ?? ""); });

        private static string text;
        private static long seconds;
        private static BanDetails details;
        private static BanHandler.BanType type;
        private static ICommandSender Sender(ReferenceHub issuer) => Server.Senders.Of(issuer == null || issuer == Players.Host ? null : Of.To(issuer));
        /// <summary>The questions of the server to the patches of plugins before it kicks or bans somebody. They can change the reason and the time.</summary>
        public static bool MayKick(ReferenceHub target, ReferenceHub issuer, ref string reason)
        {
            var before = reason;
            if (target == null || !Patched.Allows(nameof(BanPlayer.KickUser), () => BanPlayer.KickUser(target, Sender(issuer), before))) return target == null;
            if (Patched.Is(nameof(BanPlayer.KickUser))) reason = text;
            return true;
        }
        public static bool MayBan(ReferenceHub target, ReferenceHub issuer, ref string reason, ref long time)
        {
            var (before, long_) = (reason, time);
            if (target == null || !Patched.Allows(nameof(BanPlayer.BanUser), () => BanPlayer.BanUser(target, Sender(issuer), before, long_))) return target == null;
            if (Patched.Is(nameof(BanPlayer.BanUser))) (reason, time) = (text, seconds);
            return true;
        }
        public static bool MayIssue(ref BanDetails ban, ref BanHandler.BanType kind)
        {
            var (before, of) = (ban, kind);
            if (!Patched.Allows(nameof(BanHandler.IssueBan), () => BanHandler.IssueBan(before, of, false))) return false;
            if (Patched.Is(nameof(BanHandler.IssueBan))) (ban, kind) = (details, type);
            return true;
        }
        public static bool Asked(string reason) { if (!Patched.Asks(nameof(BanPlayer.KickUser))) return false; text = reason; return true; }
        public static bool Asked(string reason, long duration) { if (!Patched.Asks(nameof(BanPlayer.BanUser))) return false; (text, seconds) = (reason, duration); return true; }
        public static bool Asked(BanDetails ban, BanHandler.BanType kind) { if (!Patched.Asks(nameof(BanHandler.IssueBan))) return false; (details, type) = (ban, kind); return true; }
    }
    [On(typeof(BanPlayer))]
    internal static class PunishPatches
    {
        [Replace] static bool KickUser(ReferenceHub target, ICommandSender issuer, string reason) => Punish.Asked(reason) || Punish.Kick(target, issuer, reason);
        [Replace("BanUser")] static bool BanHub(ReferenceHub target, ICommandSender issuer, string reason, long duration) => BanPlayer.BanUser(new Footprint(target), issuer, reason, duration);
        [Replace("BanUser")] static bool BanPrint(Footprint target, ICommandSender issuer, string reason, long duration)
        {
            if (Punish.Asked(reason, duration)) return true;
            if (target.Hub != null) return duration == 0 ? BanPlayer.KickUser(target.Hub, issuer, reason) : Punish.Ban(target.Hub, issuer, reason, duration);
            if (string.IsNullOrEmpty(target.LogUserID)) return false;
            P.Server.BanUser(target.LogUserID, Math.Max(0, duration), reason ?? "");
            return true;
        }
    }
    [On(typeof(BanHandler))]
    internal static class BanPatches
    {
        [Replace] static void Init() { }
        [Replace("ValidateBans")] static void All() { }
        [Replace("ValidateBans")] static void Some(BanHandler.BanType banType) { }
        [Replace] static List<BanDetails> GetBans(BanHandler.BanType banType)
        {
            var bans = new List<BanDetails>();
            foreach (var ban in P.Server.Bans) if (Bans.Kind(ban.Kind) == banType) bans.Add(Bans.From(ban));
            return bans;
        }
        [Replace] static BanDetails GetBan(string id, BanHandler.BanType banType) => BanHandler.GetBans(banType).Find(b => b.Id == id);
        [Replace] static bool IssueBan(BanDetails ban, BanHandler.BanType banType, bool forced)
        {
            if (Punish.Asked(ban, banType)) return true;
            Act.Do(Act.IssueBan, w => { Bans.To(banType, ban).Write(w); w.Bool(forced); });
            return true;
        }
        [Replace] static void RemoveBan(string id, BanHandler.BanType banType, bool forced) => P.Server.Unban(banType == BanHandler.BanType.IP ? P.BanKind.Ip : P.BanKind.UserId, id);
    }
    [On(typeof(ServerConsole))]
    internal static class DisconnectPatches
    {
        [Replace("Disconnect")] static void ByObject(GameObject player, string message) { if (ReferenceHub.TryGetHub(player, out var hub)) Of.To(hub)?.Disconnect(message ?? ""); }
        [Replace("Disconnect")] static void ByConnection(NetworkConnection conn, string message) { if (ReferenceHub.TryGetHub(conn, out var hub)) Of.To(hub)?.Disconnect(message ?? ""); }
    }
}
