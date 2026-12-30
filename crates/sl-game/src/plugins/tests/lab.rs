//! The plugins of LabAPI, as the game sees them.
use super::*;
use crate::plugins::more::{self, *};
use sl_plugin::host::Nested;

/// Stands in for them: listens to everything, takes notes and answers what the test wants.
#[derive(Clone, Default)]
pub(crate) struct LabSpy {
    seen: Rc<RefCell<Vec<Seen>>>,
    rules: Rc<RefCell<HashMap<usize, Rule>>>,
    /// The event to cancel whenever it comes.
    refused: Rc<Cell<Option<usize>>>,
    told: Rc<Cell<bool>>,
    /// Real plugins that listen as well, see [`Spy::follow_test`].
    real: Option<Rc<dyn Nested>>,
}
impl LabSpy {
    pub fn new(l: &mut Lobby) -> Self {
        let spy = Self { real: l.world.plugins.lab.host.take(), ..Default::default() };
        if let Ok(refused) = std::env::var("SL_REFUSE") {
            spy.refused.set(more::NAMES.iter().position(|n| *n == refused).map(|i| i + more::FIRST));
        }
        let host = spy.clone();
        l.world.start_lab(&mut l.server, |_| Some(Rc::new(host)));
        spy
    }
    /// What to do with an event, from now on.
    pub fn on<E: Event>(&self, mut f: impl FnMut(&mut E) + 'static) {
        self.on_more(move |event, more| {
            f(event);
            more.clear();
        });
    }
    /// The same with what only LabAPI's plugins get. What is in there at the end goes back.
    pub fn on_more<E: Event>(&self, mut f: impl FnMut(&mut E, &mut Vec<u8>) + 'static) {
        let rule = move |data: &mut Vec<u8>| {
            let (mut event, rest) = postcard::take_from_bytes(data).unwrap();
            let mut rest = rest.to_vec();
            f(&mut event, &mut rest);
            *data = postcard::to_stdvec(&event).unwrap();
            data.extend(rest);
        };
        self.rules.borrow_mut().insert(E::INDEX, Box::new(rule));
    }
    /// The same for a method of the game that plugins patched, or a delegate they filled.
    pub fn on_point(&self, l: &mut Lobby, point: crate::plugins::Point, f: impl FnMut(&mut Vec<u8>) + 'static) {
        l.world.plugins.lab.patch(point);
        self.rules.borrow_mut().insert(crate::plugins::lab::points::number(point), Box::new(f));
    }
    /// The events of a kind since the last look, as they were when they arrived.
    pub fn took<E: Event>(&self) -> Vec<E> {
        let mut found = Vec::new();
        self.seen.borrow_mut().retain(|(index, data)| {
            if *index == E::INDEX {
                found.push(postcard::take_from_bytes(data).unwrap().0);
            }
            *index != E::INDEX
        });
        found
    }
}
impl Nested for LabSpy {
    fn listened(&self) -> Option<Vec<bool>> {
        (!self.told.replace(true)).then(|| vec![true; more::FIRST + more::NAMES.len()])
    }
    fn emit(&self, event: usize, data: &mut Vec<u8>, server: &mut dyn Caller) -> bool {
        // Whether changes wait is only for real plugins.
        let (said, event) = (event, event & !crate::plugins::lab::FREE);
        if event >= more::FIRST + more::NAMES.len() {
            let rule = self.rules.borrow_mut().remove(&event);
            if let Some(mut rule) = rule {
                lend(server, || rule(data));
                self.rules.borrow_mut().entry(event).or_insert(rule);
                return true;
            }
            return self.real.as_ref().is_some_and(|real| real.emit(said, data, server));
        }
        if let Some(name) = event.checked_sub(more::FIRST).map(|i| more::NAMES[i]) {
            list(name);
        }
        if let Some(real) = &self.real {
            real.emit(said, &mut data.clone(), server);
        }
        self.seen.borrow_mut().push((event, data.clone()));
        let mut answered = false;
        // What it does can lead to the same event, which it does not hear then.
        let rule = self.rules.borrow_mut().remove(&event);
        if let Some(mut rule) = rule {
            lend(server, || rule(data));
            self.rules.borrow_mut().entry(event).or_insert(rule);
            answered = true;
        }
        if self.refused.get() == Some(event) {
            more::refuse(event, data);
            answered = true;
        }
        answered
    }
    fn tick(&self, now: f64, delta: f32, server: &mut dyn Caller) {
        if let Some(real) = &self.real {
            real.tick(now, delta, server);
        }
    }
    fn commands(&self) -> Option<[Vec<Command>; 3]> {
        None
    }
    fn command(&self, _: usize, _: &CommandCall, _: &mut dyn Caller) -> Option<Result<String, String>> {
        None
    }
    fn message(&self, _: Player, _: &[u8], _: &mut dyn Caller) {}
    fn stop(&self, server: &mut dyn Caller) {
        if let Some(real) = &self.real {
            real.stop(server);
        }
    }
    fn describe(&self, _: &mut dyn Caller) -> String {
        String::new()
    }
    fn wants_shutdown(&self) -> bool {
        false
    }
}

