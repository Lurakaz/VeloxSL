//! What LabAPI plugins can change without there being a call for it in the plugin API.
use super::objects::Place;
use crate::{
    cassie::{Announcement, Payload},
    damage::{DamageHandler, Footprint},
    inventory::ItemType,
    plugins::{finite, fit, point},
    roles::RoleTypeId as Role,
    stats::StatId,
    World,
};
use sl_core::Server;
use sl_mirror::NetworkReader;
use sl_plugin::{
    api::Ban,
    types::{AddReason, Hitbox},
};

/// The numbers of the calls, in `dotnet/Bridge/Acts/Act.cs`.
const DAMAGE: u32 = 200;
const NOCLIP: u32 = 201;
const ADD_AHP: u32 = 202;
const KILL_AHP: u32 = 203;
const KICK: u32 = 205;
const BAN: u32 = 206;
const ISSUE_BAN: u32 = 207;
const HUME_MAX: u32 = 208;
const SPAWN: u32 = 209;
const STATE: u32 = 210;
const DESTROY: u32 = 211;
const FUSE: u32 = 212;
const SET_ITEM: u32 = 213;
const SET_VALUE: u32 = 214;
const USE: u32 = 216;
const FLICKER: u32 = 217;
const CASSIE: u32 = 218;
const TERMINATION: u32 = 219;
const START_WARHEAD: u32 = 220;
const STOP_WARHEAD: u32 = 221;
const BLAST_DOOR: u32 = 222;
const POCKET_EXIT: u32 = 223;
const BODY: u32 = 224;
const FILL_CHAMBER: u32 = 225;
const DAMAGE_DOOR: u32 = 226;
const REPAIR_DOOR: u32 = 227;
const PRY_GATE: u32 = 228;
const DECONTAMINATION_TEXT: u32 = 229;
const LEAVE_POCKET: u32 = 230;
const DAMAGE_WINDOW: u32 = 231;
const SEND_LIFT: u32 = 232;
const WATCH: u32 = 233;
/// A plugin gets its dummy at once, even while the game waits for an answer.
pub(super) const SPAWN_DUMMY: u32 = 234;
const STEER_DUMMY: u32 = 235;
const DUMMY_GAIT: u32 = 236;
const TUNE_GUN: u32 = 237;
const USE_ITEM: u32 = 238;
const GROUPS: u32 = 239;
const LISTS: u32 = 240;
const MUTE_USER: u32 = 241;
const UNSPAWN: u32 = 242;
const RESPAWN: u32 = 243;
const SCALE: u32 = 244;
const WORK_GUN: u32 = 245;
const SHELVE: u32 = 246;
const UNSHELVE: u32 = 247;
const FORCE_WARHEAD: u32 = 248;
const RULES: u32 = 249;
const RENAME: u32 = 250;
const RAGE: u32 = 251;
const BODY_INFO: u32 = 252;
/// An announcement a plugin does not want anymore, and the order it wants for those that wait.
const CANCEL_ANNOUNCEMENT: u32 = 253;
const ORDER_ANNOUNCEMENTS: u32 = 254;
/// What the patches of plugins make of a number of a firearm or of a player, and what they wrote into a SCP-1509.
const PATCH_GUN: u32 = 255;
const PATCH_PLAYER: u32 = 256;
const TUNE_BLADE: u32 = 257;
const PRESS_KEY: u32 = 258;
const HIDE_TAG: u32 = 259;
const SHOW_TAG: u32 = 260;
const NAME_UNIT: u32 = 261;
const SET_UNIT: u32 = 262;
const SET_LAYER: u32 = 263;
const STOP_SEARCH: u32 = 264;
/// What a plugin wrote into a piece of armor.
const TUNE_ARMOR: u32 = 265;
const EXPLODE: u32 = 266;
const PAUSE_FALL_DAMAGE: u32 = 267;
const SHOOT: u32 = 268;
const WAY_OUT: u32 = 269;
const RECONTAIN: u32 = 270;
const GIVE: u32 = 271;
const SET_ABILITY: u32 = 272;
const PICKUP_OWNER: u32 = 273;
const PERMISSIONS: u32 = 274;
const GRANT_EXPERIENCE: u32 = 275;
const PLACE: u32 = 276;
const STOCK: u32 = 277;
const CANDIES: u32 = 278;
const EATEN: u32 = 279;
const LOADOUTS: u32 = 280;
const HIDDEN: u32 = 281;
#[cfg(test)]
pub(crate) const LAST_ACT: u32 = HIDDEN;

