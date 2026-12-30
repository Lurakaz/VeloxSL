//! Doors, lockers and workstations that LabAPI's plugins add to the map.
use super::*;
use crate::{inventory::ItemType, plugins::lab::values::kind, state};

const SPAWN: u32 = 209;
const DESTROY: u32 = 211;
const UNSPAWN: u32 = 242;
const STOCK: u32 = 277;
/// The numbers of the prefabs, which are the same in both versions.
const OFFICE_DOOR: u32 = 1883254029;
const HEAVY_DOOR: u32 = 2295511789;
const BULKHEAD: u32 = 2176035362;
const GATE: u32 = 4046276968;
const RACK: u32 = 3352879624;
const WORKSTATION: u32 = 1783091262;
const EXPERIMENTAL: u32 = 2372810204;
/// Above the surface, where nothing else is, and not too far away from the map for things that lie there.
const AT: [f32; 3] = [40., 350., 0.];

fn frame(l: &mut Lobby) {
    crate::Game::update(&mut l.world, &mut l.server, 1. / 60.);
    l.server.begin_frame();
    l.drain();
}
/// A round that is on and does not end, with everything in it that belongs to the map.
async fn started(players: usize) -> Lobby {
    let mut l = lobby(players).await;
    l.world.layout.expire_structures();
    l.world.round.round_lock = true;
    l.world.force_round_start(&mut l.server);
    wait(&mut l, 2);
    l
}
fn wait(l: &mut Lobby, frames: usize) {
    for _ in 0..frames {
        frame(l);
    }
}
/// Waits until a door looks after itself, which a new one does not at once, and is as open as it should be.
fn settle(l: &mut Lobby, door: usize) {
    wait(l, 260);
    for _ in 0..900 {
        if !l.world.doors.allow_interacting(door) {
            frame(l);
        }
    }
    assert!(l.world.doors.allow_interacting(door));
}
fn act(l: &mut Lobby, id: u32, args: &impl serde::Serialize) {
    assert!(l.world.lab_act(&mut l.server, id, &postcard::to_stdvec(args).unwrap(), &mut Vec::new()), "{id}");
}
/// What Copies.Spawn of the bridge sends for something that is no pickup.
fn add(l: &mut Lobby, asset: u32, at: [f32; 3], states: &[(u8, &[u8])]) -> u32 {
    // The gate is only as large as the others at this scale.
    add_sized(l, asset, at, if asset == GATE { [0.58591; 3] } else { [1.; 3] }, states)
}
fn add_sized(l: &mut Lobby, asset: u32, at: [f32; 3], scale: [f32; 3], states: &[(u8, &[u8])]) -> u32 {
    let id = l.server.reserve_net_id();
    act(l, SPAWN, &(id, asset, (at, [0f32, 0., 0., 1.], scale), states, None::<(i8, u16, f32, u8, Option<u16>)>, false));
    id
}
/// Whether a locker is one of those that hold uniforms and are filled in another way.
fn personnel(l: &Lobby, locker: usize) -> bool {
    l.world.inventory.lockers.sort(locker) == Some(sl_plugin::types::LockerKind::Personnel)
}
/// The number of the newest door.
fn newest(l: &Lobby) -> usize {
    l.world.doors.len() - 1
}
fn is_open(l: &Lobby, door: usize) -> bool {
    l.world.door_values(door)[0] != 0.
}
/// Somebody at `at` presses the buttons of a door until one of them does something.
fn press(l: &mut Lobby, id: u32, at: [f32; 3], net: u32, door: usize) {
    // Whoever stands up here falls, and that ends badly.
    l.set_role(id, Role::ClassD);
    l.server.identity_mut(id).unwrap().position = at;
    let before = is_open(l, door);
    for collider in 0..8 {
        if is_open(l, door) == before {
            l.interact(id, net, collider);
        }
    }
}
/// Whether something is between the two sides of a door at [`AT`].
fn closed(l: &Lobby, at: [f32; 3]) -> bool {
    l.world.layout.scene.blocks([at[0], at[1] + 1.2, at[2] - 1.5], [0., 0., 3.])
}

