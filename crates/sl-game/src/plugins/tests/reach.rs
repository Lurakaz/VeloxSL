//! Events that need more than a player to come up.
use super::*;
use crate::{plugins::more::{BanReplaced, BanReplacing}, test_support::Store};
use api_types::*;
use sl_auth::bans::BanHandler;

/// Tells the game who left, like the server does.
struct Leaving<'a>(&'a mut World, bool);
impl sl_core::EntityStore for Leaving<'_> {
    fn has_changes(&self, _: u32, _: usize) -> bool {
        false
    }
    fn serialize(&mut self, _: u32, _: usize, _: &mut sl_mirror::NetworkWriter, _: bool) -> sl_mirror::Result<()> {
        Ok(())
    }
    fn clear_changes(&mut self, _: u32, _: usize) {}
    fn deserialize_client(&mut self, _: u32, _: usize, _: &mut sl_mirror::NetworkReader<'_>) -> sl_mirror::Result<()> {
        Ok(())
    }
    fn mark_dirty(&mut self, _: u32, _: usize) {}
}
impl sl_core::App for Leaving<'_> {
    fn on_disconnected(&mut self, srv: &mut Server, conn: &mut sl_core::Connection) {
        crate::Game::on_leaving(self.0, srv, conn, self.1);
    }
}

#[tokio::test]
async fn whoever_leaves_drops_what_they_carry() {
    for (drops, role, left) in [(true, Role::ClassD, 1), (false, Role::ClassD, 0), (true, Role::Spectator, 0)] {
        let mut l = lobby(2).await;
        let id = l.players[0];
        l.set_role(id, role);
        l.plugin(|| {
            Player(id).clear_items();
            Player(id).give_item(ItemType::KeycardO5);
        });
        let cards = |l: &mut Lobby| l.plugin(|| map::pickups().into_iter().filter(|p| p.kind() == ItemType::KeycardO5).count());
        assert_eq!(cards(&mut l), 0);
        l.server.on_transport_disconnected(0, &mut Leaving(&mut l.world, drops));
        assert_eq!(cards(&mut l), left, "{drops} {role:?}");
        l.players.remove(0);
    }
}

fn who(country: &str) -> Applicant {
    Applicant { user_id: "1@steam".into(), ip: "192.0.2.1".into(), country: country.into(), fits: true, ..Default::default() }
}
#[tokio::test]
async fn labapi_plugins_know_all_about_who_joins() {
    let mut l = lobby(1).await;
    let lab = LabSpy::new(&mut l);
    let someone = |fits| Applicant { fits, expiration: 77, flags: 3, signature: vec![1, 2], position: 9, ..who("BR") };
    // Without a word from a plugin the slot decides.
    assert_eq!(l.world.may_join(&mut l.server, &someone(true)), Welcome::Yes);
    assert_eq!(l.world.may_join(&mut l.server, &someone(false)), Welcome::Full);
    let answer = std::rc::Rc::new(std::cell::RefCell::new((true, None::<(Vec<u8>, bool)>)));
    let given = answer.clone();
    lab.on_more(move |_: &mut PlayerPreAuthenticating, more| {
        let (_, _, expiration, flags, signature, _, _, position) = postcard::from_bytes::<(bool, bool, i64, u8, Vec<u8>, String, Vec<u8>, u32)>(more).unwrap();
        assert_eq!((expiration, flags, signature, position), (77, 3, vec![1, 2], 9));
        *more = postcard::to_stdvec(&*given.borrow()).unwrap();
    });
    assert_eq!(l.world.may_join(&mut l.server, &someone(false)), Welcome::Yes);
    answer.borrow_mut().0 = false;
    assert_eq!(l.world.may_join(&mut l.server, &someone(true)), Welcome::Full);
    answer.borrow_mut().1 = Some((vec![6, 5], true));
    assert_eq!(l.world.may_join(&mut l.server, &someone(true)), Welcome::Refused { data: vec![6, 5], at_once: true });
}
#[tokio::test]
async fn who_joins_and_who_leaves() {
    let mut l = lobby(2).await;
    let spy = Spy::new(&mut l);
    assert!(l.world.plugins_ask_who_joins());
    assert_eq!(l.world.may_join(&mut l.server, &who("BR")), Welcome::Yes);
    spy.on(|e: &mut PlayerPreAuthenticating| {
        if e.country == "BR" {
            e.reason = format!("{} may not", e.user_id);
            e.cancel();
        }
    });
    assert_eq!(l.world.may_join(&mut l.server, &who("BR")), Welcome::No("1@steam may not".into()));
    assert_eq!(l.world.may_join(&mut l.server, &who("PT")), Welcome::Yes);

    // The second player never got past the login.
    l.world.sessions.get_mut(&l.players[1]).unwrap().user = None;
    for peer in 0..2 {
        l.server.on_transport_disconnected(peer, &mut Leaving(&mut l.world, false));
    }
    let left: Vec<_> = spy.took::<PlayerLeft>().iter().map(|e| e.player).collect();
    assert_eq!(left, [Player(l.players[0])]);
    l.players.clear();
    l.world.stop_plugins(&mut l.server);
    assert_eq!(spy.names().last(), Some(&"ServerShutdown"));
}

