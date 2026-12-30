//! Rules of the game that only change when a LabAPI plugin writes another number into the game's classes. Those fields are
//! static or belong to objects that outlive a round, and so do these.
use crate::roles::RoleTypeId as Role;

/// The centre of a box and half of its size.
pub(crate) type Zone = ([f32; 3], [f32; 3]);

#[derive(Clone, Debug)]
pub(crate) struct Rules {
    /// Scp330Interobject.MaxAmountPerLife and TakeCooldown.
    pub candies: i32,
    pub candy_cooldown: f64,
    /// Scp106PocketItemManager.TimerRange.
    pub pocket_delay: [f32; 2],
    /// Escape.EscapeZones.
    pub escape_zones: Vec<Zone>,
    pub waves: [WaveRules; 4],
    /// IdleMode.PauseIdleMode. A new round sets it back.
    pub idle_paused: bool,
    /// AttackerDamageHandler._ffMultiplier, if a plugin wrote another one into it. As soon as the settings are looked at again theirs counts.
    pub friendly_fire: Option<f32>,
    /// StartingInventories.DefinedInventories, once a plugin wrote something else into it.
    pub loadouts: Option<Vec<(Role, crate::inventory::Things)>>,
}
#[derive(Clone, Copy, Debug)]
pub(crate) struct WaveRules {
    /// NtfSpawnWave.CaptainPercent and SergeantPercent, or ChaosSpawnWave.LogicerPercent and ShotgunPercent.
    pub shares: [f32; 2],
    /// MiniWaveBase.WaveSizeMultiplier. The other waves have it in the configuration.
    pub size: f32,
    /// MiniWaveBase.SpecialRole and DefaultRole.
    pub roles: [Role; 2],
    /// TimeBasedWave.AdditionalSecondsPerSpawn.
    pub extra: f32,
}
impl Default for Rules {
    fn default() -> Self {
        let wave = |shares, roles| WaveRules { shares, size: if crate::V14 { 0.2 } else { 0.25 }, roles, extra: 10. };
        Self {
            candies: 2,
            candy_cooldown: 0.1,
            pocket_delay: [90., 240.],
            escape_zones: vec![(if crate::V14 { [124., 289., 31.] } else { [-22.08, 296., -71.8] }, [12.5; 3])],
            waves: [
                wave([0.125, 0.3], [Role::NtfSergeant, Role::NtfPrivate]),
                wave([0.2, 0.3], [Role::ChaosMarauder, Role::ChaosRifleman]),
                wave([0.; 2], [Role::NtfSergeant, Role::NtfPrivate]),
                wave([0.; 2], [Role::ChaosMarauder, Role::ChaosRifleman]),
            ],
            idle_paused: false,
            friendly_fire: None,
            loadouts: None,
        }
    }
}
impl Rules {
    /// The items and the ammo somebody with a role begins with. None if the game defines nothing for it.
    pub(crate) fn loadout(&self, role: Role) -> Option<crate::inventory::Things> {
        match &self.loadouts {
            Some(all) => all.iter().find(|l| l.0 == role).map(|l| l.1.clone()),
            None => crate::inventory::loadout(role).map(|(items, ammo)| (items.to_vec(), ammo.to_vec())),
        }
    }
    /// Bounds.Contains for any of the escape zones.
    pub(crate) fn may_escape(&self, at: [f32; 3]) -> bool {
        self.escape_zones.iter().any(|(centre, half)| (0..3).all(|i| (at[i] - centre[i]).abs() <= half[i]))
    }
}
