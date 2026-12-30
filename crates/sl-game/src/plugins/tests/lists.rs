//! Lists of the game that LabAPI's plugins write into.
use super::*;
use crate::inventory::ItemType;

const EATEN: u32 = 279;
const LOADOUTS: u32 = 280;
const HIDDEN: u32 = 281;

fn act(l: &mut Lobby, id: u32, args: &impl serde::Serialize) -> bool {
    l.world.lab_act(&mut l.server, id, &postcard::to_stdvec(args).unwrap(), &mut Vec::new())
}

#[tokio::test]
async fn plugins_decide_what_everybody_starts_with() {
    let mut l = lobby(1).await;
    let a = l.players[0];
    let has = |l: &Lobby| {
        let inventory = l.world.inventory(a).unwrap();
        let ammo: Vec<_> = inventory.ammo.iter().copied().filter(|a| a.1 != 0).collect();
        (inventory.items.iter().map(|i| i.1.kind).collect::<Vec<_>>(), ammo)
    };
    l.world.server_grant_loadout(&mut l.server, a, Role::Scientist, true);
    assert_eq!(has(&l).0, [ItemType::KeycardScientist, ItemType::Medkit]);
    // What is no item is left out.
    let wanted = vec![(Role::ClassD as i8, vec![ItemType::Coin as i32, -1, 9999], vec![(ItemType::Ammo9x19 as i32, 12u16)])];
    assert!(act(&mut l, LOADOUTS, &wanted));
    l.world.server_grant_loadout(&mut l.server, a, Role::ClassD, true);
    assert_eq!(has(&l), (vec![ItemType::Coin], vec![(ItemType::Ammo9x19, 12)]));
    // A role that is not in the list any more gets nothing.
    l.world.server_grant_loadout(&mut l.server, a, Role::Scientist, true);
    assert_eq!(has(&l), (vec![], vec![]));
}

#[tokio::test]
async fn plugins_say_which_bodies_were_eaten() {
    let mut l = lobby(2).await;
    l.set_role(l.players[0], Role::ClassD);
    let id = l.players[0];
    l.world.deal_damage(&mut l.server, id, crate::damage::DamageHandler::universal(-1., crate::damage::translations::SCP173));
    let body = *l.world.deaths.ragdolls.keys().next().unwrap();
    assert!(act(&mut l, EATEN, &(body, true)) && l.world.deaths.ragdolls[&body].consumed);
    assert!(act(&mut l, EATEN, &(body, false)) && !l.world.deaths.ragdolls[&body].consumed);
    // Nobody minds a body that is gone.
    act(&mut l, EATEN, &(u32::MAX, true));
}

#[tokio::test]
async fn plugins_find_what_waits_behind_doors() {
    let mut l = lobby(1).await;
    l.world.generate_layout(&mut l.server, 1);
    l.world.place_spawnables(&mut l.server);
    let waiting = |l: &Lobby| {
        let mut all: Vec<_> = l.world.inventory.distributor.waiting().collect();
        all.sort_by_key(|w| w.0);
        all
    };
    let all = waiting(&l);
    assert!(all.len() > 20, "{}", all.len());
    // One is taken away, one lies somewhere else, and one where there is no place.
    let (gone, moved, nowhere) = (all[0].0, all[1].0, all[2].0);
    let place = |at: [f32; 3]| Some((at, [0f32, 0., 0., 2.]));
    let before = l.world.inventory.distributor.changes;
    assert!(act(&mut l, HIDDEN, &(gone, None::<([f32; 3], [f32; 4])>)));
    assert!(act(&mut l, HIDDEN, &(moved, place([1., 300., 2.]))));
    assert!(act(&mut l, HIDDEN, &(nowhere, place([f32::NAN, 1e30, 0.]))));
    act(&mut l, HIDDEN, &(gone, place([0.; 3])));
    assert_eq!(l.world.inventory.distributor.changes, before + 1);
    let left = waiting(&l);
    assert_eq!(left.len(), all.len() - 1);
    let of = |serial| left.iter().find(|w| w.0 == serial).map(|w| (w.2, w.3));
    assert_eq!((of(gone), of(moved)), (None, Some(([1., 300., 2.], [0., 0., 0., 1.]))));
    assert!(of(nowhere).unwrap().0.iter().all(|v| v.is_finite()));
    // Whoever opens the doors finds the rest.
    let known = l.world.inventory.pickups.bodies.len();
    l.world.inventory.distributor.opened.extend(0..l.world.doors.list.len());
    l.world.spawn_for_opened_doors(&mut l.server);
    assert_eq!(l.world.inventory.pickups.bodies.len(), known + left.len());
    assert_eq!(waiting(&l), []);
    let there = |l: &Lobby, at: [f32; 3]| l.world.inventory.pickups.bodies.values().filter(|b| <[f32; 3]>::from(b.position) == at).count();
    assert_eq!(there(&l, [1., 300., 2.]), 1);
}
