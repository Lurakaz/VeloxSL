//! What LabAPI's plugins write into the game's objects, what they find there, and events that come from more than one place.
use super::{lab::LabSpy, *};
use crate::{
    inventory::{AddReason, ItemType},
    plugins::{lab::values::kind, more::*, Point},
    stats::StatId,
};
use sl_config::GameConfig;
use sl_plugin::events::*;

const GIVE: u32 = 271;
const SET_ABILITY: u32 = 272;
const PICKUP_OWNER: u32 = 273;
const PERMISSIONS: u32 = 274;
const GRANT_EXPERIENCE: u32 = 275;
const PLACE: u32 = 276;

fn frame(l: &mut Lobby) {
    crate::Game::update(&mut l.world, &mut l.server, 0.05);
    l.server.begin_frame();
    l.drain();
}
fn act(l: &mut Lobby, id: u32, args: &impl serde::Serialize) -> Vec<u8> {
    let mut out = Vec::new();
    assert!(l.world.lab_act(&mut l.server, id, &postcard::to_stdvec(args).unwrap(), &mut out), "{id}");
    out
}

#[tokio::test]
async fn every_way_out_has_its_events() {
    let yaml = "ff_detector_life_action: ban\nff_detector_life_kills: 1\nff_detector_life_ban_time: 1m\nff_detector_life_bankick_reason: Teamkilling";
    let config = GameConfig {
        afk_time: 90.,
        afk_kick_message: "AFK".into(),
        ip_banning: true,
        ..GameConfig::from_yaml(&sl_config::YamlConfig::from_text(yaml), &Default::default(), 0)
    };
    let mut l = Lobby::new(3, config).await;
    let spy = LabSpy::new(&mut l);
    let [a, b, c] = [l.players[0], l.players[1], l.players[2]];
    for id in [a, b, c] {
        l.set_role(id, Role::Scientist);
    }
    // Whoever does nothing for too long. A plugin can put in a word for him.
    spy.on(|e: &mut PlayerKicking| e.allowed = e.reason != "AFK");
    l.world.update_afk(&mut l.server, 1.);
    l.world.update_afk(&mut l.server, 90.);
    let mut asked: Vec<_> = spy.took::<PlayerKicking>().into_iter().map(|e| (e.player.0, e.issuer, e.reason)).collect();
    asked.sort_by_key(|k| k.0);
    assert_eq!(asked, [a, b, c].map(|id| (id, None, "AFK".to_owned())));
    frame(&mut l);
    assert_eq!(spy.took::<AfkKicking>().len(), 3);
    assert!(spy.took::<PlayerKicked>().is_empty());
    // By a command.
    l.world.kick_player(&mut l.server, Some(b), c, "Bye");
    l.world.run_plugin_jobs(&mut l.server);
    let kicked = spy.took::<PlayerKicked>();
    assert_eq!((kicked[0].player.0, kicked[0].issuer.map(|p| p.0), kicked[0].reason.as_str()), (c, Some(b), "Bye"));
    // The detector for shots at friends bans, also somebody who has left already.
    let dir = std::env::temp_dir().join(format!("sl-ways-out-{}", rand::random::<u64>()));
    l.world.auth.moderation = Some(std::sync::Arc::new(crate::test_support::Store(sl_auth::bans::BanHandler::open(&dir).unwrap())));
    let kill = crate::damage::DamageHandler::new(crate::damage::Kind::Firearm(Default::default()), 40., l.world.footprint(a));
    spy.on_more(|e: &mut PlayerBanning, more| {
        assert_eq!(more[1..], postcard::to_stdvec(&Some("7@steam")).unwrap());
        e.seconds = 120;
        more.clear();
    });
    l.world.sessions.get_mut(&a).unwrap().user = Some("7@steam".into());
    l.world.friendly_fire(&mut l.server, b, &kill, true);
    l.world.run_plugin_jobs(&mut l.server);
    let banned = spy.took::<PlayerBanned>();
    assert_eq!((banned[0].player.0, banned[0].issuer, banned[0].seconds, banned[0].reason.as_str()), (a, None, 120, "Teamkilling"));
    assert_eq!(spy.took::<BanIssued>().iter().map(|e| e.ban.expires - e.ban.issued).collect::<Vec<_>>(), [120, 120]);
    assert!(l.world.auth.moderation.as_ref().unwrap().banned("7@steam"));
    std::fs::remove_dir_all(dir).unwrap();
}

