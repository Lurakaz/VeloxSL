//! The state of single items as plain numbers, for LabAPI plugins. The numbers of the fields are those of `dotnet/Bridge/Acts/Items.cs`.
use super::firearms::action::{COCKED, LOCKED};
use super::pickups::{Extra, Info, Pickup};
use crate::World;
use sl_core::Server;
use sl_plugin::types::ItemType;

const MAGAZINE: u8 = 0;
const CHAMBERED: u8 = 1;
const COCKED_FIELD: u8 = 2;
const BOLT: u8 = 3;
const CODE: u8 = 4;
const LIGHT: u8 = 5;
const BATTERY: u8 = 6;
const RANGE: u8 = 7;
const ENABLED: u8 = 8;
const ENERGY: u8 = 9;
const BROKEN: u8 = 10;
const CHARGES: u8 = 11;
const DAMAGE: u8 = 12;
const WEAR: u8 = 13;
/// The Micro H.I.D.: what it does, how far it is wound up, in which mode, since when, and which buttons are held.
const PHASE: u8 = 14;
const WIND: u8 = 15;
const MODE: u8 = 16;
const SINCE: u8 = 17;
const HELD: u8 = 18;
const CHARGING: u8 = 19;
/// Whether SCP-268 is on somebody's head, or the state of SCP-1344.
const WORN: u8 = 20;
const TIER: u8 = 21;
const EXPERIENCE: u8 = 22;
/// 1 for a reload, 2 for an unload.
const BUSY: u8 = 23;
/// DisruptorActionModule.FiringState.
const FIRING: u8 = 24;
/// What is in the chambers of a revolver, two bits for each of them.
const CHAMBERS: u8 = 25;
/// Whether a disruptor fires single shots.
const SINGLE: u8 = 26;
/// AmmoMax of a firearm without the patches of plugins.
const SIZE: u8 = 27;
/// When SCP-1509 can bring somebody back again.
const RESURRECTS: u8 = 28;
/// What the modules of a held firearm say, and AdsAmount.
const STATE: u8 = 29;
const AIM: u8 = 30;
/// How many candies fit into the number of a bag on the floor, four bits for each of them.
const PACKED: usize = 13;

