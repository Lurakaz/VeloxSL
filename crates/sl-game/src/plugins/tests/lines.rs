//! Lines that LabAPI plugins run, and in whose name.
use super::*;
use crate::{plugins::lab::{lines::{call, LATER}, PATCHED}, query::QueryRights, round::CommandSender};
use api_types::*;
use sl_plugin::{events::{PlayerChangingRole, PlayerSpawning}, host::Nested};

type Reply = Option<(bool, String)>;
/// Whoever a plugin speaks for.
type Named = Option<(u32, String, u64, u8)>;

/// Stands in for .NET with three commands: one that tells who runs it, and two of the game that a plugin patched.
#[derive(Clone, Default)]
struct Speaking {
    told: Rc<Cell<bool>>,
    heard: Rc<RefCell<Vec<String>>>,
    /// What to do while the game asks about a role.
    during: Rc<RefCell<Vec<(Named, String)>>>,
}
fn ask<T: serde::de::DeserializeOwned>(server: &mut dyn Caller, id: u32, args: &impl serde::Serialize) -> T {
    let mut out = Vec::new();
    assert!(server.call(id, &postcard::to_stdvec(args).unwrap(), &mut out), "{id}");
    postcard::from_bytes(&out).unwrap()
}
fn run(server: &mut dyn Caller, who: &Named, line: &str, later: u32) -> Option<Reply> {
    ask(server, call::RUN, &(None::<u32>, who, later, true, line))
}
impl Nested for Speaking {
    fn listened(&self) -> Option<Vec<bool>> {
        None
    }
    fn emit(&self, event: usize, data: &mut Vec<u8>, server: &mut dyn Caller) -> bool {
        if event == LATER {
            let which = u32::from_le_bytes(data[..].try_into().unwrap());
            let (who, line) = self.during.borrow()[which as usize].clone();
            let answer = run(server, &who, &line, 99);
            self.heard.borrow_mut().push(format!("{which}: {:?}", answer.unwrap()));
        } else if event == PlayerSpawning::INDEX {
            for (i, (who, line)) in self.during.borrow().iter().enumerate() {
                assert_eq!(run(server, who, line, i as u32), None, "the game waits");
            }
        }
        false
    }
    fn tick(&self, _: f64, _: f32, _: &mut dyn Caller) {}
    fn commands(&self) -> Option<[Vec<Command>; 3]> {
        let commands = vec![Command::new("whoruns"), Command::new("mute").permission(PATCHED), Command::new("god").permission(PATCHED)];
        (!self.told.replace(true)).then(|| [Vec::new(), commands, Vec::new()])
    }
    fn command(&self, list: usize, call: &CommandCall, server: &mut dyn Caller) -> Option<Result<String, String>> {
        let who: Option<(u32, u64, String, u64, u8)> = ask(server, call::WHO, &());
        self.heard.borrow_mut().push(format!("{} by {:?}", call.name, who));
        match &*call.name {
            "whoruns" => Some(Ok("fine".into())),
            "mute" => Some(Err("not today".into())),
            // The patch lets the game do it, in the name of whoever ran the command.
            _ => {
                let named: Named = who.map(|(id, _, name, permissions, power)| (id, name, permissions, power));
                let own: Option<Reply> = ask(server, call::OWN, &(call.player.map(|p| p.0), named, 0u32, list as u8, &call.name, &call.args));
                let (success, text) = own.unwrap()?;
                Some(if success { Ok(format!("{text} (seen)")) } else { Err(format!("{text} (seen)")) })
            }
        }
    }
    fn message(&self, _: Player, _: &[u8], _: &mut dyn Caller) {}
    fn stop(&self, _: &mut dyn Caller) {}
    fn describe(&self, _: &mut dyn Caller) -> String {
        String::new()
    }
    fn wants_shutdown(&self) -> bool {
        false
    }
}
/// Runs a line for a plugin outside of any event.
fn now(l: &mut Lobby, who: &Named, line: &str) -> Reply {
    let mut reply = None;
    l.world.with_lab(&mut l.server, |_, server| reply = run(server, who, line, 0));
    l.drain();
    reply.unwrap()
}
async fn speaking() -> (Lobby, Speaking) {
    let mut l = lobby(2).await;
    let plugin = Speaking::default();
    let host = plugin.clone();
    l.world.start_lab(&mut l.server, |_| Some(Rc::new(host)));
    (l, plugin)
}
const BY_EFFECTS: u64 = 1 << 27;