#[tokio::test]
async fn bans_are_shown_changed_and_refused() {
    use api_types::server;
    let mut l = lobby(1).await;
    let spy = Spy::new(&mut l);
    let dir = std::env::temp_dir().join(format!("sl-plugin-bans-{}", rand::random::<u64>()));
    l.world.auth.moderation = Some(std::sync::Arc::new(Store(BanHandler::open(&dir).unwrap())));
    let banned = |l: &Lobby| l.world.auth.moderation.as_ref().unwrap().banned("7@steam");
    spy.on(|e: &mut BanIssuing| e.ban.reason = "Rewritten".into());
    l.world.issue_ban(&mut l.server, BanKind::UserId, "7@steam", ("Somebody", "Me"), "Reason", 60).unwrap();
    assert!(banned(&l));
    let issued = spy.took::<BanIssued>();
    assert_eq!((issued[0].ban.reason.as_str(), issued[0].ban.expires - issued[0].ban.issued), ("Rewritten", 60));
    // LabAPI has events of its own for a ban that is there already.
    let lab = LabSpy::new(&mut l);
    lab.on(|e: &mut BanReplacing| e.allowed = false);
    let again = |l: &mut Lobby| l.world.issue_ban(&mut l.server, BanKind::UserId, "7@steam", ("Somebody", "Me"), "Reason", 90).unwrap();
    again(&mut l);
    assert!(spy.took::<BanIssued>().is_empty());
    lab.on(|e: &mut BanReplacing| e.ban.issuer = "You".into());
    again(&mut l);
    assert_eq!(spy.took::<BanIssued>()[0].ban.issuer, "You");
    l.world.run_plugin_jobs(&mut l.server);
    let replaced = lab.took::<BanReplaced>();
    let lasted = |ban: &api_types::Ban| ban.expires - ban.issued;
    assert_eq!((replaced.len(), lasted(&replaced[0].old), lasted(&replaced[0].ban)), (1, 60, 90));
    spy.on(|e: &mut BanRevoking| e.cancel());
    l.plugin(|| server::unban(BanKind::UserId, "7@steam"));
    assert!(banned(&l) && spy.took::<BanRevoked>().is_empty());
    spy.on(|_: &mut BanRevoking| {});
    l.plugin(|| server::unban(BanKind::UserId, "7@steam"));
    assert!(!banned(&l));
    let revoked = spy.took::<BanRevoked>();
    assert_eq!((revoked[0].kind, revoked[0].id.as_str()), (BanKind::UserId, "7@steam"));
    std::fs::remove_dir_all(dir).ok();
}