impl World {
    /// Who has the item with a serial, or which pickup it is, and what it is. What waits for a door or a chamber to open is pickup 0.
    pub(crate) fn whereabouts(&self, serial: u16) -> Option<(Result<u32, u32>, ItemType)> {
        if let Some(found) = self.sessions.keys().find_map(|&id| Some((Ok(id), self.inventory(id)?.items.get(serial)?.kind))) {
            return Some(found);
        }
        let info = |net: u32| self.pickup(net).map(|p| p.info).filter(|i| i.serial == serial);
        let found = self.inventory.pickups.bodies.keys().find_map(|&net| Some((Err(net), info(net)?.kind)));
        let waiting = || self.inventory.distributor.kind(serial).or_else(|| self.inventory.lockers.kind(serial));
        found.or_else(|| Some((Err(0), waiting()?)))
    }
    /// The fields an item has.
    pub(crate) fn item_values(&self, serial: u16, kind: ItemType) -> Vec<(u8, f64)> {
        let inventory = &self.inventory;
        let on = |b: bool| f64::from(u8::from(b));
        match kind {
            ItemType::Radio => {
                let radio = inventory.radios.get(&serial).copied().unwrap_or_default();
                vec![(BATTERY, radio.battery.into()), (RANGE, radio.range.into()), (ENABLED, on(radio.enabled))]
            }
            ItemType::MicroHID => {
                let (phase, wind, mode, since) = self.micro_state(serial);
                let (primary, secondary) = self.micro_input(serial);
                vec![
                    (ENERGY, inventory.micro_hids.energy(serial).into()),
                    (BROKEN, on(self.micro_broken(serial))),
                    (PHASE, phase.into()),
                    (WIND, wind.into()),
                    (MODE, mode.into()),
                    (SINCE, since),
                    (HELD, on(primary) + 2. * on(secondary)),
                ]
            }
            ItemType::SCP268 => vec![(WORN, on(inventory.usables.is_worn(serial)))],
            ItemType::SCP1344 => vec![(WORN, self.scp1344_status(serial).or_else(|| self.scp1344_was(serial)).unwrap_or(0).into())],
            ItemType::SCP1509 => vec![(RESURRECTS, self.next_resurrect(serial))],
            ItemType::Flashlight | ItemType::Lantern => vec![(LIGHT, on(!inventory.lights.off.contains(&serial)))],
            ItemType::Jailbird => {
                let (charges, damage, wear, charging) = self.jailbird_values(serial);
                vec![(CHARGES, charges.into()), (DAMAGE, damage.into()), (WEAR, wear.into()), (CHARGING, on(charging))]
            }
            _ => match inventory.guns.by_serial.get(&serial) {
                Some(gun) => {
                    let (reloads, unloads, firing) = inventory.guns.doing(serial);
                    let (state, aim) = inventory.guns.state(serial);
                    let (tier, experience) = self.scp127_progress(serial);
                    vec![
                        (MAGAZINE, gun.stored_raw().into()),
                        (CHAMBERED, f64::from(gun.chambered())),
                        (COCKED_FIELD, gun.cocked().into()),
                        (BOLT, on(gun.flags & LOCKED != 0)),
                        (CODE, gun.code.into()),
                        (LIGHT, on(!gun.dark)),
                        (BUSY, on(reloads) + 2. * on(unloads)),
                        (FIRING, firing.into()),
                        (TIER, tier.into()),
                        (EXPERIENCE, experience.into()),
                        (CHAMBERS, gun.chamber_states().into()),
                        (SINGLE, on(gun.single_shot())),
                        (SIZE, self.firearm_size(serial).unwrap_or(0).into()),
                        (STATE, state.into()),
                        (AIM, aim.into()),
                    ]
                }
                None => Vec::new(),
            },
        }
    }
    /// Changes one of them. The ones the plugin API can change are not here.
    pub(crate) fn set_item_value(&mut self, srv: &mut Server, serial: u16, field: u8, value: f64) {
        let on = value != 0.;
        let Some((place, kind)) = self.whereabouts(serial) else { return };
        match (kind, field) {
            (ItemType::Radio, RANGE | ENABLED) => {
                let Ok(owner) = place else { return };
                let radio = self.inventory.radios.entry(serial).or_default();
                if field == RANGE {
                    radio.range = value.clamp(0., (crate::voice::RANGES.len() - 1) as f64) as u8;
                } else {
                    radio.enabled = on;
                }
                self.send_radio(srv, owner);
            }
            (ItemType::Radio, BATTERY) => self.inventory.radios.entry(serial).or_default().battery = value.clamp(0., 100.) as f32,
            (ItemType::MicroHID, ENERGY) => self.micro_set_energy(srv, serial, serial, value.clamp(0., 1.) as f32),
            (ItemType::MicroHID, BROKEN) => self.micro_set_broken(srv, serial, serial, on),
            (ItemType::MicroHID, PHASE) => self.set_micro_state(srv, serial, Some(value as u8), None),
            (ItemType::MicroHID, WIND) => self.set_micro_windup(serial, value.clamp(0., 1.) as f32),
            (ItemType::MicroHID, MODE) => self.set_micro_state(srv, serial, None, Some(value as u8)),
            (ItemType::Flashlight | ItemType::Lantern, LIGHT) => self.switch_light(srv, serial, on),
            (ItemType::Jailbird, CHARGES | DAMAGE) => {
                self.set_jailbird_value(srv, serial, field == CHARGES, value as f32);
                if let Err(net) = place {
                    self.set_pickup_extra(net, Extra::Jailbird(self.jailbird_values(serial).2));
                }
            }
            (ItemType::Jailbird, WEAR) => self.set_jailbird_wear(serial, value.clamp(0., 5.) as u8),
            (ItemType::SCP268, WORN) => {
                if let Ok(owner) = place {
                    self.wear_scp268(srv, owner, serial, on);
                }
            }
            (ItemType::SCP1344, WORN) => self.set_scp1344(srv, serial, value as u8),
            (ItemType::SCP1509, RESURRECTS) => self.set_next_resurrect(serial, value),
            (ItemType::GunSCP127, EXPERIENCE) => self.set_scp127_exp(srv, serial, value as f32),
            (_, CODE) => {
                if place.is_err() {
                    self.set_pickup_code(srv, serial, kind, value as u32);
                }
            }
            // The plugin API puts magazines in, and what is in them.
            (_, MAGAZINE) if !on => {
                if let Ok(owner) = place {
                    self.remove_magazine(srv, owner, serial);
                }
            }
            (_, LIGHT) => self.switch_gun_light(srv, serial, on),
            (_, CHAMBERS) => self.set_chambers(srv, serial, kind, value as u32),
            (_, CHAMBERED | COCKED_FIELD | BOLT) => {
                let Ok(owner) = place else { return };
                self.set_action_value(srv, owner, serial, field == CHAMBERED, if field == BOLT { LOCKED } else { COCKED }, value);
            }
            _ => {}
        }
    }

