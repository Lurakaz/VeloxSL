use super::*;
use crate::{roles::RoleTypeId as Role, stats::StatId, test_support::Lobby};
use sl_config::GameConfig;

async fn facility(count: usize) -> Lobby {
    let mut l = Lobby::new(
        count,
        GameConfig {
            map_seed: 1,
            ..Default::default()
        },
    )
    .await;
    l.world.spawn_host(&mut l.server);
    l.server.begin_frame();
    l.world.force_round_start(&mut l.server);
    l.drain();
    l
}

#[tokio::test]
#[cfg_attr(feature = "v14", ignore = "14.2.9 has tests of its own below")]
async fn phases_use_strict_thresholds_and_announce_even_the_silent_step() {
    let mut l = facility(1).await;
    let player = l.players[0];
    for (i, time) in [42., 240., 438., 636., 666., 675., 705.]
        .into_iter()
        .enumerate()
    {
        l.world.decon.elapsed = time;
        l.world.update_decon(&mut l.server, 0.);
        assert_eq!(l.world.decon.phase, i);
        assert_eq!(l.world.decon_status(), 0);
        l.world.update_decon(&mut l.server, 0.01);
        let announcements = l.outgoing(player, ANNOUNCEMENT);
        assert_eq!(announcements.len(), 1);
        assert_eq!(&announcements[0][2..], &(i as i32).to_le_bytes());
        if i == 5 {
            assert!(l.world.doors.list.iter().any(|d| d.vars.locks & 0x20 != 0));
        }
    }
    assert_eq!(l.world.decon_status(), ACTIVE);
    assert!(l.world.doors.list.iter().any(|d| d.vars.locks & LOCK != 0));
    assert!(l.world.doors.list.iter().all(|d| d.vars.locks & 0x20 == 0));
    l.world.update_decon(&mut l.server, 1.);
    assert!(l.outgoing(player, ANNOUNCEMENT).is_empty());
    l.world.disable_decon(&mut l.server);
    assert_eq!(l.world.decon_status(), DISABLED);
    assert!(l.world.doors.list.iter().all(|d| d.vars.locks & LOCK == 0));
}

#[tokio::test]
#[cfg_attr(feature = "v14", ignore = "14.2.9 has tests of its own below")]
async fn subtitle_scope_includes_spectators_and_final_is_global() {
    let mut l = facility(3).await;
    let [inside, outside, spec] = [l.players[0], l.players[1], l.players[2]];
    l.set_role(inside, Role::ClassD);
    l.set_role(outside, Role::Scientist);
    l.set_role(spec, Role::Spectator);
    l.world.spectate(spec, inside);
    l.server.identity_mut(inside).unwrap().position = l.world.layout.spawn(Role::ClassD).unwrap().0;
    l.server.identity_mut(outside).unwrap().position = [0., 300., 0.];
    l.drain();
    l.world.update_decon(&mut l.server, 43.);
    for id in [inside, spec] {
        let messages = l.outgoing(id, "Subtitles.SubtitleMessage");
        assert_eq!(&messages[0][2..], &[1, 1, 1, 0, 19]);
    }
    assert!(l.outgoing(outside, "Subtitles.SubtitleMessage").is_empty());
    l.world.decon.phase = 6;
    l.world.update_decon(&mut l.server, 700.);
    let messages = l.outgoing(outside, "Subtitles.SubtitleMessage");
    assert_eq!(&messages[0][2..], &[1, 1, 1, 0, 23]);
}