fn frame(l: &mut Lobby) {
    crate::Game::update(&mut l.world, &mut l.server, 0.05);
    l.server.begin_frame();
    l.drain();
}

#[tokio::test]
async fn passengers_of_elevators_come_and_go() {
    use api_types::*;
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    l.world.force_round_start(&mut l.server);
    let a = Player(l.players[0]);
    l.set_role(a.0, Role::ClassD);
    frame(&mut l);
    spy.took::<LiftPassenger>();
    let start = l.plugin(|| a.position());
    let inside: [f32; 3] = (l.world.layout.elevators[3].pose().translation.vector + rapier3d::prelude::Vector::y()).into();
    let card = l.plugin(|| {
        a.teleport(inside.into());
        Pickup::spawn_rotated(ItemType::KeycardO5, inside.into(), Quat::IDENTITY)
    });
    frame(&mut l);
    let came = spy.took::<LiftPassenger>();
    assert_eq!(came.iter().map(|e| (e.lift.0, e.player, e.inside)).filter(|e| e.1.is_some()).collect::<Vec<_>>(), [(3, Some(a), true)]);
    assert!(came.iter().any(|e| e.pickup == Some(card) && e.inside), "{came:?}");
    frame(&mut l);
    assert!(spy.took::<LiftPassenger>().is_empty());
    l.plugin(|| a.teleport(start));
    frame(&mut l);
    let left = spy.took::<LiftPassenger>();
    assert_eq!(left.iter().map(|e| (e.lift.0, e.player, e.inside)).collect::<Vec<_>>(), [(3, Some(a), false)]);
}

#[tokio::test]
async fn the_list_of_remote_admin_goes_by_the_plugins() {
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let n = l.players[0];
    let ids: Vec<i32> = l.players.iter().map(|&p| l.world.player_id(p).unwrap()).collect();
    let order = |l: &mut Lobby| {
        l.drain();
        l.world.sessions.get_mut(&n).unwrap().permissions = u32::MAX.into();
        l.world.player_list_with_plugins(&mut l.server, n, u32::MAX.into(), "1 0 0").map(|(text, _)| {
            let at = |id: i32| text.find(&format!("({id})")).unwrap();
            at(ids[0]) < at(ids[1])
        })
    };
    assert_eq!(order(&mut l), Some(true));
    spy.on(|e: &mut AdminListAsking| e.descending = true);
    assert_eq!(order(&mut l), Some(false));
    let asked = spy.took::<AdminListAsking>();
    assert!(asked[0].local && asked[0].global && asked[0].sorting == 0);
    spy.on(|e: &mut AdminListAsking| e.allowed = false);
    assert_eq!(order(&mut l), None);
}

#[tokio::test]
async fn attachments_go_by_the_plugins() {
    let mut l = lobby(1).await;
    let spy = LabSpy::new(&mut l);
    let n = l.players[0];
    let want = |l: &mut Lobby, code: u32| {
        let mut body = vec![crate::inventory::ItemType::GunE11SR as u8];
        body.extend(code.to_le_bytes());
        l.receive(n, "InventorySystem.Items.Firearms.Attachments.AttachmentsSetupPreference", &body);
        l.world.sessions[&n].settings.attachments.get(&body[0]).copied()
    };
    assert_eq!(want(&mut l, 5), Some(5));
    spy.on(|e: &mut AttachmentsWanting| e.allowed = false);
    assert_eq!(want(&mut l, 6), Some(5));
    spy.on(|e: &mut AttachmentsWanting| e.code = 9);
    assert_eq!(want(&mut l, 6), Some(9));
    l.world.run_plugin_jobs(&mut l.server);
    let told: Vec<_> = spy.took::<AttachmentsWanted>().iter().map(|e| (e.old, e.code)).collect();
    assert_eq!(told, [(0, 5), (5, 9)]);
}

