//! Objects LabAPI plugins make: pickups, toys, and others only they know.
use crate::{
    inventory::pickups::{quaternion, Extra, Info},
    layout::geometry::Pose,
    plugins::{finite, point},
    world::{Behaviour, Component},
    World,
};
use sl_core::{ComponentMeta, Identity, Server};
use sl_mirror::{NetworkReader, NetworkWriter};
use sl_plugin::{math::Quat, types::ItemType};

/// A component the server has no code for. The clients get what the plugin writes.
struct Foreign {
    state: Vec<u8>,
    /// What changed since the clients got the state.
    news: std::cell::RefCell<Vec<u8>>,
}
impl Behaviour for Foreign {
    /// Both parts are in what the plugin wrote.
    fn serialize_objects(&self, _w: &mut NetworkWriter, _initial: bool) -> sl_mirror::Result<()> {
        Ok(())
    }
    fn serialize(&self, w: &mut NetworkWriter, initial: bool, _dirty: u64) -> sl_mirror::Result<()> {
        if initial {
            w.write_bytes(&self.state);
        } else {
            w.write_bytes(&std::mem::take(&mut *self.news.borrow_mut()));
        }
        Ok(())
    }
}

/// The name of objects only plugins know.
const FOREIGN: &str = "Object of a plugin";
/// How many seconds clients are without an object that comes back under its old number.
const RETURN: f64 = 1.;

/// An object of the map that the clients get again.
pub(super) struct Returning {
    id: u32,
    at: f64,
}

/// Where an object is: position, rotation and scale.
pub(super) type Place = ([f32; 3], [f32; 4], [f32; 3]);
/// What there is to know about a pickup: kind, serial, weight, flags and the rounds in an ammo box.
type Thing = (i8, u16, f32, u8, Option<u16>);

fn pose((position, rotation, _): Place) -> Pose {
    Pose::from_parts(point(position.into()).into(), quaternion(turn(rotation)))
}
pub(super) fn turn(rotation: [f32; 4]) -> [f32; 4] {
    crate::plugins::turn(Quat::from(rotation))
}
pub(super) fn size((.., scale): Place) -> [f32; 3] {
    scale.map(|v| finite(v).clamp(-1e5, 1e5))
}