#[tokio::test]
async fn doors_of_plugins_work_like_those_of_the_map() {
    for asset in [OFFICE_DOOR, HEAVY_DOOR, BULKHEAD, GATE] {
        let mut l = started(2).await;
        let [a, b] = [l.players[0], l.players[1]];
        let known = l.world.doors.len();
        let net = add(&mut l, asset, AT, &[]);
        let door = newest(&l);
        assert_eq!((l.world.doors.len(), l.world.doors.list[door].primary()), (known + 1, (net, 0)));
        assert!(!is_open(&l, door) && l.server.identity(net).unwrap().asset_id == asset);
        settle(&mut l, door);
        assert!(closed(&l, AT), "{asset}");
        // Whoever is far away cannot use it, and whoever stands next to it can.
        let button = l.world.doors.list[door].buttons().next().unwrap();
        press(&mut l, a, [AT[0], AT[1] + 40., AT[2]], net, door);
        assert!(!is_open(&l, door));
        press(&mut l, a, button, net, door);
        assert!(is_open(&l, door), "{asset}");
        settle(&mut l, door);
        assert!(!closed(&l, AT), "{asset}");
        press(&mut l, a, button, net, door);
        assert!(!is_open(&l, door));
        // The rights a plugin wants for it.
        l.world.set_lab_value(&mut l.server, kind::DOOR, door as u32, 2, 4.).unwrap();
        settle(&mut l, door);
        press(&mut l, a, button, net, door);
        assert!(!is_open(&l, door));
        // Another one in the same place, once this one is gone, knows nothing of it.
        act(&mut l, UNSPAWN, &net);
        frame(&mut l);
        assert!(l.server.identity(net).is_none() && !closed(&l, AT) && l.world.doors.list[door].primary() == (0, 0));
        press(&mut l, a, button, net, door);
        let open: Vec<u8> = l.world.doors.list[known].vars.extra.iter().map(|_| 0).collect();
        let state = [&[1u8, 0, 0, 0][..], &open[..if asset == OFFICE_DOOR || asset == HEAVY_DOOR { 2 } else { 1 }]].concat();
        let again = add(&mut l, asset, AT, &[(0, &state)]);
        let second = newest(&l);
        assert!(second == door + 1 && is_open(&l, second), "{asset}");
        settle(&mut l, second);
        assert!(!closed(&l, AT));
        press(&mut l, b, button, again, second);
        assert!(!is_open(&l, second) && !is_open(&l, door));
        settle(&mut l, second);
        assert!(closed(&l, AT));
        act(&mut l, DESTROY, &again);
        wait(&mut l, 60);
        assert!(!closed(&l, AT));
    }
}

#[tokio::test]
async fn lockers_of_plugins_hold_what_the_plugin_wants() {
    let mut l = started(1).await;
    let a = l.players[0];
    l.set_role(a, Role::NtfCaptain);
    let known = l.world.inventory.lockers.count();
    let coins = (ItemType::Coin as i32, 99, 1, 1, 1);
    let net = add(&mut l, RACK, AT, &[]);
    let chambers = l.world.inventory.lockers.chambers(known).unwrap();
    act(&mut l, STOCK, &(net, vec![coins], 0i32, 0i32, vec![Vec::<i32>::new(); chambers]));
    frame(&mut l);
    let inside = |l: &Lobby, c: usize| l.world.inventory.lockers.contents(known, c).unwrap();
    for c in 0..chambers {
        let (there, waiting) = inside(&l, c);
        let kinds: Vec<i8> = there.iter().map(|&p| l.world.pickup(p).unwrap().info.kind as i8).chain(waiting.iter().map(|w| w.1)).collect();
        assert_eq!(kinds, [ItemType::Coin as i8], "{c}");
    }
    // Opened by a plugin, what was inside lies there and can be taken.
    l.world.open_chamber(&mut l.server, known, 0, true);
    wait(&mut l, 30);
    let there = inside(&l, 0).0;
    assert!(there.len() == 1 && l.world.pickup(there[0]).is_some());
    act(&mut l, DESTROY, &net);
    wait(&mut l, 30);
    assert!(l.world.pickup(there[0]).is_none() && l.server.identity(net).is_none());
    assert!(!l.world.inventory.lockers.contains(net) && l.world.inventory.lockers.count() == known + 1);
    // Without a word of the plugin it gets what this kind always has.
    add(&mut l, RACK, AT, &[]);
    frame(&mut l);
    let filled = (0..chambers).any(|c| l.world.inventory.lockers.contents(known + 1, c).is_some_and(|(a, b)| a.len() + b.len() > 0));
    assert!(filled);
    // Every other kind does what the plugin wants as well.
    for asset in crate::World::addable() {
        let locker = l.world.inventory.lockers.count();
        let net = add(&mut l, asset, AT, &[]);
        if l.world.inventory.lockers.count() == locker {
            continue;
        }
        let chambers = l.world.inventory.lockers.chambers(locker).unwrap();
        act(&mut l, STOCK, &(net, vec![coins], 0i32, 0i32, vec![Vec::<i32>::new(); chambers]));
        frame(&mut l);
        let all: Vec<_> = (0..chambers).map(|c| l.world.inventory.lockers.contents(locker, c).unwrap()).map(|(a, b)| a.len() + b.len()).collect();
        // The one for experimental weapons only has places for those.
        let special = asset == EXPERIMENTAL || personnel(&l, locker);
        assert!(special || all.iter().all(|&n| n == 1), "{asset} {all:?}");
    }
}

