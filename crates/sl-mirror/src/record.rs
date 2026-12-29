//! Writes the different messages that a run of tests sends into the file `MESSAGES`, and those of clients that it understands into
//! `INCOMING`, for a plugin that reads them with the code of the game itself: the length, the number of the message and what is in it.
//! A few of each kind are enough.
use crate::messages::message_id;
use std::collections::{HashMap, HashSet};
use std::hash::{BuildHasher, BuildHasherDefault, DefaultHasher};
use std::io::Write;
use std::sync::{Mutex, OnceLock};

const EACH: usize = 6;

/// What tells kinds apart: the length, and for messages that hold another one what that is.
fn kind(message: &[u8]) -> Vec<u8> {
    let id = u16::from_le_bytes([message[0], message[1]]);
    let length = (message.len().min(65_535) as u16).to_le_bytes();
    let inner: &[usize] = match id {
        id if id == const { message_id("Mirror.RpcMessage") } => &[6, 7, 8],
        // The number of the ability, the role, and the first bytes.
        id if id == const { message_id("PlayerRoles.Subroutines.SubroutineMessage") } => &[2, 4, 6],
        // The item, its module, and the first byte after it.
        id if id == const { message_id("InventorySystem.Items.Autosync.AutosyncMessage") } => &[4, 6, 7],
        id if id == const { message_id("PlayerRoles.RoleSyncInfo") } => &[6],
        id if id == const { message_id("Mirror.SpawnMessage") } => &[16, 17, 18, 19],
        _ => &[2],
    };
    let mut kind = message[..2].to_vec();
    kind.extend(length);
    kind.extend(inner.iter().filter_map(|&i| message.get(i)));
    kind
}

static MESSAGES: Recorder = Recorder::new("MESSAGES");
static INCOMING: Recorder = Recorder::new("INCOMING");

/// What a component of an object writes. The number of these is that of no message.
pub fn state(asset: u32, scene: u64, component: usize, initial: bool, state: &[u8]) {
    if !MESSAGES.on() {
        return;
    }
    let head = [&[255, 255], &asset.to_le_bytes()[..], &scene.to_le_bytes(), &[component as u8, u8::from(initial)]].concat();
    // Changes begin with what changed.
    let first = if initial { 0 } else { state.len().min(16) };
    MESSAGES.add([&head, &state[..first], &(state.len() as u32).to_le_bytes()].concat(), &[&head, state].concat());
}

pub fn message(message: &[u8]) {
    if message.len() > 1 && MESSAGES.on() {
        MESSAGES.add(kind(message), message);
    }
}
/// What a client sent. Commands have the number 65534.
pub fn incoming(id: u16, body: &[u8]) {
    if INCOMING.on() {
        let message = [&id.to_le_bytes(), body].concat();
        INCOMING.add(kind(&message), &message);
    }
}

struct Recorder {
    /// The variable of the environment that names the file.
    variable: &'static str,
    file: OnceLock<Option<Mutex<File>>>,
}
struct File {
    out: std::fs::File,
    seen: HashSet<u64>,
    counts: HashMap<Vec<u8>, usize>,
}
impl Recorder {
    const fn new(variable: &'static str) -> Self {
        Self { variable, file: OnceLock::new() }
    }
    fn file(&self) -> Option<&Mutex<File>> {
        let made = self.file.get_or_init(|| {
            let out = std::fs::File::create(std::env::var_os(self.variable)?).expect("the file for messages");
            Some(Mutex::new(File { out, seen: HashSet::new(), counts: HashMap::new() }))
        });
        made.as_ref()
    }
    fn on(&self) -> bool {
        self.file().is_some()
    }
    fn add(&self, kind: Vec<u8>, message: &[u8]) {
        let Some(file) = self.file() else { return };
        let mut f = file.lock().unwrap_or_else(|e| e.into_inner());
        let count = f.counts.entry(kind).or_default();
        if *count >= EACH {
            return;
        }
        *count += 1;
        if f.seen.insert(BuildHasherDefault::<DefaultHasher>::default().hash_one(message)) {
            f.out.write_all(&[&(message.len() as u32).to_le_bytes(), message].concat()).expect("the file for messages");
        }
    }
}