/// NetworkServer.UnSpawn and Spawn, by which plugins change the size of things, and NetworkServer.Destroy of what belongs to the map.
#[tokio::test]
async fn objects_go_and_come_back() {
    use api_types::*;
    use sl_mirror::{messages::{ObjectDestroyMessage, SpawnMessage}, NetworkMessage, NetworkReader};
    let mut l = lobby(2).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    for id in l.players.clone() {
        let conn = l.conn(id);
        l.server.set_client_ready(conn, &mut l.world);
    }
    frame(&mut l);
    let act = |l: &mut Lobby, id: u32, args: Vec<u8>| {
        let mut out = Vec::new();
        assert!(l.world.lab_act(&mut l.server, id, &args, &mut out), "{id}");
        postcard::from_bytes::<bool>(&out).unwrap()
    };
    let one = |id: u32| postcard::to_stdvec(&id).unwrap();
    let gone = |l: &mut Lobby| {
        let all = l.outgoing(a, ObjectDestroyMessage::FULL_NAME);
        all.iter().map(|m| ObjectDestroyMessage::unpack(&mut NetworkReader::new(m)).unwrap().net_id).collect::<Vec<_>>()
    };
    let came = |l: &mut Lobby| {
        let all = l.outgoing(a, SpawnMessage::FULL_NAME);
        all.iter().map(|m| SpawnMessage::unpack(&mut NetworkReader::new(m)).map(|m| (m.net_id, m.position, m.scale)).unwrap()).collect::<Vec<_>>()
    };
    let place = |at: [f32; 3], size: f32| (at, [0f32, 0., 0., 1.], [size; 3]);

    // A pickup keeps what it is under its new number.
    let start = l.server.identity(a).unwrap().position;
    let item = l.plugin(|| Pickup::spawn_rotated(ItemType::GunE11SR, start.into(), Quat::IDENTITY)).0;
    let info = l.world.pickup(item).unwrap().info;
    l.drain();
    assert!(act(&mut l, 242, one(item)));
    assert_eq!(gone(&mut l), [item]);
    assert!(!act(&mut l, 242, one(item)), "it is gone already");
    frame(&mut l);
    let new = l.server.reserve_net_id();
    assert!(act(&mut l, 243, postcard::to_stdvec(&(item, new, place(start, 2.))).unwrap()));
    assert_eq!(came(&mut l), [(new, start, [2.; 3])]);
    assert!(l.server.identity(item).is_none() && l.world.pickup(item).is_none());
    assert_eq!(l.world.pickup(new).unwrap().info, info);
    for _ in 0..20 {
        frame(&mut l);
    }
    assert!(l.world.inventory.pickups.bodies.contains_key(&new) && act(&mut l, 211, one(new)));
    assert!(l.server.identity(new).is_none());

    // Something of the map comes back as itself, after a while.
    let (locker, _) = l.world.inventory.lockers.views()[0];
    l.drain();
    assert!(act(&mut l, 242, one(locker)));
    assert_eq!(gone(&mut l), [locker]);
    let unused = l.server.reserve_net_id();
    assert!(act(&mut l, 243, postcard::to_stdvec(&(locker, unused, place(start, 0.5))).unwrap()));
    assert!(came(&mut l).is_empty());
    let later = l.server.local_time() + 1.;
    while l.server.local_time() < later {
        crate::Game::update(&mut l.world, &mut l.server, 0.05);
        assert!(came(&mut l).iter().all(|c| c.0 != locker) || l.server.local_time() >= later);
        std::thread::sleep(std::time::Duration::from_millis(50));
        l.server.begin_frame();
    }
    crate::Game::update(&mut l.world, &mut l.server, 0.05);
    assert!(!l.server.identity(locker).unwrap().is_away());

    // What a plugin destroys is gone for good, and what is in it with it. The server goes on with its part.
    let filled = (0..l.world.inventory.lockers.count()).find(|&i| l.world.inventory.lockers.chamber(i, 0).is_some_and(|c| !c.2.is_empty()));
    let (locker, _) = l.world.inventory.lockers.views()[filled.unwrap()];
    let content = l.world.inventory.lockers.chamber(filled.unwrap(), 0).unwrap().2;
    assert!(act(&mut l, 211, one(locker)));
    assert!(content.iter().all(|net| l.world.pickup(*net).is_none()));
    assert!(l.server.identity(locker).unwrap().is_away());
    let doors: Vec<(u32, usize)> = l.world.doors.list.iter().map(|d| d.primary()).collect();
    let door = (0..doors.len()).find(|&i| l.world.layout.scene.leaves(doors[i].0, doors[i].1).iter().any(|leaf| leaf.1)).unwrap();
    let solid = |l: &Lobby| l.world.layout.scene.leaves(doors[door].0, doors[door].1).iter().any(|leaf| leaf.1);
    assert!(solid(&l) && act(&mut l, 211, one(doors[door].0)) && !solid(&l));
    l.plugin(|| Door(door as u32).set_open(true));
    for _ in 0..60 {
        frame(&mut l);
    }
    l.plugin(|| Door(door as u32).set_open(false));
    for _ in 0..60 {
        frame(&mut l);
    }
    assert!(!solid(&l), "it does not come back when it closes");
}