#[tokio::test]
#[cfg_attr(feature = "v14", ignore = "14.2.9 has tests of its own below")]
async fn gas_ticks_scale_reset_on_exit_and_warhead_disables_it() {
    let mut l = facility(1).await;
    let id = l.players[0];
    l.set_role(id, Role::ClassD);
    let zone = l.world.layout.spawn(Role::ClassD).unwrap().0;
    let srv = &mut l.server;
    let w = &mut l.world;
    srv.identity_mut(id).unwrap().position = zone;
    w.override_decon(srv, ACTIVE);
    w.update_decon(srv, 0.);
    assert_eq!(
        w.get::<PlayerEffectsController>(id, 2).unwrap().values[DECONTAMINATING],
        1
    );
    for (dt, hp) in [(0.5, 100.), (0.5, 90.), (1., 75.)] {
        w.update_decon(srv, dt);
        assert_eq!(w.stats(id).unwrap().cur(StatId::Health), hp);
    }
    srv.identity_mut(id).unwrap().position = [0., 300., 0.];
    w.update_decon(srv, 1.);
    assert_eq!(
        w.get::<PlayerEffectsController>(id, 2).unwrap().values[DECONTAMINATING],
        0
    );
    srv.identity_mut(id).unwrap().position = zone;
    w.update_decon(srv, 0.);
    w.update_decon(srv, 1.);
    assert_eq!(w.stats(id).unwrap().cur(StatId::Health), 65.);
    for _ in 0..4 {
        w.update_decon(srv, 1.);
    }
    assert_eq!(w.current_role(id).unwrap().role, Role::Spectator);
    w.warhead_command(srv, "DETONATION_INSTANT");
    srv.begin_frame();
    w.update_warhead(srv);
    assert_eq!(w.decon_status(), DISABLED);
}

#[tokio::test]
#[cfg_attr(feature = "v14", ignore = "14.2.9 has tests of its own below")]
async fn commands_pause_resume_and_send_actual_seconds() {
    let mut l = facility(1).await;
    let id = l.players[0];
    assert!(l.world.decon_command(&mut l.server, &["off"]).0);
    assert!(!l.world.decon_command(&mut l.server, &["settime", "42"]).0);
    l.world.update_decon(&mut l.server, 120.);
    assert_eq!(l.world.decon.elapsed, 0.);
    assert_eq!(
        l.world
            .console_command(&mut l.server, "/decont on")
            .as_deref(),
        Some("DECONT#Decontamination has been enabled.")
    );
    l.drain();
    assert!(
        l.world
            .decon_command(&mut l.server, &["settime", "583.5"])
            .0
    );
    let messages = l.outgoing(id, ELAPSED);
    assert_eq!(&messages[0][2..], &583.5f32.to_le_bytes());
    l.world.update_decon(&mut l.server, 0.);
    assert_eq!(l.world.decon.phase, 1);
    l.world.update_decon(&mut l.server, 0.);
    assert_eq!(l.world.decon.phase, 2);
}

#[tokio::test]
async fn a_forced_decontamination_is_logged_too() {
    let mut l = facility(1).await;
    l.world.take_server_logs();
    l.world.console_command(&mut l.server, "/decontamination force");
    assert_eq!(l.world.decon_status(), ACTIVE);
    let logs = l.world.take_server_logs();
    assert!(logs.iter().any(|o| format!("{o:?}").contains("Decontamination started.")));
}

/// 14.2.9: the clock shows the time since the round started, plus what plugins add.
#[cfg(feature = "v14")]
mod older {
    use super::*;
    const SUBTITLE: &str = "Subtitles.SubtitleMessage";

    fn at(l: &mut Lobby, seconds: f32) {
        // It only runs from a time above zero on, and the test has just begun.
        l.world.decon.older.offset = seconds - (l.server.local_time() - l.world.decon.older.start) as f32;
        l.world.update_decon(&mut l.server, 0.02);
    }
    fn heard(l: &mut Lobby, id: u32) -> Vec<Vec<u8>> {
        l.outgoing(id, SUBTITLE).into_iter().map(|m| m[2..].to_vec()).collect()
    }
    fn state(l: &Lobby) -> (f64, u8, f32) {
        let (n, c) = l.world.decon_id.unwrap();
        let d = l.world.get::<Decontamination>(n, c).unwrap();
        (d.start, d.status, d.offset)
    }