    /// What a pickup keeps beside its item: 0 and 1 are the weight and whether somebody picks it up.
    pub(crate) fn pickup_value(&self, net: u32, field: u8) -> Option<f64> {
        let pickup = self.pickup(net)?;
        let on = |b: bool| f64::from(u8::from(b));
        Some(match (field, pickup.extra) {
            (0, _) => pickup.info.weight.into(),
            (1, _) => on(pickup.info.flags & Info::IN_USE != 0),
            (2, Extra::Radio(enabled, _)) => on(enabled),
            (3, Extra::Radio(_, range)) => range.into(),
            (4, Extra::Radio(..)) => self.inventory.radios.get(&pickup.info.serial).copied().unwrap_or_default().battery.into(),
            (5, Extra::Horn(at)) => at.into(),
            (6, Extra::Candy(kind)) => kind.into(),
            (7, Extra::Scp244(_, state)) => state.into(),
            (8, Extra::Scp244(..)) => self.scp244_size(net)?.into(),
            (9, Extra::Jailbird(wear)) => wear.into(),
            (11..=13, Extra::Scp244(..)) => self.scp244_numbers(net)?[usize::from(field - 11)].into(),
            (10, Extra::Candy(_)) => {
                let candies = self.floor_candies(net).iter().take(PACKED).enumerate();
                candies.fold(0u64, |sum, (i, &candy)| sum | u64::from(candy & 15) << (4 * i)) as f64
            }
            _ => return None,
        })
    }
    pub(crate) fn set_pickup_value(&mut self, net: u32, field: u8, value: f64) -> Option<()> {
        let &Pickup { mut info, extra, .. } = self.pickup(net)?;
        let on = value != 0.;
        match (field, extra) {
            (0, _) => {
                info.weight = value.clamp(0., 1e5) as f32;
                self.set_pickup_info(net, info);
            }
            (1, _) => {
                info.flags = if on { info.flags | Info::IN_USE } else { info.flags & !Info::IN_USE };
                self.set_pickup_info(net, info);
            }
            (2, Extra::Radio(_, range)) => {
                self.inventory.radios.entry(info.serial).or_default().enabled = on;
                self.set_pickup_extra(net, Extra::Radio(on, range));
            }
            (3, Extra::Radio(enabled, _)) => {
                let range = value.clamp(0., (crate::voice::RANGES.len() - 1) as f64) as u8;
                self.inventory.radios.entry(info.serial).or_default().range = range;
                self.set_pickup_extra(net, Extra::Radio(enabled, range));
            }
            (4, Extra::Radio(..)) => self.inventory.radios.entry(info.serial).or_default().battery = value.clamp(0., 100.) as f32,
            (5, Extra::Horn(_)) => self.set_pickup_extra(net, Extra::Horn(value.clamp(0., 255.) as u8)),
            (6, Extra::Candy(_)) => self.set_pickup_extra(net, Extra::Candy(value.clamp(0., 255.) as u8)),
            (7, Extra::Scp244(..)) if (0. ..=3.).contains(&value) => self.set_scp244_state(net, value as u8),
            (9, Extra::Jailbird(_)) => self.set_pickup_extra(net, Extra::Jailbird(value.clamp(0., 5.) as u8)),
            (11..=13, Extra::Scp244(..)) => self.set_scp244_number(net, usize::from(field - 11), crate::plugins::finite(value as f32)),
            (10, Extra::Candy(_)) => {
                let packed = value.clamp(0., (1u64 << 52) as f64) as u64;
                let candies = (0..PACKED).map(|i| (packed >> (4 * i) & 15) as u8).filter(|&candy| candy != 0).collect();
                self.fill_floor_bag(net, candies);
            }
            _ => return None,
        }
        Some(())
    }
}