/// NetIdWaypoint: clients near a door of a plugin say where they are relative to it.
#[tokio::test]
async fn positions_can_be_relative_to_doors_of_plugins() {
    let mut l = lobby(1).await;
    let _spy = LabSpy::new(&mut l);
    let a = l.players[0];
    l.world.force_round_start(&mut l.server);
    l.set_role(a, Role::ClassD);
    frame(&mut l);
    let act = |l: &mut Lobby, id: u32, args: Vec<u8>| assert!(l.world.lab_act(&mut l.server, id, &args, &mut Vec::new()), "{id}");
    let at = l.server.identity(a).unwrap().position;
    let before = l.world.layout.relative(at, 0.).unwrap().waypoint;
    // An "HCZ BreakableDoor" right where the player is, and one far away with a lower number.
    let [far, near] = [(); 2].map(|_| l.server.reserve_net_id());
    let spawn = |id: u32, at: [f32; 3]| postcard::to_stdvec(&(id, 2295511789u32, (at, [0f32, 0., 0., 1.], [1f32; 3]), vec![(0u8, vec![0u8; 4])], None::<(i8, u16, f32, u8, Option<u16>)>, true)).unwrap();
    act(&mut l, 209, spawn(far, [at[0] + 60., at[1], at[2]]));
    act(&mut l, 209, spawn(near, at));
    let point = l.world.layout.relative(at, 0.).unwrap();
    assert!(point.waypoint != before && point.waypoint > 32 && point.relative == [0.; 3]);
    assert_eq!(l.world.layout.absolute(point.waypoint, [1., 0., 0.]), Some([at[0] + 1., at[1], at[2]]));
    // The one with the lower number goes. The other keeps its own until another one comes.
    let place = |l: &Lobby, id: u8| l.world.layout.absolute(id, [0.; 3]);
    act(&mut l, 211, postcard::to_stdvec(&far).unwrap());
    assert_eq!((place(&l, point.waypoint), place(&l, point.waypoint - 1)), (Some(at), None));
    let third = l.server.reserve_net_id();
    act(&mut l, 209, spawn(third, [at[0], at[1] + 40., at[2]]));
    assert_eq!((place(&l, point.waypoint - 1), place(&l, point.waypoint)), (Some(at), Some([at[0], at[1] + 40., at[2]])));
    for id in [near, third] {
        act(&mut l, 211, postcard::to_stdvec(&id).unwrap());
    }
    assert_eq!(l.world.layout.relative(at, 0.).unwrap().waypoint, before);
}
#[tokio::test]
async fn groups_of_plugins_survive_a_reload() {
    let mut l = lobby(2).await;
    let spy = LabSpy::new(&mut l);
    let [a, b] = [l.players[0], l.players[1]];
    for (id, user) in [(a, "76561190000000001@steam"), (b, "76561190000000002@steam")] {
        let s = l.world.sessions.get_mut(&id).unwrap();
        s.user = Some(user.into());
        s.channel.key = Some([7; 32]);
    }
    let told = Rc::new(RefCell::new(Vec::new()));
    let list = told.clone();
    spy.on(move |e: &mut sl_plugin::events::PlayerChangedGroup| list.borrow_mut().push((e.player.0, e.group.clone())));
    let act = |l: &mut Lobby, id: u32, args: Vec<u8>| assert!(l.world.lab_act(&mut l.server, id, &args, &mut Vec::new()), "{id}");
    type Row = (&'static str, &'static str, &'static str, bool, bool, u64, u8, u8);
    let give = |l: &mut Lobby, given: bool, rows: &[Row]| act(l, 239, postcard::to_stdvec(&(given, rows, &[("76561190000000001@steam", "boss")][..])).unwrap());
    // A plugin has the groups from somewhere else. The player it means has his from then on, once it says so.
    give(&mut l, true, &[("boss", "BOSS", "red", true, false, 1 << 14, 200, 100)]);
    assert_eq!(l.world.group_name(a), None);
    l.plugin(|| sl_plugin::api::Player(a).set_group(Some("boss")));
    assert_eq!((l.world.group_name(a), l.world.sessions[&a].permissions), (Some("boss".into()), 1 << 14));
    assert_eq!(told.borrow_mut().drain(..).collect::<Vec<_>>(), [(a, Some("boss".into()))]);
    // The files know nothing of it, and nobody loses anything because they are read again.
    let empty = sl_config::YamlConfig::default();
    let files = sl_config::YamlConfig::from_text("Roles: [mod]\nmod_color: red\nmod_badge: Mod\nMembers:\n - 76561190000000002@steam: mod\nPermissions:\n - PlayersManagement: [mod]");
    let reload = |l: &mut Lobby| l.world.reload_game_configs(&mut l.server, Default::default(), [&files, &empty, &empty, &empty]);
    reload(&mut l);
    assert_eq!((l.world.group_name(a), l.world.sessions[&a].permissions, l.world.group_name(b)), (Some("boss".into()), 1 << 14, None));
    assert!(told.borrow().is_empty());
    // What it changes about the group counts for those who have it.
    give(&mut l, true, &[("boss", "BOSS", "red", true, false, 1 << 15, 201, 100)]);
    assert_eq!(l.world.kick_power(a), 201);
    // Without the plugin the files count again.
    give(&mut l, false, &[]);
    reload(&mut l);
    assert_eq!((l.world.group_name(a), l.world.sessions[&a].permissions, l.world.group_name(b)), (None, 0, Some("mod".into())));
}
#[tokio::test]
async fn plugins_get_to_know_the_numbers_of_places() {
    let mut l = lobby(1).await;
    let _spy = LabSpy::new(&mut l);
    l.world.generate_layout(&mut l.server, 1);
    frame(&mut l);
    let nets = l.world.layout.waypoint_objects().to_vec();
    assert!(nets.len() > 60 && nets.windows(2).all(|w| w[0] < w[1]));
    // An object has the place its number stands for. Those of a room say where they are in it, and rooms stand in a grid.
    let near = |a: f32| (a - a.round()).abs() < 1e-3;
    let mut elsewhere = Vec::new();
    for (i, net) in nets.iter().enumerate() {
        let [x, y, z] = l.server.identity(*net).unwrap().position;
        let place = l.world.layout.absolute(i as u8 + 32, [0.; 3]).unwrap();
        let same = |turned: [f32; 2]| near((place[0] - turned[0]) / 15.) && near((place[2] - turned[1]) / 15.);
        let turns = [[x, z], [z, -x], [-x, -z], [-z, x]];
        if !near((place[1] - y) / 100.) || !turns.into_iter().any(same) {
            elsewhere.push((net, [x, y, z], place));
        }
    }
    // Few have a point of their own, or are part of something else in their room.
    assert!(elsewhere.len() <= 4, "{elsewhere:?}");
}