    #[tokio::test]
    async fn the_clock_starts_with_the_round_and_announces_after_ten_seconds() {
        let mut l = facility(2).await;
        let [inside, outside] = l.players[..] else { unreachable!() };
        l.set_role(inside, Role::ClassD);
        l.set_role(outside, Role::Scientist);
        l.server.identity_mut(inside).unwrap().position = l.world.layout.spawn(Role::ClassD).unwrap().0;
        l.server.identity_mut(outside).unwrap().position = [0., 300., 0.];
        assert_eq!(state(&l), (0., 0, 0.));
        l.world.update_decon(&mut l.server, 0.02);
        assert_eq!(state(&l), (l.server.local_time(), 0, 0.));
        l.drain();
        // _justJoinedCooldown
        at(&mut l, 43.);
        assert_eq!(l.world.decon.phase, 1);
        assert!(heard(&mut l, inside).is_empty());
        l.world.decon.older.joined = 10.;
        at(&mut l, 239.);
        assert!(heard(&mut l, inside).is_empty());
        at(&mut l, 241.);
        let expected = |kind, arg| subtitle(kind, arg).as_slice()[2..].to_vec();
        assert_eq!((heard(&mut l, inside), heard(&mut l, outside)), (vec![expected(20, Some("10"))], vec![]));
        // One phase in every frame.
        for phase in 3..=6 {
            at(&mut l, 676.);
            assert_eq!(l.world.decon.phase, phase);
        }
        assert!(l.world.doors.list.iter().any(|d| d.vars.locks & 0x20 != 0));
        assert!(!l.world.decontaminating());
        l.drain();
        at(&mut l, 706.);
        assert_eq!((heard(&mut l, inside), heard(&mut l, outside)), (vec![expected(23, None)], vec![expected(23, None)]));
        assert_eq!(state(&l).1, ACTIVE);
        assert!(l.world.decontaminating() && l.world.doors.list.iter().any(|d| d.vars.locks & LOCK != 0));
        // Its clients know neither message.
        assert!(l.outgoing(inside, ANNOUNCEMENT).is_empty() && l.outgoing(inside, ELAPSED).is_empty());
        // IsDecontaminating stays, also when somebody stops it.
        l.world.disable_decon(&mut l.server);
        assert!(l.world.decontaminating() && l.world.doors.list.iter().all(|d| d.vars.locks & LOCK == 0));
    }

    #[tokio::test]
    async fn plugins_move_the_clock_and_nobody_hears_what_was_skipped() {
        let mut l = facility(1).await;
        let id = l.players[0];
        l.set_role(id, Role::ClassD);
        l.server.identity_mut(id).unwrap().position = l.world.layout.spawn(Role::ClassD).unwrap().0;
        l.world.update_decon(&mut l.server, 0.02);
        l.world.decon.older.joined = 10.;
        l.world.offset_decon(300.);
        assert_eq!((state(&l).2, l.world.decon_offset()), (300., 300.));
        l.drain();
        for phase in 1..=2 {
            l.world.update_decon(&mut l.server, 0.02);
            assert_eq!(l.world.decon.phase, phase);
        }
        assert!((l.world.decon_elapsed() - 300.).abs() < 1. && heard(&mut l, id).is_empty());
        l.world.offset_decon(f32::NAN);
        assert_eq!(l.world.decon_offset(), 300.);
        // It stands still while the decontamination is off.
        assert!(l.world.decon_command(&mut l.server, &["off"]).0);
        l.world.decon.older.joined = 10.;
        at(&mut l, 600.);
        assert_eq!(l.world.decon.phase, 2);
        assert!(l.world.decon_command(&mut l.server, &["on"]).0);
        at(&mut l, 600.);
        assert_eq!(l.world.decon.phase, 3);
    }

    #[tokio::test]
    async fn the_gas_looks_for_people_once_a_second() {
        let mut l = facility(1).await;
        let id = l.players[0];
        l.set_role(id, Role::ClassD);
        let zone = l.world.layout.spawn(Role::ClassD).unwrap().0;
        let (w, srv) = (&mut l.world, &mut l.server);
        srv.identity_mut(id).unwrap().position = zone;
        let effect = |w: &World| w.get::<PlayerEffectsController>(id, 2).unwrap().values[DECONTAMINATING];
        w.override_decon(srv, ACTIVE);
        w.update_decon(srv, 0.9);
        assert_eq!(effect(w), 0);
        w.update_decon(srv, 0.2);
        assert_eq!(effect(w), 1);
        for (dt, hp) in [(0.5, 100.), (0.5, 90.), (1., 75.)] {
            w.update_decon(srv, dt);
            assert_eq!(w.stats(id).unwrap().cur(StatId::Health), hp);
        }
        srv.identity_mut(id).unwrap().position = [0., 300., 0.];
        w.update_decon(srv, 1.1);
        assert_eq!(effect(w), 0);
        w.warhead_command(srv, "DETONATION_INSTANT");
        srv.begin_frame();
        w.update_warhead(srv);
        assert_eq!(w.decon_status(), DISABLED);
    }
}