#[tokio::test]
async fn ammo_drops_as_plugins_like() {
    let mut l = lobby(1).await;
    let spy = Spy::new(&mut l);
    let a = Player(l.players[0]);
    l.set_role(a.0, Role::NtfSergeant);
    let drop = |l: &mut Lobby, amount: u16| {
        let mut payload = vec![ItemType::Ammo9x19 as u8];
        payload.extend(amount.to_le_bytes());
        l.command(a.0, crate::inventory::INVENTORY, "System.Void InventorySystem.Inventory::CmdDropAmmo(System.Byte,System.UInt16)", &payload);
        l.plugin(|| a.ammo(ItemType::Ammo9x19))
    };
    l.plugin(|| a.set_ammo(ItemType::Ammo9x19, 40));
    spy.on(|e: &mut PlayerDroppingAmmo| e.cancel());
    assert_eq!(drop(&mut l, 30), 40);
    assert!(spy.took::<PlayerDroppedAmmo>().is_empty());
    spy.on(|e: &mut PlayerDroppingAmmo| e.amount /= 2);
    assert_eq!(drop(&mut l, 30), 25);
    let dropped = spy.took::<PlayerDroppedAmmo>();
    assert_eq!((dropped.len(), dropped[0].amount), (1, 15));
    assert_eq!(l.plugin(|| dropped[0].pickup.kind()), ItemType::Ammo9x19);
}

#[tokio::test]
async fn noclip_can_be_forbidden() {
    let mut l = lobby(1).await;
    let spy = Spy::new(&mut l);
    let a = Player(l.players[0]);
    l.set_role(a.0, Role::Tutorial);
    let press = |l: &mut Lobby| {
        l.receive(a.0, "PlayerRoles.FirstPersonControl.NetworkMessages.FpcNoclipToggleMessage", &[]);
        l.plugin(|| a.is_noclipping())
    };
    assert!(!press(&mut l) && spy.took::<PlayerTogglingNoclip>().is_empty());
    l.plugin(|| a.allow_noclip(true));
    spy.on(|e: &mut PlayerTogglingNoclip| e.cancel());
    assert!(!press(&mut l) && spy.took::<PlayerToggledNoclip>().is_empty());
    spy.on(|_: &mut PlayerTogglingNoclip| {});
    assert!(press(&mut l) && !press(&mut l));
    let toggled: Vec<_> = spy.took::<PlayerToggledNoclip>().iter().map(|e| e.enabled).collect();
    assert_eq!(toggled, [true, false]);
}

#[tokio::test]
async fn waves_come_as_plugins_say() {
    let mut l = lobby(4).await;
    let spy = Spy::new(&mut l);
    l.world.force_round_start(&mut l.server);
    let hubs = l.players.clone();
    let spectate = |l: &mut Lobby| hubs.iter().for_each(|&id| l.set_role(id, Role::Spectator));
    let alive = |l: &mut Lobby| l.plugin(|| hubs.iter().filter(|&&id| Player(id).role() != Role::Spectator).count());
    spectate(&mut l);
    spy.on(|e: &mut WaveRespawning| e.cancel());
    l.world.spawn_wave(&mut l.server, 0);
    assert_eq!((spy.took::<WaveRespawning>()[0].players.len(), alive(&mut l)), (4, 0));
    assert!(spy.took::<WaveRespawned>().is_empty());

    // Whoever is there twice comes once, and nobody comes who is not on the server.
    let two = [hubs[0], hubs[1]].map(Player);
    spy.on(move |e: &mut WaveRespawning| e.players = vec![two[0], two[1], Player(u32::MAX), two[0]]);
    l.world.spawn_wave(&mut l.server, 0);
    assert_eq!(alive(&mut l), 2);
    let respawned = spy.took::<WaveRespawned>();
    assert_eq!((respawned[0].wave, respawned[0].players.as_slice()), (WaveKind::ALL[0], &two[..]));

    // Without anybody to respawn there is nothing to ask.
    hubs.iter().for_each(|&id| l.set_role(id, Role::ClassD));
    spy.names();
    l.world.spawn_wave(&mut l.server, 0);
    assert!(spy.took::<WaveRespawning>().is_empty() && spy.took::<WaveRespawned>().is_empty());
}