#[tokio::test]
async fn nobody_may_do_more_in_the_name_of_somebody_else() {
    let (mut l, plugin) = speaking().await;
    let target = l.world.player_id(l.players[1]).unwrap();
    let ban = format!("ban {target} 1h bad");
    let refused = |r: Reply| r.is_some_and(|(success, text)| !success && text.contains("You don't have permissions"));
    let panel = |rights| Some((5, "panel".to_owned(), rights, 0));
    assert!(refused(now(&mut l, &panel(0), &ban)));
    assert!(refused(now(&mut l, &panel(BY_EFFECTS), &ban)));
    assert!(refused(now(&mut l, &panel(0), "reloadconfig")));
    assert!(l.world.sessions.contains_key(&l.players[1]));
    // The plugin's own commands learn who it is.
    assert_eq!(now(&mut l, &panel(BY_EFFECTS), "whoruns"), Some((true, "fine".into())));
    assert_eq!(now(&mut l, &None, "whoruns"), Some((true, "fine".into())));
    assert_eq!(plugin.heard.take(), [format!("whoruns by {:?}", Some((5, 0, "panel", BY_EFFECTS, 0))), "whoruns by None".into()]);
    // The server itself may do everything, also while somebody with fewer rights runs a command.
    l.world.query_authenticated(7, "bot (192.0.2.4:5)".into(), QueryRights::default());
    l.world.query_command(&mut l.server, 7, "/whoruns");
    assert_eq!(plugin.heard.take(), [format!("whoruns by {:?}", Some((0, 7, "bot (192.0.2.4:5)", 0, 0)))]);
    assert!(l.world.query.who().is_none());
    assert_eq!(now(&mut l, &None, "nosuchthing"), None);
}

#[tokio::test]
async fn what_waits_for_the_game_keeps_its_order_and_its_name() {
    let (mut l, plugin) = speaking().await;
    l.world.plugins.lab.listened = vec![false; PlayerSpawning::INDEX + 1];
    l.world.plugins.lab.listened[PlayerSpawning::INDEX] = true;
    let panel = Some((5, "panel".to_owned(), 0, 0));
    *plugin.during.borrow_mut() = vec![(None, "whoruns".into()), (panel, "whoruns".into()), (None, "nosuchthing".into())];
    let a = Player(l.players[0]);
    l.plugin(|| a.set_role(RoleTypeId::ClassD, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL));
    l.world.run_plugin_jobs(&mut l.server);
    let fine = r#"Some((true, "fine"))"#;
    let who = format!("whoruns by {:?}", Some((5, 0, "panel", 0, 0)));
    assert_eq!(plugin.heard.take(), ["whoruns by None".to_owned(), format!("0: {fine}"), who, format!("1: {fine}"), "2: None".into()]);
}

