//! The physics queries of the engine, answered with the shapes the server has.
use crate::{
    layout::geometry::{Pose, Scene},
    plugins::{
        facility::{normal_of, ray_hit},
        finite, point,
    },
    World,
};
use rapier3d::{
    parry::query::{cast_shapes, intersection_test, ShapeCastOptions},
    prelude::{Capsule, ColliderHandle, Shape, SharedShape, Vector},
};
use sl_core::Server;
use sl_plugin::{
    api::{RayHit, Target},
    math::Vec3,
};

/// From, direction, distance, layers, whether triggers count, and whether all hits count instead of the nearest one.
pub(super) type Ray = (Vec3, Vec3, f32, u32, bool, bool);
/// A shape of a plugin.
#[derive(serde::Deserialize)]
pub(super) enum Form {
    /// A ball, or a capsule from one point to the other.
    Round(Vec3, Vec3, f32),
    /// The middle, half of the size and the rotation of a box.
    Box(Vec3, Vec3, [f32; 4]),
}
impl Form {
    fn posed(&self) -> (SharedShape, Pose) {
        // Whatever plugins say about sizes, the world is not larger.
        let size = |v: f32| finite(v).clamp(1e-4, 10_000.);
        match *self {
            Self::Round(a, b, radius) => {
                let (a, b) = (Vector::from(point(a)), Vector::from(point(b)));
                let (middle, half) = ((a + b) / 2., (b - a) / 2.);
                let at = Pose::from_parts(middle.into(), rapier3d::math::Rotation::identity());
                let shape = if half.norm() < 1e-4 { SharedShape::ball(size(radius)) } else { SharedShape::capsule((-half).into(), half.into(), size(radius)) };
                (shape, at)
            }
            Self::Box(middle, half, [x, y, z, w]) => {
                let turned = rapier3d::na::Quaternion::new(finite(w), finite(x), finite(y), finite(z));
                let turned = rapier3d::na::UnitQuaternion::try_new(turned, 1e-6).unwrap_or_default();
                (SharedShape::cuboid(size(half.x), size(half.y), size(half.z)), Pose::from_parts(point(middle).into(), turned))
            }
        }
    }
}
/// A shape, layers, and whether triggers count.
pub(super) type Overlap = (Form, u32, bool);
/// A shape, its way, how far, layers, whether triggers count, and whether everything counts instead of the first thing.
pub(super) type Sweep = (Form, Vec3, f32, u32, bool, bool);
/// What was hit (0 the map, 1 a player, 2 a pickup, 3 a door, 4 a window, 5 a chamber of a locker, 6 a lift, 7 another networked
/// object, 8 what a door hangs in, 9 a button of a door), its number, where, the surface and the distance.
pub(super) type Hit = (u8, u32, Vec3, Vec3, f32);

/// Whether a ray meets pickups, and players.
fn moving(mask: u32) -> (bool, bool) {
    let has = |layer: u32| mask & 1 << layer != 0;
    (has(20), has(8) || has(13))
}

