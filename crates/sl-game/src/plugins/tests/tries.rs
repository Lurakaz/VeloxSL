//! LabAPI's plugins hear of what players try, as in the game, even where it comes to nothing. The others do not.
use super::{lab::LabSpy, *};
use crate::{inventory::ItemType, plugins::more::*};
use sl_plugin::events::*;

const NOCLIP: &str = "PlayerRoles.FirstPersonControl.NetworkMessages.FpcNoclipToggleMessage";

fn frame(l: &mut Lobby) {
    crate::Game::update(&mut l.world, &mut l.server, 0.05);
    l.server.begin_frame();
    l.drain();
}

#[tokio::test]
async fn the_key_for_noclip_is_heard_from_everybody() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    let flies = |l: &Lobby| l.world.stats(a).unwrap().has_flag(crate::stats::admin::NOCLIP);
    l.receive(a, NOCLIP, &[]);
    let asked = spy.took::<PlayerTogglingNoclip>();
    assert!(matches!(asked[..], [PlayerTogglingNoclip { allowed: false, enabled: true, .. }]), "{asked:?}");
    assert!(!flies(&l) && spy.took::<PlayerToggledNoclip>().is_empty());
    // A plugin can let him.
    spy.on(|e: &mut PlayerTogglingNoclip| e.allowed = true);
    l.receive(a, NOCLIP, &[]);
    frame(&mut l);
    assert!(flies(&l));
    assert_eq!(spy.took::<PlayerToggledNoclip>().len(), 1);
}

#[tokio::test]
async fn cuffs_that_cannot_be_are_heard_of() {
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let (a, b) = (l.players[0], l.players[1]);
    l.set_role(a, Role::ClassD);
    l.set_role(b, Role::Scientist);
    for id in [a, b] {
        l.server.identity_mut(id).unwrap().position = [0., 500., 0.];
    }
    if crate::V14 {
        return;
    }
    // Nobody is tied up without a weapon, and nobody released who is not.
    l.world.uptime += 1.;
    l.world.receive_disarm(&mut l.server, a, b, true);
    assert_eq!(spy.took::<PlayerCuffing>().len(), 1);
    assert!(!l.world.is_disarmed(b) && spy.took::<PlayerCuffed>().is_empty());
    l.world.set_disarmed(&mut l.server, b, Some(a));
    l.world.set_disarmed(&mut l.server, a, Some(0));
    let could = Rc::new(Cell::new(true));
    let says = could.clone();
    spy.on_more(move |_: &mut PlayerUncuffing, more| says.set(more[0] != 0));
    l.world.uptime += 1.;
    l.world.receive_disarm(&mut l.server, a, b, false);
    assert!(!could.get() && l.world.is_disarmed(b));
}

#[tokio::test]
async fn a_plugin_lets_guards_escape() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::FacilityGuard);
    l.server.identity_mut(a).unwrap().position = crate::by_version([124., 289., 31.], [-20., 290., -70.]);
    l.world.age_motor(a, 20., true);
    l.world.update_escapes(&mut l.server);
    let asked = spy.took::<PlayerEscaping>();
    assert_eq!(asked.iter().map(|e| (e.old, e.role, e.scenario)).collect::<Vec<_>>(), [(Role::FacilityGuard, Role::None, api_types::EscapeScenario::None)]);
    assert_eq!(l.world.current_role(a).unwrap().role, Role::FacilityGuard);
    spy.on(|e: &mut PlayerEscaping| (e.role, e.scenario) = (Role::NtfSergeant, api_types::EscapeScenario::Custom));
    l.world.update_escapes(&mut l.server);
    assert_eq!(l.world.current_role(a).unwrap().role, Role::NtfSergeant);
    frame(&mut l);
    assert_eq!(spy.took::<PlayerEscaped>()[0].scenario, api_types::EscapeScenario::Custom);
}

#[tokio::test]
async fn healing_comes_before_the_damage_it_is_asked_about() {
    use crate::{damage::DamageHandler, stats::StatId::Health};
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    l.world.deal_damage(&mut l.server, a, DamageHandler::universal(60., crate::damage::translations::FALLDOWN));
    spy.on(move |_: &mut PlayerHurting| api_types::Player(a).set_health(90.));
    l.world.deal_damage(&mut l.server, a, DamageHandler::universal(20., crate::damage::translations::FALLDOWN));
    frame(&mut l);
    assert_eq!(l.world.stats(a).unwrap().cur(Health), 70.);
}

#[tokio::test]
async fn shots_at_friends_are_heard_of() {
    use crate::damage::{DamageHandler, Firearm, Kind};
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let (a, b) = (l.players[0], l.players[1]);
    l.set_role(a, Role::NtfPrivate);
    l.set_role(b, Role::NtfSergeant);
    let shot = DamageHandler::new(Kind::Firearm(Firearm::default()), 30., l.world.footprint(a));
    assert!(!l.world.deal_damage(&mut l.server, b, shot));
    frame(&mut l);
    let hurt = spy.took::<PlayerHurt>();
    assert_eq!(hurt.iter().map(|e| (e.player.0, e.attacker.map(|p| p.0), e.damage.amount)).collect::<Vec<_>>(), [(b, Some(a), 0.)]);
}

