// The models of players.
//
// The server has none: it knows where hitboxes are without them. In the game they are there on the server, too, and outlines hang on them, so one is made when somebody
// asks for it.
using System;
using System.Collections.Generic;
#if !V14
using Effects.Outlines;
#endif
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.Thirdperson;
using PlayerRoles.FirstPersonControl.Thirdperson.Subcontrollers;
using VeloxSL.Bridge.Engine;
using UnityEngine;

namespace VeloxSL.Bridge.Game
{
    internal static class Models
    {
        private static readonly Dictionary<CharacterModel, Action<ReferenceHub>> made = new Dictionary<CharacterModel, Action<ReferenceHub>>(ReferenceComparer.Instance);
        private static bool looking;
        /// <summary>A component whose own code did not run.</summary>
        private static T Quiet<T>(Body body) where T : Component
        {
            var part = World.New<T>();
            World.Attach(body, part);
            World.Construct(part, typeof(T));
            return part;
        }
        private static CharacterModel Make(FirstPersonMovementModule module, ReferenceHub hub)
        {
            var body = World.NewBody("Model");
            var place = ((GameObject)body.Managed).transform;
            place.SetParent(module.transform, false);
            var model = Quiet<CharacterModel>(body);
            model.OwnerHub = hub;
#if V14
            model._ownerTr = hub.transform;
#else
            model.OwnerTr = hub.transform;
            model.AllSubcontrollers = new IModelSubcontroller[0];
#endif
            model.LastRole = module.Role as IFpcRole;
            model.CachedTransform = place;
            model.Hardpoints = new ModelReferencePoint[0];
            model._renderers = new Renderer[0];
            model._hitboxesCache = new HitboxIdentity[3];
            for (var i = 0; i < 3; i++)
            {
                var box = World.NewBody(((HitboxType)i).ToString());
                var at = ((GameObject)box.Managed).transform;
                at.SetParent(place, false);
                // Seen from the middle of the body.
                at.localPosition = Vector3.up * (i == (int)HitboxType.Headshot ? 0.75f : i == (int)HitboxType.Limb ? -0.6f : 0);
                var hitbox = model._hitboxesCache[i] = Quiet<HitboxIdentity>(box);
                hitbox.CharacterModel = model;
                hitbox.TargetColliders = new Collider[0];
                hitbox._dmgMultiplier = (HitboxType)i;
                hitbox.Type = RefpointType.Hitbox;
                HitboxIdentity.Instances.Add(hitbox);
            }
#if V14
            made[model] = null;
#else
            var outlines = model.OutlineController = Quiet<OutlineEffectController>(body);
            outlines.RegisterRenderers(model._renderers);
            OutlineEffectController.AllControllersById.Remove(hub.netId);
            outlines.Target = hub;
            // Who gets a new role later has to see them, too.
            Action<ReferenceHub> later = other => { if (outlines != null && outlines._activeOutlines.Count > 0) outlines.OnServerRoleSetFinalize(other); };
            PlayerRoleManager.OnServerRoleSetFinalize += later;
            made[model] = later;
#endif
            return model;
        }
        /// <summary>A role is over, and whatever hung on its model with it.</summary>
        public static void Gone(PlayerRoleBase role)
        {
            if (made.Count == 0 || !(role is IFpcRole fpc) || fpc.FpcModule == null) return;
            looking = true;
            var model = fpc.FpcModule.CharacterModelInstance;
            looking = false;
            if (model is null || !made.TryGetValue(model, out var later)) return;
            made.Remove(model);
            foreach (var hitbox in model._hitboxesCache) HitboxIdentity.Instances.Remove(hitbox);
#if !V14
            PlayerRoleManager.OnServerRoleSetFinalize -= later;
            var outlines = model.OutlineController;
            OutlineEffectController.ActiveControllers.Remove(outlines);
            foreach (var pair in new List<KeyValuePair<uint, OutlineEffectController>>(OutlineEffectController.AllControllersById))
                if (ReferenceEquals(pair.Value, outlines)) OutlineEffectController.AllControllersById.Remove(pair.Key);
#endif
        }
        /// <summary>The part of somebody's body a hit counts for.</summary>
        public static HitboxIdentity Hitbox(ReferenceHub hub, HitboxType kind) =>
            hub != null && hub.roleManager.CurrentRole is IFpcRole role && role.FpcModule.CharacterModelInstance is CharacterModel model && model != null ? model.Hitboxes[Math.Min((int)kind, 2)] : null;

        [On(typeof(FirstPersonMovementModule))]
        internal static class ModelPatches
        {
            [Before] static void get_CharacterModelInstance(FirstPersonMovementModule self)
            {
                // Those of templates belong to nobody.
                if (looking || self.Hub == null) return;
                looking = true;
                try { if (self.CharacterModelInstance == null) self.CharacterModelInstance = Make(self, self.Hub); }
                finally { looking = false; }
            }
        }
    }
}