/// Whether a call belongs to these.
pub(crate) fn is_act(id: u32) -> bool {
    (200..1000).contains(&id)
}
/// Whether a change is only about what a player or an item has and is, so that it can come before what the game does next.
pub(crate) fn comes_first(world: &World, id: u32, args: &[u8]) -> bool {
    const CALLS: &str = " set_display_name set_health set_max_health heal regenerate add_artificial_health clear_artificial_health \
        set_hume_shield set_stamina teleport set_look set_gravity set_scale hold give set_ammo add_ammo drop_ammo give_candy \
        drop_everything clear_items clear_ammo enable_effect disable_effect clear_effects broadcast clear_broadcasts hint \
        console_message hitmarker cuff uncuff set_god_mode set_bypass_mode allow_noclip set_badge set_custom_info set_info_area \
        set_emotion send_raw remove drop set_magazine set_attachments set_battery set_energy set_candies ";
    static FIRST: std::sync::LazyLock<crate::HashSet<u32>> = std::sync::LazyLock::new(|| {
        let own = [NOCLIP, ADD_AHP, KILL_AHP, HUME_MAX, SET_ITEM, BODY_INFO, RENAME, TUNE_GUN, TUNE_BLADE, TUNE_ARMOR, PATCH_PLAYER, PATCH_GUN, GIVE];
        let calls = sl_plugin::api::calls().filter(|(_, name)| {
            name.split_once('.').is_some_and(|(of, what)| matches!(of, "Player" | "Item") && CALLS.contains(&format!(" {what} ")))
        });
        own.into_iter().chain(calls.map(|c| c.0)).collect()
    });
    let about = || postcard::take_from_bytes::<u32>(args).is_ok_and(|(net, _)| world.sessions.contains_key(&net));
    FIRST.contains(&id) || id == STATE && about()
}
/// Damage as the bridge writes it: amount, hitbox, attacker, penetration, what kind of a kind it is, force and what the game sends about it.
type Hurt<'a> = (f32, u8, Option<u32>, f32, u8, [f32; 3], &'a [u8]);

thread_local! {
    /// Whether the last call was none of these, or had other arguments.
    static UNREAD: std::cell::Cell<bool> = const { std::cell::Cell::new(false) };
}
fn unread() {
    UNREAD.set(true);
}
fn args<'a, T: serde::Deserialize<'a>>(data: &'a [u8]) -> Option<T> {
    postcard::from_bytes(data).inspect_err(|_| unread()).ok()
}
fn answer(out: &mut Vec<u8>, value: impl serde::Serialize) {
    out.extend(postcard::to_stdvec(&value).unwrap_or_default());
}