#[tokio::test]
async fn workstations_of_plugins_start_when_somebody_uses_them() {
    let mut l = started(1).await;
    let a = l.players[0];
    l.set_role(a, Role::NtfCaptain);
    let status = |l: &Lobby, net: u32| l.world.stations().find(|s| s.0 == net).map(|s| s.1);
    let off = add(&mut l, WORKSTATION, AT, &[(0, &[4]), (1, &[4])]);
    let on = add(&mut l, WORKSTATION, [AT[0] + 50., AT[1], AT[2]], &[]);
    // A plugin says with another number that nobody can use it.
    assert_eq!((status(&l, off), status(&l, on)), (Some(4), Some(0)));
    for (net, at, then) in [(off, AT[0], 4), (on, AT[0] + 50., 1)] {
        l.server.identity_mut(a).unwrap().position = [at, AT[1] + 1., AT[2]];
        for collider in 0..4 {
            l.interact(a, net, collider);
        }
        assert_eq!(status(&l, net), Some(then));
        let shown = (0..2).find_map(|c| l.world.get::<state::Workstation>(net, c)).unwrap().status;
        assert_eq!(shown, then);
    }
    act(&mut l, DESTROY, &on);
    act(&mut l, DESTROY, &off);
    assert_eq!((status(&l, off), status(&l, on)), (None, None));
}

#[tokio::test]
async fn everything_the_map_is_made_of_can_come_and_go() {
    let mut l = started(1).await;
    let all = World::addable();
    assert!(all.len() > 30 && all.contains(&GATE));
    let (doors, lockers) = (l.world.doors.len(), l.world.inventory.lockers.count());
    for round in 0..2 {
        let nets: Vec<u32> = all.iter().enumerate().map(|(i, &asset)| add(&mut l, asset, [i as f32 * 12. - 200., 360., 0.], &[(0, &[1, 2, 3])])).collect();
        wait(&mut l, 90);
        for (net, asset) in nets.iter().zip(&all) {
            assert_eq!(l.server.identity(*net).map(|i| i.asset_id), Some(*asset), "{round}");
        }
        for i in doors..l.world.doors.len() {
            l.world.set_lab_value(&mut l.server, kind::DOOR, i as u32, 0, 1.).unwrap();
        }
        wait(&mut l, 30);
        for net in nets {
            act(&mut l, DESTROY, &net);
        }
        wait(&mut l, 30);
    }
    assert!(l.world.doors.len() > doors && l.world.inventory.lockers.count() > lockers);
    // The next round has none of them.
    l.world.generate_layout(&mut l.server, 1);
    frame(&mut l);
}

#[tokio::test]
async fn doors_are_as_large_as_the_plugin_wants() {
    let mut l = started(1).await;
    // From the middle of the door to its side.
    let width = |l: &Lobby, at: [f32; 3]| (0..200).take_while(|&i| l.world.layout.scene.blocks([at[0] + i as f32 * 0.05, at[1] + 1.2, at[2] - 3.], [0., 0., 6.])).count();
    let wide = [AT[0] + 40., AT[1], AT[2]];
    add(&mut l, OFFICE_DOOR, AT, &[]);
    let usual = newest(&l);
    add_sized(&mut l, OFFICE_DOOR, wide, [3., 1., 1.], &[]);
    let larger = newest(&l);
    settle(&mut l, larger);
    let (one, three) = (width(&l, AT), width(&l, wide));
    assert!(one > 10 && three.abs_diff(3 * one) <= 3, "{one} {three}");
    for door in [usual, larger] {
        l.world.set_lab_value(&mut l.server, kind::DOOR, door as u32, 0, 1.).unwrap();
    }
    settle(&mut l, larger);
    assert_eq!((width(&l, AT), width(&l, wide)), (0, 0));
    // Its buttons are farther apart as well.
    let apart = |l: &Lobby, door: usize, at: [f32; 3]| l.world.doors.list[door].buttons().map(|b| (b[0] - at[0]).abs()).fold(0., f32::max);
    assert!((apart(&l, larger, wide) - 3. * apart(&l, usual, AT)).abs() < 0.01);
}