impl World {
    /// Spawns an object under a number reserved for it.
    /// `waypoint`: the object is one positions are relative to.
    #[allow(clippy::too_many_arguments)]
    pub(super) fn lab_spawn(&mut self, srv: &mut Server, id: u32, asset: u32, place: Place, states: &[(u8, &[u8])], thing: Option<Thing>, waypoint: bool) -> bool {
        if !srv.use_net_id(Some(id)) {
            return false;
        }
        let spawned = if let Some((kind, serial, weight, flags, ammo)) = thing {
            let info = Info { kind: ItemType::from_i32(kind.into()).unwrap_or(ItemType::None), serial, weight: finite(weight).max(0.), flags };
            srv.use_scale(Some(size(place)));
            let net = self.spawn_pickup(srv, info, point(place.0.into()), turn(place.1), |extra| {
                if let (Extra::Ammo(rounds), Some(ammo)) = (extra, ammo) {
                    *rounds = ammo;
                }
            });
            srv.use_scale(None);
            net
        } else if Self::is_toy(asset) {
            let state = states.first().map_or(&[][..], |s| s.1);
            self.spawn_given_toy(srv, asset, state, pose(place), size(place))
        } else if Self::is_hazard(asset) {
            self.spawn_given_hazard(srv, asset, point(place.0.into()), turn(place.1), states.first().map_or(&[][..], |s| s.1))
        } else {
            // Doors, lockers and workstations work like those of the map.
            let known = self.add_to_map(srv, id, asset, pose(place), size(place), states);
            known.or_else(|| Some(self.spawn_foreign(srv, asset, place, states)))
        };
        srv.use_net_id(None);
        if spawned.is_some() && waypoint {
            self.layout.add_net_waypoint(id, point(place.0.into()));
        }
        spawned.is_some()
    }
    fn spawn_foreign(&mut self, srv: &mut Server, asset: u32, place: Place, states: &[(u8, &[u8])]) -> u32 {
        let plain = ComponentMeta { client_to_server: false, owner_only: false, sync_interval: 0. };
        let mut meta = crate::death::prefab_meta(asset).map(|m| m.0).unwrap_or_default();
        meta.resize(states.len(), plain);
        let components = states.iter().map(|(_, state)| Component::new(Foreign { state: state.to_vec(), news: Default::default() }));
        self.layout.pending = Some(components.collect());
        let mut identity = Identity::new(asset, 0, meta).with_transform(point(place.0.into()), turn(place.1)).named(FOREIGN);
        identity.scale = size(place);
        srv.spawn(identity, None, self)
    }
    /// Takes over a component plugins wrote to: all of it, and what is new. False if the server decides on its own what is in it.
    pub(super) fn lab_state(&mut self, srv: &mut Server, id: u32, component: u8, place: Place, state: &[u8], news: &[u8]) -> bool {
        if component == 0 && self.toy(id).is_some() {
            return self.change_given_toy(srv, id, state, pose(place), size(place));
        }
        if self.give_scene_config(id, component.into(), state) || component == 0 && self.change_hazard(id, state) {
            return true;
        }
        if self.get::<Foreign>(id, component.into()).is_none() {
            return self.take_fields(id, component.into(), news).unwrap_or(false);
        }
        let foreign = self.edit::<Foreign>(id, component.into(), 1);
        foreign.state = state.to_vec();
        // Two changes in one frame are two pieces of news, and only the last one counts for a field that is in both.
        *foreign.news.get_mut() = news.to_vec();
        true
    }
    /// Fields of the server's own objects that nothing here depends on. The clients see what a plugin writes into them, as in the original.
    fn take_fields(&mut self, id: u32, component: usize, news: &[u8]) -> sl_mirror::Result<bool> {
        use crate::state::{EncryptedChannelManager, Inventory, ReferenceHub};
        // What somebody holds, who they are and what their messages are signed with is more than a field.
        let more = self.get::<Inventory>(id, component).is_some() || self.get::<ReferenceHub>(id, component).is_some() || self.get::<EncryptedChannelManager>(id, component).is_some();
        if more {
            return Ok(false);
        }
        let mut r = NetworkReader::new(news);
        // None of them has lists.
        if r.read_u64()? != 0 {
            return Ok(false);
        }
        self.update_component(id, component, &mut r)
    }
    /// Removes an object of any kind.
    pub(super) fn lab_destroy(&mut self, srv: &mut Server, id: u32) -> bool {
        if self.destroy_dummy(srv, id) {
            return true;
        }
        if self.belongs_to_nobody(srv, id) {
            return false;
        }
        self.plugins.lab.returning.retain(|r| r.id != id);
        if self.take_from_map(srv, id) {
        } else if self.inventory.pickups.bodies.contains_key(&id) {
            self.destroy_pickup(srv, id);
        } else if self.remove_hazard(srv, id) {
        } else if self.is_loose(srv, id) || self.deaths.ragdolls.contains_key(&id) {
            srv.destroy(id, self);
        } else {
            // The server goes on with what belongs to the map. Nobody sees it anymore, and it is in nobody's way.
            srv.hide(id);
            srv.let_go(id);
            self.layout.scene.clear(id);
            self.layout.remove_net_waypoint(id);
            for pickup in self.inventory.lockers.empty(id) {
                self.destroy_pickup(srv, pickup);
            }
        }
        true
    }
    /// Players and the server itself cannot be removed, and neither can what is not there.
    fn belongs_to_nobody(&self, srv: &Server, id: u32) -> bool {
        self.sessions.contains_key(&id) || self.host == Some(id) || srv.identity(id).is_none()
    }
    /// Whether nothing on the server depends on an object: toys and what plugins made.
    fn is_loose(&self, srv: &Server, id: u32) -> bool {
        self.toy(id).is_some() || srv.identity(id).is_some_and(|i| i.name == FOREIGN)
    }
    /// NetworkServer.UnSpawn: the clients lose an object, and the plugin keeps it.
    pub(super) fn lab_unspawn(&mut self, srv: &mut Server, id: u32) -> bool {
        if self.belongs_to_nobody(srv, id) {
            return false;
        }
        self.plugins.lab.returning.retain(|r| r.id != id);
        if self.take_from_map(srv, id) {
            return true;
        }
        if self.is_loose(srv, id) || self.remove_hazard(srv, id) {
            // If the plugin spawns it again, it brings all there is to know.
            if srv.identity(id).is_some() {
                srv.destroy(id, self);
            }
            return true;
        }
        if self.layout.remove_net_waypoint(id) {
            self.plugins.lab.waypoints_away.push(id);
        }
        srv.hide(id)
    }
    /// NetworkServer.Spawn of something of the server's own that a plugin took from the clients: they get it again where it is now.
    pub(super) fn lab_respawn(&mut self, srv: &mut Server, id: u32, new: u32, place: Place) -> bool {
        if !srv.identity(id).is_some_and(|i| i.is_away()) {
            return false;
        }
        let (at, facing) = (point(place.0.into()), turn(place.1));
        let identity = srv.identity_mut(id).expect("it is there");
        (identity.position, identity.rotation, identity.scale) = (at, facing, size(place));
        // The copy in .NET missed what happened to it in the meantime.
        self.plugins.lab.seen.states.remove(&id);
        if self.inventory.pickups.bodies.contains_key(&id) || self.deaths.ragdolls.contains_key(&id) {
            if !srv.use_net_id(Some(new)) {
                return false;
            }
            srv.use_net_id(None);
            self.renumber(srv, id, new);
            if let Some(body) = self.inventory.pickups.bodies.get_mut(&new) {
                (body.position, body.rotation, body.sleeping) = (at.into(), quaternion(facing), false);
            }
            return srv.show(new, self);
        }
        // Too many parts of the server know these by their number. A client that lost one under the same number a moment ago
        // would lose the new one with it.
        self.plugins.lab.returning.push(Returning { id, at: srv.local_time() + RETURN });
        true
    }
    /// A pickup or a ragdoll goes on under another number.
    fn renumber(&mut self, srv: &mut Server, old: u32, new: u32) {
        if !srv.renumber(old, new) {
            return;
        }
        self.renumber_components(old, new);
        if let Some(body) = self.inventory.pickups.bodies.remove(&old) {
            self.inventory.pickups.bodies.insert(new, body);
        }
        if let Some(data) = self.deaths.ragdolls.remove(&old) {
            self.deaths.ragdolls.insert(new, data);
        }
        self.deaths.rigs.renumber(old, new);
        self.inventory.renumber(old, new);
    }
    /// The clients have lost these for long enough.
    pub(super) fn lab_returns(&mut self, srv: &mut Server) {
        let now = srv.local_time();
        while let Some(i) = self.plugins.lab.returning.iter().position(|r| r.at <= now) {
            let Returning { id, .. } = self.plugins.lab.returning.remove(i);
            let place = srv.identity(id).map(|i| i.position);
            let waypoints = &mut self.plugins.lab.waypoints_away;
            if let (Some(place), Some(i)) = (place, waypoints.iter().position(|w| *w == id)) {
                waypoints.swap_remove(i);
                self.layout.add_net_waypoint(id, place);
            }
            srv.show(id, self);
        }
    }
}