impl World {
    /// Makes a change. False if there is no such call, or not with these arguments. Something that is not there anymore, or a value that is none, is
    /// no reason: then nothing changes.
    pub(crate) fn lab_act(&mut self, srv: &mut Server, id: u32, data: &[u8], out: &mut Vec<u8>) -> bool {
        UNREAD.set(false);
        let done = self.try_act(srv, id, data, out).is_some();
        done || !UNREAD.replace(false)
    }
    fn try_act(&mut self, srv: &mut Server, id: u32, data: &[u8], out: &mut Vec<u8>) -> Option<()> {
        let here = |world: &World, id: u32| world.sessions.contains_key(&id).then_some(());
        match id {
            DAMAGE => {
                let (player, kill, hurt): (u32, bool, Hurt<'_>) = args(data)?;
                here(self, player)?;
                let handler = self.lab_damage(hurt);
                let done = handler.is_some_and(|h| if kill { self.kill_player(srv, player, h) } else { self.deal_damage(srv, player, h) });
                answer(out, done);
            }
            NOCLIP => {
                let (player, on) = args::<(u32, bool)>(data)?;
                here(self, player)?;
                self.set_noclip(player, on);
            }
            ADD_AHP => {
                let (player, amount, limit, decay, efficacy, sustain, persistent) = args::<(u32, f32, f32, f32, f32, f32, bool)>(data)?;
                here(self, player)?;
                let [amount, limit, decay, efficacy, sustain] = [amount, limit, decay, efficacy, sustain].map(finite);
                let code = self.stats_mut(player).add_ahp_process(amount, limit, decay, efficacy.clamp(0., 1.), sustain, persistent);
                answer(out, code as u32);
            }
            KILL_AHP => {
                let (player, code) = args::<(u32, u32)>(data)?;
                here(self, player)?;
                let killed = self.stats_mut(player).kill_ahp_process(code as i32);
                answer(out, killed);
            }
            KICK => {
                let (player, issuer, name, reason) = args::<(u32, Option<u32>, Option<String>, String)>(data)?;
                here(self, player)?;
                answer(out, self.lab_ban(srv, issuer, name, player, 0, fit(&reason)));
            }
            BAN => {
                let (player, issuer, name, seconds, reason) = args::<(u32, Option<u32>, Option<String>, u64, String)>(data)?;
                here(self, player)?;
                answer(out, self.lab_ban(srv, issuer, name, player, seconds.min(u32::MAX.into()) as i64, fit(&reason)));
            }
            ISSUE_BAN => {
                let (ban, _forced) = args::<(Ban, bool)>(data)?;
                let seconds = (ban.expires - ban.issued).clamp(1, u32::MAX.into()) as u32;
                self.plugins.lab.past = true;
                let issued = self.issue_ban(srv, ban.kind, &ban.id, (&ban.nickname, &ban.issuer), fit(&ban.reason), seconds);
                self.plugins.lab.past = false;
                if let Err(e) = &issued {
                    tracing::warn!("Could not ban {}: {e}", ban.id);
                }
                answer(out, issued.is_ok());
            }
            HUME_MAX => {
                let (player, value) = args::<(u32, f32)>(data)?;
                here(self, player)?;
                let now = srv.local_time();
                // A negative one gives the role the last word again.
                self.stats_mut(player).set_max(StatId::HumeShield, finite(value), now);
            }
            SPAWN => {
                let (id, asset, place, states, thing, waypoint) = args::<(u32, u32, _, Vec<(u8, &[u8])>, _, _)>(data)?;
                answer(out, self.lab_spawn(srv, id, asset, place, &states, thing, waypoint));
            }
            STATE => {
                let (id, component, place, state, news) = args::<(u32, u8, _, &[u8], &[u8])>(data)?;
                answer(out, self.lab_state(srv, id, component, place, state, news));
            }
            DESTROY => {
                let id = args::<u32>(data)?;
                answer(out, self.lab_destroy(srv, id));
            }
            UNSPAWN => {
                let id = args::<u32>(data)?;
                answer(out, self.lab_unspawn(srv, id));
            }
            RESPAWN => {
                let (id, new, place) = args::<(u32, u32, Place)>(data)?;
                answer(out, self.lab_respawn(srv, id, new, place));
            }
            SCALE => {
                let (id, scale) = args::<(u32, [f32; 3])>(data)?;
                if self.inventory.pickups.bodies.contains_key(&id) {
                    srv.identity_mut(id)?.scale = super::objects::size(([0.; 3], [0.; 4], scale));
                }
            }
            FUSE => {
                let (id, seconds) = args::<(u32, f64)>(data)?;
                self.set_fuse(srv, id, finite(seconds as f32).max(0.));
            }
            SET_ITEM => {
                let (serial, field, value) = args::<(u16, u8, f64)>(data)?;
                if value.is_finite() {
                    self.set_item_value(srv, serial, field, value);
                }
            }
            SET_VALUE => {
                let (kind, index, field, value) = args::<(u8, u32, u8, f64)>(data)?;
                self.set_lab_value(srv, kind, index, field, value)?;
                self.lab_look_again();
            }
            USE => {
                let (player, object, collider) = args::<(u32, u32, u8)>(data)?;
                here(self, player)?;
                let before = std::mem::replace(&mut self.plugins.lab.reaches, true);
                self.use_object(srv, player, object, collider);
                self.plugins.lab.reaches = before;
            }
            FLICKER => {
                let (light, seconds) = args::<(u32, f32)>(data)?;
                if (light as usize) < self.light_count() {
                    self.flicker_controller(light as usize, finite(seconds));
                }
            }
            CASSIE => {
                let (id, payload, priority, glitch) = args::<(u32, Vec<u8>, f32, f32)>(data)?;
                let said = Announcement::new(Payload::read(&payload)?, finite(priority), finite(glitch));
                self.cassie_queue(Announcement { id: id | crate::cassie::GIVEN, told: true, ..said });
            }
            CANCEL_ANNOUNCEMENT => self.cassie_cancel(args(data)?),
            ORDER_ANNOUNCEMENTS => self.cassie_order(&args::<Vec<u32>>(data)?),
            TERMINATION => {
                let (player, hurt): (u32, Hurt<'_>) = args(data)?;
                here(self, player)?;
                if let Some(handler) = self.lab_damage(hurt) {
                    self.cassie_scp_termination(srv, player, &handler);
                }
            }
            START_WARHEAD => {
                let (automatic, silent, player) = args::<(bool, bool, Option<u32>)>(data)?;
                self.start_warhead(srv, automatic, silent, player.filter(|p| self.sessions.contains_key(p)));
            }
            STOP_WARHEAD => {
                let player = args::<Option<u32>>(data)?;
                self.cancel_warhead(srv, player.filter(|p| self.sessions.contains_key(p)));
            }
            FORCE_WARHEAD => {
                let seconds = args::<f32>(data)?;
                self.force_warhead_time(srv, finite(seconds).max(0.));
            }
            BLAST_DOOR => {
                let (door, open) = args::<(u32, bool)>(data)?;
                answer(out, self.set_blast_door(srv, door, open));
            }
            POCKET_EXIT => {
                let (index, exit) = args::<(u32, bool)>(data)?;
                self.set_teleport(index as usize, exit);
            }
            BODY => {
                let (id, player, role, nickname, place, hurt): (u32, Option<u32>, i8, &str, Place, Hurt<'_>) = args(data)?;
                let role = Role::from_i8(role)?;
                let handler = self.lab_damage(hurt)?;
                let (at, scale) = ((point(place.0.into()), super::objects::turn(place.1)), super::objects::size(place)[0]);
                srv.use_net_id(Some(id));
                let body = match player.filter(|p| self.sessions.contains_key(p)) {
                    Some(player) => self.spawn_loose_body(srv, player, role, &handler, at, scale),
                    None => self.spawn_unknown_body(srv, role, fit(nickname), &handler, at),
                };
                srv.use_net_id(None);
                answer(out, body.is_some());
            }
            BODY_INFO => {
                let (id, role, nickname, place, hurt): (u32, i8, &str, Place, Hurt<'_>) = args(data)?;
                // Without a cause it can read, the body keeps the one it has.
                let (role, handler) = (Role::from_i8(role)?, self.read_damage(hurt));
                let place = (point(place.0.into()), super::objects::turn(place.1), super::objects::size(place));
                self.change_body(srv, id, (role, fit(nickname), handler), place);
            }
            FILL_CHAMBER => {
                let (locker, chamber, kind) = args::<(u32, u32, Option<i8>)>(data)?;
                let kind = match kind {
                    Some(kind) => Some(ItemType::from_i32(kind.into()).filter(|k| *k != ItemType::None)?),
                    None => None,
                };
                self.add_to_chamber(srv, locker as usize, chamber as usize, kind);
            }
            DAMAGE_DOOR => {
                let (door, amount, kind, attacker) = args::<(u32, f32, u8, Option<u32>)>(data)?;
                let attacker = attacker.filter(|p| self.sessions.contains_key(p));
                let done = (door as usize) < self.doors.len() && self.damage_door(srv, door as usize, finite(amount), kind, attacker);
                answer(out, done);
            }
            REPAIR_DOOR => {
                let door = args::<u32>(data)? as usize;
                let done = door < self.doors.len() && self.repair_door(srv, door);
                self.lab_look_again();
                answer(out, done);
            }
            PRY_GATE => {
                let (door, player) = args::<(u32, u32)>(data)?;
                let player = if self.sessions.contains_key(&player) { player } else { self.host? };
                let done = (door as usize) < self.doors.len() && self.try_pry_gate(srv, door as usize, player);
                answer(out, done);
            }
            DECONTAMINATION_TEXT => {
                let text = args::<Option<String>>(data)?;
                self.set_decon_text(text.map(|t| fit(&t).to_owned()));
            }
            LEAVE_POCKET => {
                let (player, alive) = args::<(u32, bool)>(data)?;
                here(self, player)?;
                self.leave_pocket(srv, player, alive);
            }
            DAMAGE_WINDOW => {
                let (window, amount, hurt): (u32, f32, Hurt<'_>) = args(data)?;
                let handler = self.lab_damage(hurt);
                let window = window as usize;
                let done = window < self.layout.scene.window_count() && self.damage_window(srv, window, finite(amount), handler.as_ref());
                self.lab_look_again();
                answer(out, done);
            }
            SEND_LIFT => {
                let (lift, level, wait) = args::<(u32, u32, bool)>(data)?;
                self.set_destination(lift as usize, level as usize, wait);
            }
            WATCH => {
                let body = args::<u32>(data)?;
                if let Some(body) = self.inventory.pickups.bodies.get_mut(&body) {
                    body.hits.get_or_insert_default();
                }
                self.plugins.lab.watched.push(body);
            }
            SPAWN_DUMMY => {
                let name = args::<String>(data)?;
                answer(out, self.spawn_dummy(srv, fit(&name)));
            }
            STEER_DUMMY => {
                let (id, position) = args::<(u32, [f32; 3])>(data)?;
                if self.is_dummy(id) && position.iter().all(|v| v.is_finite()) {
                    let yaw = self.dummy_angles(id).map_or(0., |(_, yaw)| yaw);
                    self.steer_dummy(id, position, yaw);
                }
            }
            TUNE_GUN => {
                let (serial, which, value) = args::<(u16, u8, f32)>(data)?;
                answer(out, value.is_finite() && self.tune_firearm(serial, which, value));
            }
            PATCH_GUN => {
                let (serial, which, value) = args::<(u16, u8, Option<f32>)>(data)?;
                self.patch_firearm(srv, serial, which, value);
            }
            PATCH_PLAYER => {
                let (player, which, value) = args::<(u32, u8, Option<f32>)>(data)?;
                self.tune_player(player, which, value);
            }
            TUNE_BLADE => {
                let (serial, numbers) = args::<(u16, [f32; 12])>(data)?;
                self.tune_blade(serial, &numbers);
            }
            TUNE_ARMOR => {
                let (serial, protection) = args::<(u16, Option<[i32; 2]>)>(data)?;
                self.tune_armor(serial, protection);
            }
            EXPLODE => {
                let (position, attacker, kind, written) = args::<([f32; 3], Option<u32>, u8, Option<Vec<f32>>)>(data)?;
                self.lab_explode(srv, crate::plugins::point(position.into()), attacker, kind, written);
            }
            PAUSE_FALL_DAMAGE => self.pause_fall_damage(args(data)?),
            WAY_OUT => {
                let place = self.pocket_exit_position(srv, args(data)?);
                answer(out, place);
            }
            RECONTAIN => self.recontain(args(data)?),
            PICKUP_OWNER => {
                let (net, player) = args::<(u32, Option<u32>)>(data)?;
                let player = player.filter(|id| self.sessions.contains_key(id));
                if let Some(body) = self.inventory.pickups.bodies.get_mut(&net) {
                    body.previous_owner = player;
                }
                let owner = player.map_or_else(crate::damage::Footprint::null, |id| self.footprint(id));
                self.set_projectile_owner(net, owner);
            }
            PLACE => {
                // Where it stands for the server itself is another matter: only spawning tells the clients of this.
                let (id, place) = args::<(u32, Place)>(data)?;
                let moves = self.sessions.contains_key(&id) || self.inventory.pickups.bodies.contains_key(&id);
                if let Some(identity) = srv.identity_mut(id).filter(|_| !moves) {
                    (identity.position, identity.rotation, identity.scale) = (point(place.0.into()), super::objects::turn(place.1), super::objects::size(place));
                }
            }
            STOCK => {
                let (net, own) = args(data)?;
                self.inventory.lockers.stock(net, own);
            }
            CANDIES => {
                let (net, taken) = args::<(u32, Vec<(u32, f64)>)>(data)?;
                self.set_candies_taken(net, &taken);
            }
            EATEN => {
                let (body, eaten) = args::<(u32, bool)>(data)?;
                self.deaths.ragdolls.get_mut(&body)?.consumed = eaten;
            }
            HIDDEN => {
                let (serial, to) = args::<(u16, Option<([f32; 3], [f32; 4])>)>(data)?;
                let to = to.map(|(position, rotation)| (point(position.into()), super::objects::turn(rotation)));
                self.inventory.distributor.place(serial, to);
            }
            LOADOUTS => {
                let all: Vec<(i8, Vec<i32>, Vec<(i32, u16)>)> = args(data)?;
                let one = |(role, items, ammo): (i8, Vec<i32>, Vec<(i32, u16)>)| {
                    let items = items.into_iter().filter_map(ItemType::from_i32).filter(|k| *k != ItemType::None).collect();
                    let ammo = ammo.into_iter().filter_map(|(kind, amount)| Some((ItemType::from_i32(kind)?, amount))).collect();
                    Some((Role::from_i8(role)?, (items, ammo)))
                };
                self.plugins.rules.loadouts = Some(all.into_iter().filter_map(one).collect());
            }
            GRANT_EXPERIENCE => {
                let (player, amount, reason, subject) = args::<(u32, u16, u8, i8)>(data)?;
                self.server_grant_exp(srv, player, amount, reason, subject);
            }
            PERMISSIONS => {
                let (player, bits) = args::<(u32, u64)>(data)?;
                self.sessions.get_mut(&player)?.permissions = bits;
            }
            SET_ABILITY => {
                let (player, class, field, value, start) = args::<(u32, &str, &str, f64, f64)>(data)?;
                answer(out, self.set_ability(srv, player, class, field, [value, start]));
            }
            GIVE => {
                let (player, serial, kind, reason, pickup) = args::<(u32, u16, i8, u8, u32)>(data)?;
                here(self, player)?;
                let kind = ItemType::from_i32(kind.into()).filter(|&kind| crate::inventory::available(kind, self.holiday))?;
                self.give_item(srv, player, kind, serial, AddReason::from_index(reason.into()).unwrap_or_default(), pickup);
            }
            SHOOT => {
                let (serial, target) = args(data)?;
                self.shoot_for_plugin(srv, serial, target);
            }
            PRESS_KEY => {
                let (player, item, ability, key, press) = args::<(u32, Option<u16>, u8, &str, u8)>(data)?;
                self.press_dummy_key(srv, player, item, ability, key, press);
            }
            NAME_UNIT => self.name_unit(srv),
            STOP_SEARCH => {
                let player = args::<u32>(data)?;
                if self.searching(player).is_some() {
                    self.invalidate_search(srv, player);
                }
            }
            SET_LAYER => {
                let (net, layer, blocks) = args::<(u32, u8, bool)>(data)?;
                self.set_toy_layer(net, layer, blocks);
            }
            SET_UNIT => {
                let (id, unit) = args::<(u32, u8)>(data)?;
                if self.current_role(id).is_some_and(|r| r.unit != unit) {
                    self.edit::<crate::roles::PlayerRoleManager>(id, crate::roles::MANAGER, 0).unit = unit;
                }
            }
            HIDE_TAG => answer(out, self.try_hide_tag(srv, args::<u32>(data)?).unwrap_or(false)),
            SHOW_TAG => {
                let (player, global) = args::<(u32, bool)>(data)?;
                answer(out, self.sessions.contains_key(&player) && self.show_tag(srv, player, global).is_ok());
            }
            USE_ITEM => {
                let (serial, what) = args::<(u16, u8)>(data)?;
                self.use_for_plugin(srv, serial, what)?;
            }
            WORK_GUN => {
                let (serial, what, shots) = args::<(u16, u8, u8)>(data)?;
                answer(out, self.work_firearm(srv, serial, what, shots));
            }
            SHELVE => {
                let (locker, chamber, net, waiting) = args::<(u32, u32, Option<u32>, Option<(i8, u16, u16)>)>(data)?;
                let (locker, chamber) = (locker as usize, chamber as usize);
                if let Some(net) = net {
                    self.shelve(net, locker, chamber);
                }
                if let Some((kind, serial, ammo)) = waiting {
                    self.shelve_unspawned(srv, locker, chamber, (ItemType::from_i32(kind.into())?, serial, ammo));
                }
            }
            UNSHELVE => {
                let (locker, chamber, serial) = args::<(u32, u32, u16)>(data)?;
                self.unshelve(locker as usize, chamber as usize, serial);
            }
            RULES => {
                type Waves = [([f32; 2], f32, [i8; 2], f32); 4];
                let (candies, candy_cooldown, pocket_delay, zones, waves) = args::<(i32, f32, [f32; 2], Vec<([f32; 3], [f32; 3])>, Waves)>(data)?;
                let rules = &mut self.plugins.rules;
                (rules.candies, rules.candy_cooldown, rules.pocket_delay) = (candies, finite(candy_cooldown).into(), pocket_delay.map(finite));
                rules.escape_zones = zones.into_iter().map(|(centre, half)| (centre.map(finite), half.map(finite))).collect();
                for (i, (rules, (shares, size, roles, extra))) in rules.waves.iter_mut().zip(waves).enumerate() {
                    if let Some(share) = self.auth.config.wave_size.get_mut(i) {
                        *share = finite(size).max(0.);
                    }
                    let [special, common] = roles.map(Role::from_i8);
                    (rules.shares, rules.size, rules.extra) = (shares.map(finite), finite(size).max(0.), finite(extra));
                    rules.roles = [special.unwrap_or(rules.roles[0]), common.unwrap_or(rules.roles[1])];
                }
            }
            RENAME => {
                let (which, name) = args::<(u8, String)>(data)?;
                match which {
                    0 => self.auth.config.server_name = name,
                    _ => {
                        self.auth.config.player_list_title = name;
                        self.refresh_title(srv);
                    }
                }
            }
            RAGE => {
                let (player, what, target, value) = args::<(u32, u8, u32, f32)>(data)?;
                here(self, player)?;
                self.command_scp096(srv, player, what, target, finite(value))?;
            }
            GROUPS => {
                type Row = (String, String, String, bool, bool, u64, u8, u8);
                let (given, groups, members) = args::<(bool, Vec<Row>, Vec<(String, String)>)>(data)?;
                self.plugins.lab.groups_given = given;
                let group = |(name, text, color, cover, hidden, bits, kick_power, required_kick_power)| {
                    (name, crate::permissions::Group { text, color, cover, hidden, bits, kick_power, required_kick_power })
                };
                self.permissions.give(groups.into_iter().map(group).collect(), members.into_iter().collect());
                // What a plugin writes into a group counts for those who have it.
                for (name, group) in self.sessions.values_mut().filter_map(|s| s.group.as_mut()) {
                    if let Some(now) = self.permissions.named(name) {
                        *group = now.clone();
                    }
                }
            }
            LISTS => {
                let (on, asked, whitelist, reserved) = args::<(bool, bool, Vec<String>, Vec<String>)>(data)?;
                if let Some(store) = &self.auth.moderation {
                    store.set_lists(whitelist, reserved, on, asked);
                }
            }
            MUTE_USER => {
                let (user, intercom, muted) = args::<(String, bool, bool)>(data)?;
                if let Some(Err(e)) = self.auth.moderation.as_ref().map(|m| m.set_muted(&user, intercom, muted)) {
                    tracing::warn!("Could not save the mute of {user}: {e}");
                }
            }
            DUMMY_GAIT => {
                let (id, gait) = args::<(u32, u8)>(data)?;
                if self.is_dummy(id) {
                    self.set_dummy_gait(id, gait);
                }
            }
            _ => {
                unread();
                return None;
            }
        }
        Some(())
    }
    /// Bans or kicks somebody like a plugin wants it, whose patches of the game's code have seen it already.
    fn lab_ban(&mut self, srv: &mut Server, issuer: Option<u32>, name: Option<String>, player: u32, seconds: i64, reason: &str) -> bool {
        self.plugins.lab.past = true;
        // He may have left before his turn came.
        let issuer = issuer.filter(|id| self.sessions.contains_key(id) || self.host == Some(*id));
        let who = name.as_deref().map(|name| (0, name, u64::MAX, u8::MAX));
        let done = self.speaking(who, |world| world.ban_player(srv, issuer, player, seconds, reason).is_ok());
        self.plugins.lab.past = false;
        done
    }
    fn read_damage(&mut self, (amount, hitbox, attacker, penetration, what, force, data): Hurt<'_>) -> Option<DamageHandler> {
        let attacker = attacker.map_or_else(Footprint::default, |id| self.footprint(id));
        let hitbox = Hitbox::from_index(hitbox.into()).unwrap_or_default();
        DamageHandler::read(&mut NetworkReader::new(data), finite(amount), hitbox, attacker, finite(penetration), (what, point(force.into()))).ok().flatten()
    }
    /// Damage a plugin made.
    pub(super) fn lab_damage(&mut self, hurt: Hurt<'_>) -> Option<DamageHandler> {
        let read = self.read_damage(hurt);
        if read.is_none() {
            tracing::warn!("A plugin made damage of a kind that only the game can make. It is left out.");
        }
        read
    }
    /// The damage a plugin put in the place of the one it was asked about.
    pub(crate) fn lab_other_damage(&mut self) -> Option<DamageHandler> {
        let back = std::mem::take(&mut self.plugins.lab.back);
        let hurt = postcard::from_bytes::<Hurt<'_>>(&back).ok()?;
        self.lab_damage(hurt)
    }
}
