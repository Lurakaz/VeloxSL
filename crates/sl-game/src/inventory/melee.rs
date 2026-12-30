//! MeleeAutoSync: the shared hit detection of the Jailbird and SCP-1509.
use super::World;
use crate::{
    damage::DamageHandler,
    layout::geometry::{ATTACK, VISION},
    movement::Melee,
    V14,
};
use rapier3d::prelude::Vector;
use sl_core::Server;
use sl_mirror::NetworkReader;

/// How far and how hard somebody strikes.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(super) struct Strike {
    /// MeleeAutoSync.HitregRadius, HitregOffset and MaxDotProduct.
    pub radius: f32,
    pub offset: f32,
    pub dot: f32,
    /// MeleeAutoSync.MeleeDamage.
    pub damage: f32,
    /// JailbirdItem._chargeDamage, _concussionDuration and _flashedDuration, or Scp1509Item._secondaryTargetDamage.
    pub other: [f32; 3],
}
impl Strike {
    pub const fn new(damage: f32, other: [f32; 3]) -> Self {
        let (radius, offset) = if V14 { (1.5, 1.5) } else { (1.1, 0.8) };
        Self { radius, offset, dot: 0.05, damage, other }
    }
}

/// MeleeAutoSync.HitResult.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(super) enum HitResult {
    HitPlayer,
    HitWall,
    Missed,
}

/// Outcome of ServerAttack plus the `_playAudio` of the last ApplyDamage.
pub(super) struct Swing {
    pub result: HitResult,
    pub play_audio: Option<bool>,
    pub damaged: Vec<u32>,
    /// Damaged BreakableGlass instances.
    pub windows: usize,
}

impl World {
    /// The numbers of a blade, with what plugins made of them.
    pub(super) fn strike(&mut self, srv: &mut Server, serial: u16, usual: Strike) -> Strike {
        let Some(mut own) = self.written(srv, crate::plugins::Point::Swing, serial.into()) else { return usual };
        let [radius, offset, dot, damage] = own.numbers();
        Strike { radius: radius.clamp(0., 100.), offset, dot, damage: damage.max(0.), other: own.numbers().map(|n: f32| n.max(0.)) }
    }

    /// MeleeAutoSync.ServerAttack; `handler` builds the damage from (direction, primary).
    pub(super) fn melee_attack(
        &mut self,
        srv: &mut Server,
        id: u32,
        strike: &Strike,
        reader: Option<&mut NetworkReader<'_>>,
        handler: impl Fn([f32; 3], bool) -> DamageHandler,
    ) -> Swing {
        let mut swing = Swing { result: HitResult::Missed, play_audio: None, damaged: Vec::new(), windows: 0 };
        let Some((camera, rotation)) = self.camera_pose(srv, id) else {
            return swing;
        };
        let attack = match reader {
            Some(r) => {
                let Some(m) = r.read_u8().ok().and_then(|wp| self.read_counted_melee(srv, id, r, wp)) else {
                    return swing;
                };
                m
            }
            None => Melee::from_pose(camera, rotation),
        };
        let Some(team) = self.team_of(id) else {
            return swing;
        };
        let mut detected = Vec::new();
        for other in self.hub_ids() {
            if other == id
                || !self.current_role(other).is_some_and(|r| {
                    r.role.is_alive() && (self.auth.config.friendly_fire || self.enemy_of(team, other))
                })
            {
                continue;
            }
            let Some(center) = attack.center(srv, other) else {
                continue;
            };
            let Some(boxes) = self.hitboxes(other, center) else {
                continue;
            };
            let clear = |to: Vector<f32>| {
                !self.layout.scene.obstructed(attack.camera.into(), to.into(), ATTACK)
            };
            // DetectDestructibles keeps the first valid hitbox of each net id.
            let hit = boxes
                .overlap_sphere(attack.camera + attack.rotation * Vector::z() * strike.offset, strike.radius)
                .into_iter()
                .find(|&i| attack.dot(boxes.center(i)) > strike.dot && clear(boxes.center(i)));
            if let Some(i) = hit.filter(|_| clear(center)) {
                if let Some(score) = attack.order(self, srv, other) {
                    detected.push((score, other, boxes.center(i), boxes.kind(i)));
                }
            }
        }
        // BreakableGlass uses BreakableLinecastMask, once per net id.
        let mut panes = self
            .layout
            .scene
            .glass_in_sphere(attack.camera + attack.rotation * Vector::z() * strike.offset, strike.radius);
        panes.retain(|p| {
            attack.dot(p.center) > strike.dot
                && !self.layout.scene.obstructed(attack.camera.into(), p.center.into(), VISION)
        });
        panes.dedup_by_key(|p| p.window);
        let primary = detected
            .iter()
            .copied()
            .reduce(|best, x| if x.0 >= best.0 { x } else { best })
            .map(|d| d.1);
        for (_, target, center, hitbox) in detected {
            // The stock call passes the victim's center of mass as the direction.
            let mut h = handler(center.into(), Some(target) == primary);
            h.hitbox = hitbox;
            if !self.deal_damage(srv, target, h.clone()) {
                swing.play_audio = Some(false);
                continue;
            }
            // 14.2.9 shows one hitmarker at the end, whoever was hit.
            if !V14 {
                let allowed = self.hitmarker_allowed(srv, &h, target);
                swing.play_audio = Some(allowed);
                if allowed {
                    self.sized_hitmarker(srv, id, 1., true);
                }
            }
            swing.damaged.push(target);
        }
        for pane in panes {
            // Glass is never the primary target.
            let h = handler(pane.center.into(), false);
            if !self.damage_window(srv, pane.window, h.damage, Some(&h.attacker)) {
                swing.play_audio = Some(false);
                continue;
            }
            swing.play_audio = Some(true);
            swing.windows += 1;
            if !V14 {
                self.sized_hitmarker(srv, id, 1., true);
            }
        }
        if !swing.damaged.is_empty() || swing.windows > 0 {
            swing.result = HitResult::HitPlayer;
        } else if let Some((camera, rotation)) = self.camera_pose(srv, id) {
            let end: Vector<f32> = camera + rotation * Vector::z() * strike.radius;
            if self.layout.scene.obstructed(camera.into(), end.into(), ATTACK) {
                swing.result = HitResult::HitWall;
            }
        }
        if V14 {
            let hit = swing.result == HitResult::HitPlayer;
            swing.play_audio = Some(hit);
            if hit {
                self.sized_hitmarker(srv, id, 1., true);
            }
        }
        swing
    }
}
