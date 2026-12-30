//! Doors, lockers and workstations that plugins add to the map.
//!
//! Plugins make them of the prefabs the map itself is made of. So what happens here is what the start of a round does with
//! one of those, only later.
use super::{
    geometry::{Pose, Size},
    tables, Registration, Spawn, Template, Vec3, World,
};
use sl_core::Server;
use std::sync::OnceLock;

/// "Spawnable Unsecured Pryable GateDoor". No map has one. It is like the gates of the rooms without the room.
const GATE: u32 = 4046276968;

/// What a prefab is made of, and where its root is as the data has it. None if the server has no use for one.
fn prefab(asset: u32) -> Option<(&'static Template, Pose)> {
    if asset == GATE {
        static PLAIN: OnceLock<Option<(&'static Template, Pose)>> = OnceLock::new();
        return *PLAIN.get_or_init(|| {
            let gates = tables().rooms.iter().flat_map(|(key, room)| room.objects.iter().map(move |object| (key, object)));
            let plain = gates.filter_map(|(key, gate)| {
                let [part] = &gate.parts[..] else { return None };
                Some((key, gate, part.cfg.as_ref()?.plain_gate(&part.kind)?.inverse()))
            });
            plain.min_by_key(|gate| gate.0).map(|(_, gate, root)| (gate, root))
        });
    }
    let doors = tables().connectors.iter().map(|c| c.prefab());
    let (_, template) = doors.chain(tables().distributor.prefabs()).find(|p| p.0 == asset)?;
    // Generators count, and a round ends differently with another number of them.
    let known = |part: &super::Part| part.generator.is_none();
    template.parts.iter().all(known).then_some((template, Pose::identity()))
}

impl World {
    /// Adds an object to the map under the number the next one gets. `given` is what the plugin wants in its synchronized fields.
    pub(crate) fn add_to_map(&mut self, srv: &mut Server, id: u32, asset: u32, place: Pose, scale: Vec3, given: &[(u8, &[u8])]) -> Option<u32> {
        let (template, own) = prefab(asset)?;
        let (root, size) = (place * own, Size::new(place, own, scale, template.scale));
        let mut spawn = Spawn {
            doors: Vec::new(),
            frames: Vec::new(),
            room_pose: root,
            walls: 0,
            asset,
            template,
            position: place.translation.vector.into(),
            rotation: place.rotation.coords.into(),
            added: id,
            size,
        };
        let scene = &mut self.layout.scene;
        for (index, part) in template.parts.iter().enumerate() {
            if let Some(leaves) = part.leaves {
                spawn.doors.push((index, scene.instantiate_sized(leaves, root, 0, size)));
            }
        }
        if asset != GATE {
            spawn.frames = scene.instantiate_sized(asset, root, 0, size);
        }
        if let Some(origins) = template.parts.iter().find_map(|p| p.rays) {
            spawn.walls = scene.free_sides(&spawn, scale, origins);
            if spawn.walls != 0 {
                let walls = scene.instantiate_sized(asset, root, spawn.walls, size);
                spawn.frames.extend(walls);
            }
        }
        let given = (0..template.parts.len()).map(|i| given.iter().find(|g| usize::from(g.0) == i).map(|g| g.1.to_vec()));
        let mut registration = Registration { door: self.doors.clock, given: given.collect(), ..Default::default() };
        srv.use_scale(Some(scale));
        let net = self.spawn_layout_identity(srv, &mut registration, &spawn);
        srv.use_scale(None);
        self.doors.clock = registration.door;
        self.layout.scene.bind_doors(net, &spawn);
        self.add_doors(net, &spawn);
        self.inventory.lockers.solids(spawn.position, spawn.frames.clone(), &self.layout.scene);
        self.layout.added.insert(net, spawn.frames);
        Some(net)
    }
    /// Takes away what a plugin added, for good. False if it is something else.
    pub(crate) fn take_from_map(&mut self, srv: &mut Server, id: u32) -> bool {
        let Some(own) = self.layout.added.remove(&id) else { return false };
        for pickup in self.inventory.lockers.empty(id) {
            self.destroy_pickup(srv, pickup);
        }
        self.inventory.lockers.remove(id);
        self.remove_doors(id);
        self.layout.stations.retain(|s| !s.belongs_to(id));
        self.layout.scene.take_out(id, &own);
        srv.destroy(id, self);
        true
    }
    /// All of the prefabs there are for that.
    #[cfg(test)]
    pub(crate) fn addable() -> Vec<u32> {
        let doors = tables().connectors.iter().map(|c| c.prefab().0);
        doors.chain(tables().distributor.prefabs().map(|p| p.0)).chain([GATE]).filter(|&asset| Self::can_add(asset)).collect()
    }
    /// Whether an object of this prefab becomes a part of the map.
    pub(crate) fn can_add(asset: u32) -> bool {
        prefab(asset).is_some()
    }
}