#[tokio::test]
async fn plugins_choose_what_role_somebody_is_shown_with() {
    let mut l = lobby(3).await;
    let spy = LabSpy::new(&mut l);
    let [a, b, c] = [l.players[0], l.players[1], l.players[2]];
    // Whoever joins gets to know all roles at once, as they are.
    frame(&mut l);
    // A looks like a doctor, with some health the plugin made up.
    let asked = Rc::new(RefCell::new(Vec::new()));
    let notes = asked.clone();
    spy.on_point(&mut l, Point::Posing, move |data| {
        let (receiver, roles): (u32, Vec<(u32, i8)>) = postcard::from_bytes(data).unwrap();
        notes.borrow_mut().extend(roles.iter().map(|r| (receiver, r.0, r.1)));
        let shown: Vec<(i8, Vec<u8>)> = roles.iter().map(|&(id, role)| if id == a && receiver != a { (Role::Scp049 as i8, vec![7, 8]) } else { (role, vec![]) }).collect();
        *data = postcard::to_stdvec(&shown).unwrap();
    });
    l.drain();
    l.set_role(a, Role::ClassD);
    let sync = "PlayerRoles.RoleSyncInfo";
    for (id, role, more) in [(a, Role::ClassD, false), (b, Role::Scp049, true), (c, Role::Scp049, true)] {
        let messages = l.outgoing(id, sync);
        let [message] = messages.as_slice() else { panic!("{messages:?}") };
        assert_eq!((&message[2..6], message[6] as i8), (&a.to_le_bytes()[..], role as i8));
        assert_eq!(message[7..].starts_with(&[7, 8]), more, "{message:?}");
    }
    assert!(asked.borrow().contains(&(b, a, Role::ClassD as i8)));
    // Later on nothing changes as long as the plugin says the same.
    l.set_role(b, Role::Scientist);
    l.drain();
    for _ in 0..3 {
        frame_without_drain(&mut l);
    }
    let again: Vec<_> = l.outgoing(b, sync).into_iter().filter(|m| m[2..6] == a.to_le_bytes()).collect();
    assert!(again.is_empty(), "{again:?} {:?}", asked.borrow());
}
fn frame_without_drain(l: &mut Lobby) {
    crate::Game::update(&mut l.world, &mut l.server, 0.05);
    l.server.begin_frame();
}

#[tokio::test]
async fn doors_say_what_happens_to_them() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let (a, door) = (l.players[0], 0);
    l.set_role(a, Role::Tutorial);
    // Doors that have just appeared stay quiet for 255 frames.
    for _ in 0..260 {
        frame(&mut l);
    }
    spy.took::<DoorActed>();
    spy.took::<DoorLockSet>();
    let open = l.world.door_values(door)[0] != 0.;
    l.world.door_set_target(door, !open);
    for _ in 0..3 {
        frame(&mut l);
    }
    let acted: Vec<_> = spy.took::<DoorActed>().into_iter().filter(|e| e.door.0 == door as u32).map(|e| (e.action, e.player)).collect();
    assert_eq!(acted, [(u8::from(open), None)]);
    // The first lock and the last one are more than a change.
    for (reason, on) in [(2, true), (8, true), (8, false), (2, false), (2, false)] {
        l.world.door_change_lock(door, reason, on);
    }
    frame(&mut l);
    let acted: Vec<_> = spy.took::<DoorActed>().into_iter().filter(|e| e.door.0 == door as u32).map(|e| e.action).collect();
    assert_eq!(acted, [3, 4, 4]);
    let locks: Vec<_> = spy.took::<DoorLockSet>().into_iter().map(|e| (e.reason, e.on)).collect();
    assert_eq!(locks, [(2, true), (8, true), (8, false), (2, false), (2, false)]);
    l.world.trigger_door_event(crate::layout::doors::OpenerEvent::WarheadStart);
    frame(&mut l);
    assert_eq!(spy.took::<DoorsTriggered>()[0].kind, 0);
}

