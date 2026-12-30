//! The helicopter and the van in which reinforcements come in 14.2.9. Both are parts of the Surface, and WaveAnimationBase has an
//! Animator move them, on the server as well: they stop bullets, and the van runs over whoever is in its way.
use super::{
    geometry::{pose, Pose},
    surface::{blend, frame_pose, Frame, FRAME_TIME},
    tables, Vec3, World,
};
use rapier3d::prelude::ColliderHandle;
use serde::Deserialize;

/// What one of them does from the trigger of a wave to the state it waits in.
#[derive(Deserialize)]
struct Trip {
    /// The waves it comes with.
    waves: Vec<usize>,
    key: u32,
    parent: (Vec3, [f32; 4]),
    /// Where it stands before the first wave.
    rest: Frame,
    frames: Vec<Frame>,
    /// The frames at which its colliders go and come back. Of the van it is only the front bumper, which kills.
    switches: Vec<usize>,
    bumper: bool,
    /// The helicopter waits in the state in which it flies off, which is from this frame on. A map begins with it.
    leaves: Option<usize>,
}
#[derive(Deserialize)]
pub(super) struct Prefab {
    /// The key of the Surface.
    pub room: u32,
    trips: Vec<Trip>,
}

struct Vehicle {
    trip: &'static Trip,
    parent: Pose,
    handles: Vec<ColliderHandle>,
    /// Seconds since the trigger, unless it stands still.
    elapsed: Option<f64>,
    /// Another wave came while it was not ready for it. The trigger of an Animator waits.
    again: bool,
}
#[derive(Default)]
pub(super) struct Arrivals(Vec<Vehicle>);
impl Arrivals {
    pub(super) fn place(&mut self, room: Pose, mut insert: impl FnMut(u32, Pose) -> Vec<ColliderHandle>) {
        let trips = tables().arrivals.iter().flat_map(|a| &a.trips);
        self.0 = trips
            .map(|trip| {
                let parent = room * pose(trip.parent.0, trip.parent.1);
                let handles = insert(trip.key, parent * frame_pose(&trip.rest));
                Vehicle { trip, parent, handles, elapsed: trip.leaves.map(|at| at as f64 * FRAME_TIME), again: false }
            })
            .collect();
    }
}

impl World {
    /// WaveAnimationBase.OnWaveTrigger.
    pub(crate) fn play_arrival(&mut self, wave: usize) {
        for v in self.layout.arrivals.0.iter_mut().filter(|v| v.trip.waves.contains(&wave)) {
            let ready = |elapsed| v.trip.leaves.is_some_and(|at| elapsed >= at as f64 * FRAME_TIME);
            if v.elapsed.is_none_or(ready) {
                v.elapsed = Some(0.);
            } else {
                v.again = true;
            }
        }
    }
    pub(crate) fn update_arrivals(&mut self, dt: f32) {
        for v in &mut self.layout.arrivals.0 {
            let Some(mut elapsed) = v.elapsed else { continue };
            elapsed += f64::from(dt);
            let last = v.trip.frames.len() - 1;
            if v.again && elapsed >= v.trip.leaves.unwrap_or(last) as f64 * FRAME_TIME {
                v.again = false;
                elapsed = 0.;
            }
            let at = elapsed / FRAME_TIME;
            let frame = (at as usize).min(last - 1);
            let mut place = blend(&v.trip.frames[frame], &v.trip.frames[frame + 1], (at - frame as f64).min(1.) as f32).0;
            v.elapsed = Some(elapsed).filter(|_| at < last as f64);
            if v.elapsed.is_none() && v.trip.leaves.is_none() {
                place = frame_pose(&v.trip.rest);
            }
            let on = v.trip.switches.iter().filter(|&&s| s <= frame).count() % 2 == 0;
            if !on && !v.trip.bumper {
                // Where nobody gets.
                place.translation.vector.y -= 10_000.;
            }
            self.layout.scene.drive(v.trip.key, &v.handles, v.parent * place, 1., on);
        }
    }
}

#[cfg(test)]
#[cfg(feature = "v14")]
mod tests {
    use super::*;
    use crate::test_support::Lobby;

    const NTF: usize = 0;
    const CHAOS: usize = 1;

    async fn surface() -> Lobby {
        let config = sl_config::GameConfig { map_seed: 1, ..Default::default() };
        let mut l = Lobby::new(0, config).await;
        l.world.spawn_host(&mut l.server);
        l
    }
    /// The middle of one of its colliders.
    fn at(l: &Lobby, vehicle: usize) -> Vec3 {
        l.world.layout.scene.center(l.world.layout.arrivals.0[vehicle].handles[0])
    }
    fn far(a: Vec3, b: Vec3) -> f32 {
        (0..3).map(|i| (a[i] - b[i]).powi(2)).sum::<f32>().sqrt()
    }
    fn wait(l: &mut Lobby, seconds: f32) {
        for _ in 0..(seconds * 50.) as usize {
            l.world.update_arrivals(0.02);
        }
    }

    #[tokio::test]
    async fn the_helicopter_leaves_and_comes_back_with_a_wave() {
        let mut l = surface().await;
        let landed = at(&l, NTF);
        // It takes off as soon as there is a map, and takes its colliders with it.
        wait(&mut l, 7.);
        assert!(far(at(&l, NTF), landed) > 1000.);
        wait(&mut l, 40.);
        let away = at(&l, NTF);
        assert!((100. ..1000.).contains(&far(away, landed)), "{away:?} {landed:?}");
        assert!(l.world.layout.arrivals.0[NTF].elapsed.is_none());
        for wave in [0, 2] {
            l.world.play_arrival(wave);
            wait(&mut l, 17.8);
            assert!(far(at(&l, NTF), landed) < 6., "{:?} {landed:?}", at(&l, NTF));
            // While it is there, the next one has to wait until it leaves.
            l.world.play_arrival(2 - wave);
            assert!(l.world.layout.arrivals.0[NTF].again);
            wait(&mut l, 1.);
            assert!(!l.world.layout.arrivals.0[NTF].again && far(at(&l, NTF), landed) > 50.);
            wait(&mut l, 60.);
            assert!(far(at(&l, NTF), away) < 0.01);
        }
    }

    #[tokio::test]
    async fn the_van_kills_in_front_until_it_stops_and_returns_where_it_was() {
        let mut l = surface().await;
        let deadly = |l: &Lobby| l.world.layout.scene.pit_centers().len();
        let (parked, pits) = (at(&l, CHAOS), deadly(&l));
        l.world.play_arrival(3);
        let mut bumper = Vec::new();
        let mut longest = 0f32;
        for _ in 0..36 * 50 {
            wait(&mut l, 0.02);
            longest = longest.max(far(at(&l, CHAOS), parked));
            let now = pits - deadly(&l);
            if bumper.last() != Some(&now) {
                bumper.push(now);
            }
        }
        assert_eq!(bumper, [0, 1, 0]);
        assert!(longest > 40., "{longest}");
        assert!(l.world.layout.arrivals.0[CHAOS].elapsed.is_none());
        assert!(far(at(&l, CHAOS), parked) < 0.01);
    }
}