#[tokio::test]
async fn what_waits_for_one_question_waits_for_the_next_as_well() {
    let (mut l, plugin) = speaking().await;
    l.world.plugins.lab.listened = vec![false; PlayerSpawning::INDEX + 1];
    l.world.plugins.lab.listened[PlayerSpawning::INDEX] = true;
    *plugin.during.borrow_mut() = vec![(None, "whoruns".into())];
    for id in l.players.clone() {
        let role = crate::roles::PlayerRoleManager { role: crate::roles::RoleTypeId::ClassD, flags: SpawnFlags::ALL.0, ..Default::default() };
        l.world.server_set_role(&mut l.server, id, role);
        assert!(plugin.heard.borrow().is_empty());
    }
    l.world.run_plugin_jobs(&mut l.server);
    let one = ["whoruns by None", r#"0: Some((true, "fine"))"#];
    assert_eq!(plugin.heard.take(), [one, one].concat());
}

#[tokio::test]
async fn plugins_come_before_the_commands_they_patched() {
    let (mut l, plugin) = speaking().await;
    let n = l.players[0];
    let id = l.world.player_id(l.players[1]).unwrap().to_string();
    let admin = |l: &mut Lobby, name: &str, rights: u64| {
        l.world.sessions.get_mut(&n).unwrap().permissions = rights;
        l.world.admin_command(&mut l.server, CommandSender::Player(n), name, &[&id])
    };
    assert_eq!(admin(&mut l, "mute", u64::MAX), Some((false, "not today".into())));
    assert!(!l.world.sessions[&l.players[1]].mutes.blocks(false));
    let (success, text) = admin(&mut l, "GOD", u64::MAX).unwrap();
    assert!(success && text.starts_with("Done!") && text.ends_with("(seen)"), "{text}");
    let (success, text) = admin(&mut l, "god", 0).unwrap();
    assert!(!success && text.contains("You don't have permissions"), "{text}");
    assert_eq!(plugin.heard.take(), ["mute by None", "GOD by None", "god by None"]);
    // They are no commands of their own, so nobody finds them twice in the lists.
    assert!(l.world.plugin_commands(false).iter().all(|c| c.required_permission() != Some(PATCHED)));
}

#[tokio::test]
async fn what_nobody_listens_to_leaves_nothing_behind() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    l.world.plugins.lab.listened[sl_plugin::events::DoorDamaging::INDEX] = false;
    l.world.plugins.lab.listened[sl_plugin::events::DoorDamaged::INDEX] = false;
    assert!((0..l.world.doors.list.len()).any(|door| l.world.damage_door(&mut l.server, door, 1., 1, None)));
    let more = Rc::new(RefCell::new(None));
    let seen = more.clone();
    spy.on_more(move |_: &mut PlayerChangingRole, more| *seen.borrow_mut() = Some(more.clone()));
    let a = Player(l.players[0]);
    l.plugin(|| a.set_role(RoleTypeId::ClassD, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL));
    assert_eq!(more.borrow_mut().take(), Some(Vec::new()));
}

#[tokio::test]
async fn a_plugin_gives_another_role_while_somebody_gets_one() {
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let (a, b) = (Player(l.players[0]), Player(l.players[1]));
    l.plugin(|| a.set_role(RoleTypeId::Scientist, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL));
    // It answers with a role of its own, and that is there when the call returns. What happens because of it is heard first.
    let seen = Rc::new(RefCell::new(Vec::new()));
    let log = seen.clone();
    spy.on(move |e: &mut PlayerChangingRole| {
        if e.player == a && e.role == RoleTypeId::ClassD {
            e.allowed = false;
            a.set_scale(Vec3::new(0.5, 0.5, 0.5));
            a.set_role(RoleTypeId::Tutorial, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL);
            log.borrow_mut().push((a.role(), a.scale().x));
            b.set_role(RoleTypeId::Scientist, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL);
        }
    });
    l.plugin(|| a.set_role(RoleTypeId::ClassD, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL));
    assert_eq!(*seen.borrow(), [(RoleTypeId::Tutorial, 0.5)]);
    let role = |p: Player| l.world.current_role(p.0).unwrap().role;
    assert_eq!((role(a), role(b)), (crate::roles::RoleTypeId::Tutorial, crate::roles::RoleTypeId::Scientist));
}

#[tokio::test]
async fn who_loses_his_items_while_he_dies_drops_nothing() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let a = Player(l.players[0]);
    l.plugin(|| a.set_role(RoleTypeId::ClassD, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL));
    for loses in [false, true] {
        l.plugin(|| {
            a.set_role(RoleTypeId::ClassD, RoleChangeReason::RemoteAdmin, SpawnFlags::ALL);
            a.clear_items();
            a.give(0, ItemType::Coin);
        });
        spy.on(move |_: &mut sl_plugin::events::PlayerDying| {
            if loses {
                a.clear_items();
            }
        });
        let coin = |l: &Lobby, net: &u32| l.world.pickup(*net).is_some_and(|p| p.info.kind == crate::inventory::ItemType::Coin);
        let coins = |l: &Lobby| l.world.inventory.pickups.bodies.keys().filter(|net| coin(l, net)).count();
        let before = coins(&l);
        l.plugin(|| a.kill("test"));
        assert_eq!(coins(&l) - before, usize::from(!loses));
    }
}