#[tokio::test]
async fn abilities_take_over_what_plugins_write() {
    let mut l = lobby(2).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    let now = l.server.local_time();
    let write = |l: &mut Lobby, class: &str, field: &str, value: f64, start: f64| {
        let id = l.players[0];
        act(l, SET_ABILITY, &(id, class, field, value, start)) == [1]
    };
    l.set_role(a, Role::Scp049);
    assert!(write(&mut l, "Scp049CallAbility", "Cooldown", now + 7., now));
    assert!(!write(&mut l, "Scp096ChargeAbility", "Cooldown", now + 7., now), "of another role");
    assert!(!write(&mut l, "Scp049CallAbility", "Cooldown", f64::NAN, now));
    l.set_role(a, Role::Scp096);
    assert!(write(&mut l, "Scp096StateController", "RageState", 2., 0.));
    assert_eq!(l.world.rage_096(a), Some(crate::Scp096State::Enraged));
    assert!(write(&mut l, "Scp096StateController", "RageState", 0., 0.));
    assert_eq!(l.world.rage_096(a), Some(crate::Scp096State::Calm));
    // Only somebody in a rage can charge.
    assert!(!write(&mut l, "Scp096StateController", "AbilityState", 1., 0.));
    l.set_role(a, Role::Scp173);
    assert!(write(&mut l, "Scp173BlinkTimer", "_totalCooldown", 9., 0.) && write(&mut l, "Scp173BreakneckSpeedsAbility", "IsActive", 1., 0.));
    l.set_role(a, Role::Scp079);
    assert!(write(&mut l, "Scp079TeslaAbility", "_nextUseTime", now + 3., 0.) && write(&mut l, "Scp079DoorLockChanger", "_cooldown", now + 3., now));
    l.set_role(a, Role::ClassD);
    assert!(!write(&mut l, "Scp079TeslaAbility", "_nextUseTime", now, 0.));
}

#[tokio::test]
async fn the_parts_of_artificial_health_can_be_changed() {
    let mut l = lobby(1).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    let code = l.world.stats_mut(a).add_ahp_process(40., 75., 0., 0.7, 0., true) as u32;
    let get = |l: &Lobby, field| l.world.lab_value(&l.server, kind::PROCESS, code, field);
    assert_eq!((get(&l, 0), get(&l, 1), get(&l, 3).map(|v| v as f32)), (Some(40.), Some(75.), Some(0.7)));
    l.world.set_lab_value(&mut l.server, kind::PROCESS, code, 0, 55.).unwrap();
    frame(&mut l);
    assert_eq!((get(&l, 0), l.world.stats(a).unwrap().cur(StatId::Ahp)), (Some(55.), 55.));
    l.world.stats_mut(a).kill_ahp_process(code as i32);
    assert_eq!((get(&l, 0), l.world.set_lab_value(&mut l.server, kind::PROCESS, code, 0, 5.)), (None, None));
}

#[tokio::test]
async fn plugins_know_the_screen_and_the_eyes_of_a_player() {
    let mut l = lobby(1).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    let ratio = |l: &Lobby| l.world.lab_value(&l.server, kind::PERSON, a, 13).unwrap() as f32;
    assert_eq!(ratio(&l), 1.);
    l.command(a, 17, "System.Void AspectRatioSync::CmdSetAspectRatio(System.Single)", &(16f32 / 9.).to_le_bytes());
    assert_eq!(ratio(&l), 16. / 9.);
    // Nobody has eyes who has no body.
    assert_eq!(l.world.eyes(a), None);
    l.set_role(a, Role::ClassD);
    let [height, up] = l.world.eyes(a).unwrap();
    assert!((0.3..1.2).contains(&height) && up.abs() < 1., "{height} {up}");
}

#[tokio::test]
async fn an_item_comes_with_what_its_reason_says() {
    let mut l = lobby(1).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    let give = |l: &mut Lobby, serial: u32, kind: ItemType, reason: AddReason| act(l, GIVE, &(a, serial, kind as u8, reason as u8, 0u32));
    give(&mut l, 900, ItemType::GunCOM15, AddReason::AdminCommand);
    give(&mut l, 901, ItemType::GunCOM15, AddReason::Undefined);
    let items = &l.world.inventory(a).unwrap().items;
    assert_eq!((items.get(900).unwrap().reason, items.get(901).unwrap().reason), (AddReason::AdminCommand, AddReason::Undefined));
}

#[tokio::test]
async fn effects_last_as_long_as_plugins_say() {
    let mut l = lobby(1).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    let (effect, scp1853) = (api_types::Effect::MovementBoost as usize, api_types::Effect::Scp1853 as usize);
    let total = |l: &Lobby| l.world.lab_value(&l.server, kind::EFFECT, a, effect as u8).unwrap();
    assert_eq!(total(&l), 0.);
    l.world.set_timed_effect(a, effect, 20, 30.);
    assert_eq!(total(&l), 30.);
    // What is left changes, how long it was meant to last does not.
    l.world.set_lab_value(&mut l.server, kind::EFFECT, a, effect as u8, 4.).unwrap();
    let left = l.world.get::<crate::state::PlayerEffectsController>(a, 2).unwrap().time_left(effect);
    assert_eq!((total(&l), left), (30., 4.));
    // SCP-1853 changes its strength by itself, and still ends in time. It has a limit, too.
    l.world.set_timed_effect(a, scp1853, 200, 1.);
    assert_eq!(l.world.effect(a, scp1853), 20);
    for _ in 0..10 {
        frame(&mut l);
    }
    assert_eq!(l.world.effect(a, scp1853), 4);
    for _ in 0..15 {
        frame(&mut l);
    }
    assert_eq!(l.world.effect(a, scp1853), 0);
}

