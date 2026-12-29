// Damage, which plugins see as the objects of the game that describe it.
using System;
using InventorySystem.Items.Firearms;
using Mirror;
using Patina;
using ItemType = InventorySystem.Items.ItemType;
using RoleTypeId = PlayerRoles.RoleTypeId;
using PlayerStatsSystem;
using VeloxSL.Bridge.Game;

namespace VeloxSL.Bridge.Events
{
    internal static unsafe class Damages
    {
        /// <summary>The damage the server is just asking or telling about.</summary>
        public static DamageHandlerBase Read(byte[] extra, Damage known)
        {
            if (extra == null) return known == null ? null : new CustomReasonDamageHandler(known.Reason ?? "", known.Amount);
            fixed (byte* data = extra)
            {
                var r = new Reader(data, extra.Length);
                var handler = Read(ref r);
                // Plugins of VeloxSL itself were asked first, and may have changed it.
                if (known != null && handler is StandardDamageHandler standard) standard.Damage = known.Amount;
                return handler;
            }
        }
        private static DamageHandlerBase Read(ref Reader r)
        {
            var damage = r.Float(); var hitbox = r.Byte(); var velocity = r.Vector3(); var health = r.Float(); var ahp = r.Float(); var hume = r.Float();
            var friendly = r.Bool(); var suicide = r.Bool(); var forced = r.Bool(); var what = r.Byte(); var way = r.Vector3();
            var print = new Footprinting.Footprint();
            if (r.Bool())
            {
                var id = r.UInt(); var role = (RoleTypeId)(sbyte)r.Byte(); var life = r.UInt(); var unit = r.Byte(); var name = r.Bool() ? r.Text() : null;
                var hub = Copies.Hub(id);
                print = new Footprinting.Footprint(hub);
                print.NetId = id;
                print.Role = role;
                print.LifeIdentifier = (int)life;
                print.Unit = unit;
                if (name != null) print.Nickname = name;
            }
            var bytes = r.Bytes();
            var handler = new NetworkReader(new ArraySegment<byte>(bytes)).ReadDamageHandler();
            if (handler is StandardDamageHandler standard)
            {
                standard.Damage = damage;
                standard.Hitbox = (HitboxType)hitbox;
                standard.StartVelocity = velocity;
                standard.DealtHealthDamage = health;
                standard.AbsorbedAhpDamage = ahp;
                standard.AbsorbedHumeDamage = hume;
            }
            if (handler is AttackerDamageHandler attacked)
            {
                attacked.Attacker = print;
                attacked.IsFriendlyFire = friendly;
                attacked.IsSuicide = suicide;
                attacked.ForceFullFriendlyFire = forced;
            }
            // What the game's own objects know without telling anybody.
            switch (handler)
            {
                case FirearmDamageHandler shot: shot.Firearm = Weapon(print.Hub, shot.WeaponType); shot._penetration = way.x; break;
                case ExplosionDamageHandler explosion:
                    explosion.ExplosionType = (ExplosionType)what;
                    explosion._force = way;
                    explosion._serverLogsText = DeathTranslations.Explosion.LogLabel + " caused by " + print.Nickname;
                    break;
                case Scp018DamageHandler ball: ball._ballImpactVelocity = way; ball._serverLogsText = "SCP-018 thrown by: " + print.Nickname; break;
                case MicroHidDamageHandler micro:
                    micro._serverLogsText = micro.PreventRagdollSpawn ? "MicroHID overcharge" : "Deep fried by " + print.Nickname + " with " + DeathTranslations.MicroHID.LogLabel + " using " + micro.FiringMode;
                    break;
                case Scp096DamageHandler rage: rage._attackType = (Scp096DamageHandler.AttackType)what; break;
                case JailbirdDamageHandler bird: bird._moveDirection = way; break;
                case InventorySystem.Items.Scp1509.Scp1509DamageHandler blade: blade._moveDirection = way; break;
            }
            return handler;
        }
        /// <summary>The weapon of this kind somebody shoots with. If it is gone already, the one everybody knows.</summary>
        private static Firearm Weapon(ReferenceHub hub, ItemType kind)
        {
            if (hub != null)
            {
                if (hub.inventory.CurInstance is Firearm held && held != null && held.ItemTypeId == kind) return held;
                foreach (var item in hub.inventory.UserInventory.Items.Values) if (item is Firearm other && other != null && other.ItemTypeId == kind) return other;
            }
            return InventorySystem.InventoryItemLoader.TryGetItem<Firearm>(kind, out var template) ? template : null;
        }
        /// <summary>Damage a plugin made, for the server.</summary>
        public static void Write(Writer w, DamageHandlerBase handler)
        {
            var standard = handler as StandardDamageHandler;
            var from = (handler as AttackerDamageHandler)?.Attacker ?? default;
            w.Float(standard?.Damage ?? 0);
            w.Byte((byte)(standard?.Hitbox ?? HitboxType.Body));
            var attacker = from.IsSet && from.NetId != 0;
            w.Bool(attacker);
            if (attacker) w.UInt(from.NetId);
            w.Float(handler is FirearmDamageHandler firearm ? firearm._penetration : 0);
            w.Byte(handler is ExplosionDamageHandler blast ? (byte)blast.ExplosionType : handler is Scp096DamageHandler rage ? (byte)rage._attackType : (byte)0);
            w.Vector3(handler is ExplosionDamageHandler explosion ? explosion._force : handler is Scp018DamageHandler ball ? ball._ballImpactVelocity : handler is JailbirdDamageHandler bird ? bird._moveDirection : UnityEngine.Vector3.zero);
            if (!DamageHandlers.IdsByTypeHash.ContainsKey(Extensions.GetStableHashCode(handler.GetType().FullName)))
                // A plugin's own kind of damage: what others see of it is a text.
                handler = new CustomReasonDamageHandler(handler.DeathScreenText ?? "", standard?.Damage ?? 0);
            var data = new NetworkWriter();
            data.WriteDamageHandler(handler);
            var bytes = data.ToArraySegment();
            w.Bytes(bytes.Array, bytes.Offset, bytes.Count);
        }
        /// <summary>How much is left of it after plugins changed it.</summary>
        public static float Amount(DamageHandlerBase handler, float before) => handler is StandardDamageHandler standard ? standard.Damage : before;
    }
}
