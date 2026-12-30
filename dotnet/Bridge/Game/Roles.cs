// The parts of a role: who has it, and where its parts find each other.
//
// In the game they look for that when they wake up, along with much that belongs to the server. The copies get it from here.
using System;
using System.Collections.Generic;
using System.Reflection;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.Subroutines;
using PlayerStatsSystem;
using VeloxSL.Bridge.Engine;
using UnityEngine;

namespace VeloxSL.Bridge.Game
{
    internal static class Roles
    {
        /// <summary>Gives a new role what its parts expect.</summary>
        public static void Prepare(PlayerRoleBase role, ReferenceHub hub)
        {
            if (role is FpcStandardRoleBase walking)
            {
                walking._hubTransform = hub.transform;
                walking._cameraTransform = hub.PlayerCameraReference;
            }
            if (role is IFpcRole fpc && fpc.FpcModule is FirstPersonMovementModule module)
            {
                module.Hub = hub;
                module.Role = role;
                module._transform = hub.transform;
                module.CharController = hub.GetComponent<CharacterController>();
                try
                {
                    module.Motor = module.NewMotor;
                    module.Noclip = module.NewNoclip;
                    module.MouseLook = module.NewMouseLook;
                    module.StateProcessor = module.NewStateProcessor;
                }
                catch (Exception e) { Copies.Once("module " + role.RoleTypeId, "The movement of " + role.RoleTypeId + " is not complete: " + e); }
                module.ModuleReady = true;
            }
            Connect(role, hub);
            Abilities.Begin(role);
        }

        /// <summary>What belongs into a field, by the role and its player.</summary>
        private delegate object Finder(PlayerRoleBase role, ReferenceHub hub);
        private static readonly Dictionary<Type, List<(FieldInfo, Finder)>> plans = new Dictionary<Type, List<(FieldInfo, Finder)>>();
        /// <summary>Items and effects look for the same in their owner.</summary>
        public static void Connect(Component thing, ReferenceHub hub) { if (hub.roleManager._anySet) Connect(thing, hub.roleManager._curRole, hub); }
        private static void Connect(PlayerRoleBase role, ReferenceHub hub) => Connect(role, role, hub);
        private static void Connect(Component thing, PlayerRoleBase role, ReferenceHub hub)
        {
            foreach (var part in thing.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (part == null) continue;
                if (!plans.TryGetValue(part.GetType(), out var plan)) plans[part.GetType()] = plan = Plan(part.GetType());
                foreach (var (field, find) in plan)
                {
                    if (field.GetValue(part) is object there && !(there is UnityEngine.Object gone && gone == null)) continue;
                    var found = find(role, hub);
                    if (found != null && field.FieldType.IsInstanceOfType(found)) field.SetValue(part, found);
                }
            }
        }
        private static List<(FieldInfo, Finder)> Plan(Type type)
        {
            var plan = new List<(FieldInfo, Finder)>();
            for (var t = type; t != null && t != typeof(MonoBehaviour) && Lives.IsGames(t); t = t.BaseType)
                foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var kind = field.FieldType;
                    // An automatic property keeps its value in "<Name>k__BackingField".
                    var name = field.Name.TrimStart('_', '<').ToLowerInvariant();
                    if (kind == typeof(ReferenceHub)) { if (name.StartsWith("owner") || name.StartsWith("hub")) plan.Add((field, (role, hub) => hub)); }
                    else if (kind == typeof(PlayerRoleBase)) { if (name.StartsWith("role")) plan.Add((field, (role, hub) => role)); }
                    else if (typeof(PlayerRoleBase).IsAssignableFrom(kind)) { if (!name.StartsWith("last") && !name.StartsWith("prev")) plan.Add((field, (role, hub) => role)); }
                    else if (typeof(SubroutineBase).IsAssignableFrom(kind)) plan.Add((field, (role, hub) => Array.Find((role as ISubroutinedRole)?.SubroutineModule?.AllSubroutines ?? new SubroutineBase[0], kind.IsInstanceOfType)));
                    else if (typeof(FirstPersonMovementModule).IsAssignableFrom(kind)) plan.Add((field, (role, hub) => (role as IFpcRole)?.FpcModule));
                    else if (typeof(StatBase).IsAssignableFrom(kind)) plan.Add((field, (role, hub) => Array.Find(hub.playerStats.StatModules, kind.IsInstanceOfType)));
                    else if (typeof(CustomPlayerEffects.StatusEffectBase).IsAssignableFrom(kind)) plan.Add((field, (role, hub) => Array.Find(hub.playerEffectsController.AllEffects ?? new CustomPlayerEffects.StatusEffectBase[0], kind.IsInstanceOfType)));
                    else if (typeof(PlayerRoles.Voice.VoiceModuleBase).IsAssignableFrom(kind)) plan.Add((field, (role, hub) => (role as PlayerRoles.Voice.IVoiceRole)?.VoiceModule));
                }
            return plan;
        }
    }
}