#[tokio::test]
async fn plugins_change_gates_rights_and_owners() {
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let [a, b] = [l.players[0], l.players[1]];
    // Only gates whose numbers a plugin changed have others.
    let gate = l.world.lab_value(&l.server, kind::TESLA, 0, 1);
    if gate.is_some() {
        l.world.set_lab_value(&mut l.server, kind::TESLA, 0, 1, 9.).unwrap();
        l.world.set_lab_value(&mut l.server, kind::TESLA, 0, 4, 2.5).unwrap();
        let numbers = |i: u32| [1, 2, 3, 4].map(|f| l.world.lab_value(&l.server, kind::TESLA, i, f).unwrap() as f32);
        assert_eq!((numbers(0), numbers(1)), ([9., 6.55, 0.75, 2.5], crate::tesla::USUAL));
    }
    assert_eq!(l.world.set_lab_value(&mut l.server, kind::TESLA, 900, 1, 9.), None);
    // What closing doors do to people, and the gate that opens later than the others.
    let crusher = l.world.hazards.triggers.crusher_values().next();
    if let Some((door, before)) = crusher {
        for (field, value) in [(1, 0.5), (2, 5.), (3, 1.)] {
            l.world.set_lab_value(&mut l.server, kind::CRUSHER, door as u32, field, value).unwrap();
        }
        assert_eq!(l.world.hazards.triggers.crusher_values().next(), Some((door, [before[0], 0.5, 5., 1.])));
    }
    assert_eq!(l.world.set_lab_value(&mut l.server, kind::CRUSHER, 9000, 1, 9.), None);
    if let Some(&(gate, ..)) = l.world.doors.timed.first() {
        l.world.force_round_start(&mut l.server);
        l.world.set_lab_value(&mut l.server, kind::TIMED, gate as u32, 0, 2.).unwrap();
        l.world.set_lab_value(&mut l.server, kind::TIMED, gate as u32, 1, 0.).unwrap();
        let locked = |l: &Lobby| l.world.door_values(gate)[1] != 0.;
        assert!(locked(&l));
        for _ in 0..180 {
            frame(&mut l);
        }
        assert!(!locked(&l) && l.world.doors.timed.is_empty());
    }
    act(&mut l, PERMISSIONS, &(a, 0x2001u64));
    assert_eq!(l.world.sessions[&a].permissions, 0x2001);
    // Who had a thing before, which the game asks when it hurts somebody.
    l.set_role(a, Role::ClassD);
    let coin = l.world.server_add_item(&mut l.server, a, ItemType::Coin).unwrap();
    l.world.server_drop_item(&mut l.server, a, coin);
    let net = *l.world.inventory.pickups.bodies.keys().find(|net| l.world.pickup(**net).is_some_and(|p| p.info.serial == coin)).unwrap();
    assert_eq!(l.world.inventory.pickups.bodies[&net].previous_owner, Some(a));
    act(&mut l, PICKUP_OWNER, &(net, Some(b)));
    assert_eq!(l.world.inventory.pickups.bodies[&net].previous_owner, Some(b));
    act(&mut l, PICKUP_OWNER, &(net, None::<u32>));
    assert_eq!(l.world.inventory.pickups.bodies[&net].previous_owner, None);
    // Plugins hide the start screen with a scale of 0. Whoever joins gets an object that way. Players and pickups have ways of their own.
    let screen = l.world.decon_id.unwrap().0;
    for (id, moves) in [(screen, true), (a, false), (net, false)] {
        let before = l.server.identity(id).unwrap().scale;
        act(&mut l, PLACE, &(id, ([1f32, 2., 3.], [0f32, 0., 0., 1.], [0f32; 3])));
        assert_eq!(l.server.identity(id).unwrap().scale, if moves { [0.; 3] } else { before });
    }
    // Experience a plugin gives is no reward, so nobody is asked.
    l.set_role(b, Role::Scp079);
    let before = l.world.computer_progress(b).unwrap().0;
    act(&mut l, GRANT_EXPERIENCE, &(b, 40u16, 3u8, -1i8));
    assert_eq!(l.world.computer_progress(b).unwrap().0, before + 40);
    assert!(spy.took::<Scp079GainingExperience>().is_empty());
    l.world.grant_exp(&mut l.server, b, 5, 3, Role::None);
    assert_eq!(spy.took::<Scp079GainingExperience>().len(), 1);
}