#[tokio::test]
async fn what_is_thrown_away_is_dropped_first() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    let serial = l.world.server_add_item(&mut l.server, a, ItemType::Coin).unwrap();
    let order = Rc::new(RefCell::new(Vec::new()));
    let note = |name: &'static str| {
        let order = order.clone();
        move || order.borrow_mut().push(name)
    };
    let (dropped, throwing) = (note("dropped"), note("throwing"));
    spy.on(move |_: &mut PlayerDroppedItem| dropped());
    spy.on(move |e: &mut ItemThrowing| {
        throwing();
        e.allowed = false;
    });
    l.world.cmd_drop_item(&mut l.server, a, serial, true);
    frame(&mut l);
    assert!(order.borrow().contains(&"throwing"));
    // It comes back to whoever may not throw it.
    assert!(l.world.inventory(a).unwrap().items.get(serial).is_some());
    assert!(spy.took::<ItemThrown>().is_empty());
    spy.on(|_: &mut ItemThrowing| ());
    l.world.cmd_drop_item(&mut l.server, a, serial, true);
    frame(&mut l);
    assert_eq!(spy.took::<ItemThrown>().len(), 1);
    assert!(l.world.inventory(a).unwrap().items.get(serial).is_none());
}

#[tokio::test]
async fn all_ammunition_somebody_loses_is_heard_of() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    l.world.server_add_ammo(a, ItemType::Ammo9x19, 35);
    let has = l.world.inventory(a).unwrap().cur_ammo(ItemType::Ammo9x19);
    l.world.server_drop_everything(&mut l.server, a);
    frame(&mut l);
    let asked = spy.took::<PlayerDroppingAmmo>();
    assert_eq!(asked.iter().map(|e| (e.kind, e.amount)).collect::<Vec<_>>(), [(ItemType::Ammo9x19, has)]);
    assert_eq!(spy.took::<PlayerDroppedAmmo>().iter().map(|e| e.amount).sum::<u16>(), has);
    // And kept if a plugin wants that.
    l.world.server_add_ammo(a, ItemType::Ammo9x19, 35);
    spy.on(|e: &mut PlayerDroppingAmmo| e.allowed = false);
    l.world.server_drop_everything(&mut l.server, a);
    assert_eq!(l.world.inventory(a).unwrap().cur_ammo(ItemType::Ammo9x19), has);
}

#[tokio::test]
async fn mutes_name_who_gave_the_command() {
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let (a, b) = (l.players[0], l.players[1]);
    let who = Rc::new(Cell::new(None));
    let says = who.clone();
    spy.on_more(move |_: &mut PlayerMuting, more| says.set(postcard::from_bytes::<Option<u32>>(more).unwrap()));
    l.world.set_mute(&mut l.server, b, false, true, false, Some(Some(a))).unwrap();
    assert_eq!(who.get(), Some(a));
    assert_eq!(spy.took::<PlayerMuting>().len(), 1);
    // The game says nothing of what plugins do themselves.
    l.world.set_mute(&mut l.server, b, false, false, false, None).unwrap();
    frame(&mut l);
    assert!(spy.took::<PlayerUnmuting>().is_empty() && spy.took::<PlayerUnmuted>().is_empty());
}

#[tokio::test]
async fn whoever_is_dead_gets_nothing_and_plugins_hear_that() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    frame(&mut l);
    assert_eq!(spy.took::<PlayerReceivingLoadout>().len(), 1);
    l.world.server_set_role(&mut l.server, a, crate::roles::PlayerRoleManager { role: Role::Spectator, ..Default::default() });
    let got = spy.took::<PlayerReceivingLoadout>();
    assert_eq!(got.iter().map(|e| e.items.len()).collect::<Vec<_>>(), [0]);
}

#[tokio::test]
async fn an_empty_magazine_is_heard_of_too() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.set_role(a, Role::ClassD);
    let gun = l.world.server_add_item(&mut l.server, a, ItemType::GunCOM15).unwrap();
    l.world.server_select_item(&mut l.server, a, gun);
    for _ in 0..80 {
        frame(&mut l);
    }
    // Without ammunition there is nothing to load.
    let index = crate::inventory::firearms::reloader(ItemType::GunCOM15);
    let message = crate::inventory::firearms::autosync(gun, ItemType::GunCOM15, index, &[0]);
    l.receive(a, "InventorySystem.Items.Autosync.AutosyncMessage", &message.as_slice()[2..]);
    let asked = spy.took::<PlayerReloading>();
    assert_eq!(asked.iter().map(|e| e.allowed).collect::<Vec<_>>(), [false]);
}