impl World {
    /// What plugins know something by that was hit, with the collider of the map.
    fn lab_number(&self, target: Target, collider: Option<ColliderHandle>) -> (u8, u32) {
        let scene = &self.layout.scene;
        match target {
            Target::Player(p) => (1, p.0),
            Target::Pickup(p) => (2, p.0),
            Target::Door(d) => {
                // A checkpoint consists of doors.
                let own = collider.and_then(|c| scene.door_view(c)).and_then(|(net, component)| self.doors.find_view(net, component));
                // The boxes of a door are its own colliders. The other parts only belong to it.
                let part = collider.is_some_and(|c| !scene.boxed(c) && scene.leaf_view(c).is_none());
                (if part { 8 } else { 3 }, own.map_or(d.0, |d| d as u32))
            }
            Target::DoorButton(d) => (9, d.0),
            Target::Window(w) => (4, w.0),
            Target::Locker { locker, chamber, .. } => (5, locker.0 | chamber << 24),
            Target::ElevatorPanel(e) => (6, e.0),
            _ => collider.and_then(|c| scene.object(c)).map_or((0, 0), |net| (7, net)),
        }
    }
    pub(super) fn lab_ray(&self, srv: &Server, (from, direction, distance, mask, triggers, all): Ray) -> Vec<Hit> {
        let (pickups, players) = moving(mask);
        let distance = finite(distance).clamp(0., 10_000.);
        let wanted = [mask, if triggers { mask } else { 0 }];
        let hit = |(target, collider, hit): (Target, Option<ColliderHandle>, RayHit)| {
            let (kind, number) = self.lab_number(target, collider);
            (kind, number, hit.position, hit.normal, hit.distance)
        };
        if !all {
            let map = |scene: &Scene, from: [f32; 3], motion| if mask != 0 { scene.raycast_layers(from, motion, wanted, false).pop() } else { None };
            return self.target_among(srv, from, direction, distance, None, map, (pickups, players)).map(hit).into_iter().collect();
        }
        let Some(along) = Vector::from(point(direction)).try_normalize(1e-6) else { return Vec::new() };
        let ray = rapier3d::prelude::Ray::new(point(from).into(), along);
        let scene = &self.layout.scene;
        // The map, and everybody and everything on the way.
        let touches = if mask != 0 { scene.raycast_layers(point(from), along * distance, wanted, true) } else { Vec::new() };
        let mut hits: Vec<Hit> = touches.iter().map(|t| hit((self.target_of_collider(t.collider), Some(t.collider), ray_hit(&ray, t.distance, normal_of(scene, &ray, t))))).collect();
        self.along(srv, &ray, distance, (pickups, players), &mut hits);
        hits.sort_by(|a, b| a.4.total_cmp(&b.4));
        hits
    }
    fn along(&self, srv: &Server, ray: &rapier3d::prelude::Ray, distance: f32, (pickups, players): (bool, bool), hits: &mut Vec<Hit>) {
        let at = |d: f32| Vec3::from(<[f32; 3]>::from(ray.point_at(d).coords));
        if players {
            for &id in self.sessions.keys() {
                let Some(position) = srv.identity(id).map(|i| i.position.into()) else { continue };
                if let Some((d, _)) = self.hitboxes(id, position).and_then(|boxes| boxes.raycast(ray.origin.coords, ray.dir, distance)) {
                    hits.push((1, id, at(d), Vec3::from(<[f32; 3]>::from(-ray.dir)), d));
                }
            }
        }
        if pickups {
            for (&net, body) in self.inventory.pickups.bodies.iter().filter(|(&net, _)| !self.scp244_model_destroyed(net)) {
                if let Some((d, normal)) = body.raycast(ray, distance) {
                    hits.push((2, net, at(d), Vec3::from(<[f32; 3]>::from(normal)), d));
                }
            }
        }
    }
    /// What the watched pickups hit since the last time: which one, what it hit, where, and how fast.
    pub(super) fn lab_hits(&mut self) -> Vec<(u32, u8, u32, Vec3, Vec3)> {
        let mut watched = std::mem::take(&mut self.plugins.lab.watched);
        let mut all = Vec::new();
        watched.retain(|net| {
            let Some(body) = self.inventory.pickups.bodies.get_mut(net) else { return false };
            for (other, velocity, at) in std::mem::take(body.hits.get_or_insert_default()) {
                let (kind, id) = match other {
                    sl_physics::Other::Static(collider) => self.lab_number(self.target_of_collider(collider), Some(collider)),
                    sl_physics::Other::Body(id) => (2, id),
                };
                all.push((*net, kind, id, Vec3::from(<[f32; 3]>::from(at)), Vec3::from(<[f32; 3]>::from(velocity))));
            }
            true
        });
        self.plugins.lab.watched = watched;
        all
    }
    /// The body of a player, as wide and as tall as it walks.
    fn lab_body(&self, srv: &Server, id: u32) -> Option<(Capsule, Pose)> {
        let (half, radius, ..) = self.motor_capsule(id)?;
        let [x, y, z] = srv.identity(id)?.position;
        Some((Capsule::new_y((half - radius).max(0.), radius), Pose::translation(x, y, z)))
    }
    /// What overlaps a shape. 0 is a part of the map that has no number.
    pub(super) fn lab_overlap(&self, srv: &Server, (form, mask, triggers): Overlap) -> Vec<(u8, u32)> {
        let (pickups, players) = moving(mask);
        let (shape, at) = form.posed();
        let scene = &self.layout.scene;
        let mut found: Vec<_> = scene.overlapping(&at, &*shape, [mask, if triggers { mask } else { 0 }]).into_iter().map(|c| self.lab_number(self.target_of_collider(c), Some(c))).collect();
        if players {
            let touches = |id: u32| self.lab_body(srv, id).is_some_and(|(body, on)| intersection_test(&at, &*shape, &on, &body).unwrap_or(false));
            found.extend(self.sessions.keys().filter(|&&id| touches(id)).map(|&id| (1, id)));
        }
        if pickups {
            let bodies = self.inventory.pickups.bodies.iter().filter(|(&net, body)| !self.scp244_model_destroyed(net) && body.parts_at().any(|(part, on)| intersection_test(&at, &*shape, &on, &*part).unwrap_or(false)));
            found.extend(bodies.map(|(&net, _)| (2, net)));
        }
        found.sort_unstable();
        found.dedup();
        found
    }
    /// What a shape meets on its way.
    pub(super) fn lab_sweep(&self, srv: &Server, (form, direction, distance, mask, triggers, all): Sweep) -> Vec<Hit> {
        let (pickups, players) = moving(mask);
        let distance = finite(distance).clamp(0., 10_000.);
        let Some(way) = Vector::from(point(direction)).try_normalize(1e-6) else { return Vec::new() };
        let (shape, at) = form.posed();
        let options = ShapeCastOptions::with_max_time_of_impact(distance);
        // How far, where and against what.
        let meets = |other: &dyn Shape, on: &Pose| {
            let hit = cast_shapes(&at, &way, &*shape, on, &Vector::zeros(), other, options).ok()??;
            if hit.time_of_impact > 0. {
                return Some((hit.time_of_impact, (on * hit.witness2).coords, on * *hit.normal2));
            }
            // What it touches at the start only counts for those who want everything.
            all.then(|| (0., Vector::zeros(), -way))
        };
        let scene = &self.layout.scene;
        let mut hits: Vec<Hit> = Vec::new();
        let mut hit = |(kind, number): (u8, u32), (far, place, normal): (f32, Vector<f32>, Vector<f32>)| hits.push((kind, number, Vec3::from(<[f32; 3]>::from(place)), Vec3::from(<[f32; 3]>::from(normal)), far));
        for c in scene.along(&at, &*shape, way * distance, [mask, if triggers { mask } else { 0 }]) {
            let collider = &scene.colliders[c];
            if let Some(met) = meets(collider.shape(), collider.position()) {
                hit(self.lab_number(self.target_of_collider(c), Some(c)), met);
            }
        }
        if players {
            for &id in self.sessions.keys() {
                if let Some(met) = self.lab_body(srv, id).and_then(|(body, on)| meets(&body, &on)) {
                    hit((1, id), met);
                }
            }
        }
        if pickups {
            for (&net, body) in self.inventory.pickups.bodies.iter().filter(|(&net, _)| !self.scp244_model_destroyed(net)) {
                if let Some(met) = body.parts_at().filter_map(|(part, on)| meets(&*part, &on)).min_by(|a, b| a.0.total_cmp(&b.0)) {
                    hit((2, net), met);
                }
            }
        }
        hits.sort_by(|a, b| a.4.total_cmp(&b.4));
        hits.truncate(if all { usize::MAX } else { 1 });
        hits
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{layout::geometry::CARD_BUTTON, roles::RoleTypeId as Role, test_support::Lobby};

    const PLAYER: u32 = 1 << 8;
    const BUTTON: u32 = 1 << 9;
    const GLASS: u32 = 1 << 14;
    const THING: u32 = 1 << 20;
    const DOOR: u32 = 1 << 27;
    const ALL: u32 = u32::MAX;

    /// Two humans, a closed door a meter in front of a place, and the way to it.
    async fn before_a_door() -> (Lobby, usize, Vector<f32>, Vector<f32>) {
        let mut l = Lobby::new(2, Default::default()).await;
        l.world.generate_layout(&mut l.server, 1);
        for id in l.players.clone() {
            l.set_role(id, Role::ClassD);
        }
        let (door, from, way) = l.world.breakable_door();
        (l, door, from, way)
    }
    fn vec(v: Vector<f32>) -> Vec3 {
        <[f32; 3]>::from(v).into()
    }

    #[tokio::test]
    async fn rays_go_by_the_layers_of_the_engine() {
        let (mut l, door, from, way) = before_a_door().await;
        let ray = |l: &Lobby, mask, triggers, all| l.world.lab_ray(&l.server, (vec(from), vec(way), 2., mask, triggers, all));
        let hits = ray(&l, DOOR, false, false);
        let [(kind, number, .., far)] = hits[..] else { panic!("{hits:?}") };
        assert_eq!((kind, number), (3, door as u32));
        assert!(far > 0.8 && far < 1.1);
        // Somebody can interact with its leaves, but they are not on the layer of the buttons.
        assert_eq!(ray(&l, BUTTON | GLASS, true, true), []);
        // Everything on the way comes once, sorted.
        let all = ray(&l, DOOR, true, true);
        assert_eq!(all[0], hits[0]);
        assert!(all.windows(2).all(|w| w[0].4 <= w[1].4));
        // A player in between comes first, but only for those who ask for players.
        let b = l.players[1];
        l.server.identity_mut(b).unwrap().position = from.into();
        let start = from - way;
        let ray = |l: &Lobby, mask, all| l.world.lab_ray(&l.server, (vec(start), vec(way), 3., mask, true, all));
        assert_eq!(ray(&l, DOOR | PLAYER, false)[0].0, 1);
        assert_eq!(ray(&l, DOOR, false)[0].0, 3);
        let all = ray(&l, DOOR | PLAYER, true);
        assert_eq!((all[0].0, all[1].0), (1, 3), "{all:?}");
        assert_eq!(ray(&l, 0, true), []);
        // A leaf that closes is a trigger until nobody can slip through anymore.
        let (net, view) = l.world.layout.scene.colliders.iter().find_map(|(h, _)| l.world.layout.scene.leaf_view(h).filter(|&(net, view)| l.world.doors.find_view(net, view) == Some(door))).unwrap();
        l.world.layout.scene.set_leaves(net, view, true, false);
        assert_eq!(ray(&l, DOOR, false)[0].1, door as u32);
        assert_eq!(l.world.lab_ray(&l.server, (vec(start), vec(way), 3., DOOR, false, false)), []);
    }

    #[tokio::test]
    async fn a_ray_leaves_what_it_starts_in_alone() {
        let (l, door, from, way) = before_a_door().await;
        let scene = &l.world.layout.scene;
        // From inside a leaf to the other side: what is behind it counts, the leaf does not.
        let leaf = l.world.lab_ray(&l.server, (vec(from), vec(way), 2., DOOR, true, false))[0].4;
        let inside = from + way * (leaf + 0.02);
        let hits = scene.raycast_layers(inside.into(), way * 60., [ALL, ALL], false);
        let far = scene.raycast_layers((inside + way * 0.5).into(), way * 60., [ALL, ALL], false);
        let own = |hits: &[sl_physics::Touch]| hits.iter().any(|t| scene.leaf_view(t.collider).is_some_and(|(net, view)| l.world.doors.find_view(net, view) == Some(door)));
        assert!(!hits.is_empty() && !own(&hits), "{}", hits.len());
        assert!((hits[0].distance - far[0].distance - 0.5).abs() < 0.3 || hits[0].distance < 0.5);
    }

    #[tokio::test]
    async fn shapes_meet_and_overlap_what_is_there() {
        let (mut l, door, from, way) = before_a_door().await;
        let [a, b] = [l.players[0], l.players[1]];
        let side = Vector::y().cross(&way);
        l.server.identity_mut(a).unwrap().position = (from - way).into();
        l.server.identity_mut(b).unwrap().position = (from - way + side * 0.8).into();
        let overlap = |l: &Lobby, form, mask| l.world.lab_overlap(&l.server, (form, mask, true));
        let ball = |at: Vector<f32>, radius| Form::Round(vec(at), vec(at), radius);
        assert_eq!(overlap(&l, ball(from - way, 0.3), PLAYER), [(1, a)]);
        assert_eq!(overlap(&l, ball(from - way, 0.8), PLAYER), [(1, a), (1, b)]);
        assert_eq!(overlap(&l, ball(from - way, 0.8), DOOR), []);
        assert_eq!(overlap(&l, Form::Round(vec(from - way), vec(from - way + side * 0.8), 0.1), PLAYER), [(1, a), (1, b)]);
        // A box that is long towards the door has the door, turned by a quarter it has both players.
        let half = |turned: [f32; 4]| Form::Box(vec(from), Vec3::new(0.05, 0.5, 1.3), turned);
        let yaw = way.x.atan2(way.z) / 2.;
        let (along, across) = ([0., yaw.sin(), 0., yaw.cos()], yaw + std::f32::consts::FRAC_PI_4);
        assert!(overlap(&l, half(along), DOOR | PLAYER).contains(&(3, door as u32)));
        assert_eq!(overlap(&l, half([0., across.sin(), 0., across.cos()]), DOOR), []);
        // A rotation of zeros is none.
        assert_eq!(overlap(&l, Form::Box(vec(from - way), Vec3::new(0.1, 0.1, 0.1), [0.; 4]), PLAYER), [(1, a)]);
        // A ball touches the door earlier than a ray by its radius.
        let sweep = |l: &Lobby, form, mask, all| l.world.lab_sweep(&l.server, (form, vec(way), 3., mask, true, all));
        let ray = l.world.lab_ray(&l.server, (vec(from), vec(way), 3., DOOR, true, false))[0];
        let met = sweep(&l, ball(from, 0.2), DOOR, false);
        assert_eq!((met[0].0, met[0].1), (3, door as u32));
        assert!((met[0].4 - (ray.4 - 0.2)).abs() < 0.08, "{met:?} {ray:?}");
        assert!(Vector::from(<[f32; 3]>::from(met[0].3)).dot(&way) < -0.8, "{met:?}");
        // What it touches at the start only counts for those who want everything.
        let near = sweep(&l, ball(from - way, 0.3), PLAYER | DOOR, false);
        assert_eq!(near[0].0, 3, "{near:?}");
        let all = sweep(&l, ball(from - way, 0.3), PLAYER | DOOR, true);
        assert_eq!((all[0].0, all[0].1, all[0].4), (1, a, 0.), "{all:?}");
        // Things have the size they have.
        let net = l.plugin(|| sl_plugin::api::Pickup::spawn(sl_plugin::types::ItemType::Medkit, vec(from))).0;
        assert_eq!(overlap(&l, ball(from, 0.05), THING), [(2, net)]);
        assert_eq!(overlap(&l, ball(from + Vector::y() * 0.6, 0.05), THING), []);
        // Numbers a plugin got wrong are no reason to stop.
        for bad in [f32::NAN, f32::INFINITY, -1.] {
            overlap(&l, ball(from, bad), ALL);
            overlap(&l, Form::Box(Vec3::new(bad, bad, bad), Vec3::new(bad, bad, bad), [bad; 4]), ALL);
            sweep(&l, ball(from, bad), ALL, true);
            l.world.lab_ray(&l.server, (Vec3::new(bad, 0., bad), Vec3::new(bad, bad, 0.), bad, ALL, true, true));
        }
    }

    #[tokio::test]
    async fn parts_of_doors_have_kinds_of_their_own() {
        let (l, ..) = before_a_door().await;
        let scene = &l.world.layout.scene;
        let mut kinds: std::collections::BTreeMap<u8, usize> = Default::default();
        for (h, c) in scene.colliders.iter() {
            let (kind, number) = l.world.lab_number(l.world.target_of_collider(h), Some(h));
            *kinds.entry(kind).or_default() += 1;
            match kind {
                3 => assert!(scene.boxed(h) || scene.leaf_view(h).is_some()),
                8 => assert!(!scene.boxed(h) && scene.leaf_view(h).is_none()),
                9 => assert!(scene.layer(h) == 9 && (number as usize) < l.world.doors.len()),
                _ => {}
            }
            if c.user_data & CARD_BUTTON != 0 {
                assert!(kind == 9 || kind == 5 || kind == 7, "{kind}");
            }
        }
        assert!([3, 8, 9].iter().all(|k| kinds.get(k).is_some_and(|&n| n > 5)), "{kinds:?}");
        // What moves of a door has a size.
        let net = scene.colliders.iter().find_map(|(h, _)| scene.leaf_view(h)).unwrap().0;
        let (_, size) = scene.door_bounds(net).unwrap();
        assert!(size.iter().all(|s| *s > 0.01 && *s < 20.), "{size:?}");
    }
}
