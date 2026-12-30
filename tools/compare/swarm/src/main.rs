//! Many network players for an SCP:SL dedicated server on the same machine.
//!
//! Every player is a full LiteNetLib + Mirror client with its own 127.1.x.y address: it connects, loads,
//! gets a role, walks a recorded path (see record.rs), sends FpcFromClientMessage every client frame and the
//! TimeSnapshotMessage at 60 Hz, acknowledges and reassembles everything the server sends.
//! One socket and one thread serve all of them, so that the load generator itself stays cheap.
//!
//!     swarm <port> <players> <client fps> <paths file>
//!
//! Commands on stdin: `noclip` toggles it for everyone, `place` puts everyone at the start of the path, `go`
//! starts walking, `begin` starts a measurement, `end` prints it as one line of JSON, `quit` stops.
use sl_mirror::compression::{compress_var_uint, decompress_var_uint};
use sl_mirror::{message_id, messages::CommandMessage, rpc::function_hash, NetworkMessage, NetworkReader, NetworkWriter};
use std::collections::{HashMap, VecDeque};
use std::io::{BufRead, Write};
use std::mem::{size_of, zeroed};

const WINDOW: i32 = 64;
const MAX_SEQ: i32 = 32768;
const ACK: usize = 13;

fn relative(a: i32, b: i32) -> i32 {
    (a - b + MAX_SEQ + MAX_SEQ / 2) % MAX_SEQ - MAX_SEQ / 2
}
fn now_ns(clock: i32) -> i64 {
    unsafe {
        let mut t: libc::timespec = zeroed();
        libc::clock_gettime(clock, &mut t);
        t.tv_sec * 1_000_000_000 + t.tv_nsec
    }
}

/// The receiving side of a reliable channel.
struct Rx {
    ordered: bool,
    ack: [u8; ACK],
    due: bool,
    next: i32,
    start: i32,
    held: Vec<Option<Vec<u8>>>,
}
impl Rx {
    fn new(id: u8) -> Self {
        let mut ack = [0; ACK];
        ack[0] = 2;
        ack[3] = id;
        Self { ordered: id % 4 == 2, ack, due: false, next: 0, start: 0, held: (0..WINDOW).map(|_| None).collect() }
    }
    /// Packets that are now in order.
    fn take(&mut self, p: &[u8], out: &mut Vec<Vec<u8>>) {
        let seq = i32::from(u16::from_le_bytes([p[1], p[2]]));
        let rel = relative(seq, self.start);
        if seq >= MAX_SEQ || relative(seq, self.next) > WINDOW || rel < 0 || rel >= WINDOW * 2 {
            return;
        }
        if rel >= WINDOW {
            let start = (self.start + rel - WINDOW + 1) % MAX_SEQ;
            self.ack[1..3].copy_from_slice(&(start as u16).to_le_bytes());
            while self.start != start {
                let i = (self.start % WINDOW) as usize;
                self.ack[4 + i / 8] &= !(1 << (i % 8));
                self.start = (self.start + 1) % MAX_SEQ;
            }
        }
        self.due = true;
        let i = (seq % WINDOW) as usize;
        if self.ack[4 + i / 8] & (1 << (i % 8)) != 0 {
            return;
        }
        self.ack[4 + i / 8] |= 1 << (i % 8);
        if !self.ordered {
            out.push(p.to_vec());
            return;
        }
        self.held[i] = Some(p.to_vec());
        while let Some(p) = self.held[(self.next % WINDOW) as usize].take() {
            out.push(p);
            self.next = (self.next + 1) % MAX_SEQ;
        }
    }
}
/// The sending side of reliable ordered channel 0.
#[derive(Default)]
struct Tx {
    queue: VecDeque<Vec<u8>>,
    seq: i32,
    start: i32,
    pending: Vec<Option<(Vec<u8>, i64)>>,
}
impl Tx {
    fn ack(&mut self, p: &[u8]) {
        if p.len() != ACK {
            return;
        }
        let seq = i32::from(u16::from_le_bytes([p[1], p[2]]));
        let rel = relative(self.start, seq);
        if seq >= MAX_SEQ || !(0..WINDOW).contains(&rel) {
            return;
        }
        let mut s = self.start;
        while s != self.seq && relative(s, seq) < WINDOW {
            let i = (s % WINDOW) as usize;
            if p[4 + i / 8] & (1 << (i % 8)) != 0 {
                if s == self.start {
                    self.start = (self.start + 1) % MAX_SEQ;
                }
                self.pending[i] = None;
            }
            s = (s + 1) % MAX_SEQ;
        }
    }
}

#[derive(PartialEq, Clone, Copy, Debug)]
enum State {
    Idle,
    Connecting,
    Loading,
    Playing,
}
struct Client {
    index: usize,
    state: State,
    asked: i64,
    time: i64,
    rx: HashMap<u8, Rx>,
    tx: Tx,
    unreliable: Vec<Vec<u8>>,
    fragments: HashMap<u16, (usize, HashMap<u16, Vec<u8>>)>,
    pings: u16,
    hub: Option<u32>,
    /// Has a role that walks.
    spawned: bool,
    /// When the server gave it a new role while it walked, and where that starts. It gets to know half a ping later, and
    /// what it says until then takes the other half.
    respawned: Option<(i64, [u8; 7])>,
    /// Ten bytes for each frame of its path.
    path: Vec<u8>,
    frame: u32,
    due: i64,
    snapshot_due: i64,
    ping_due: i64,
    sent: Vec<i64>,
    last_snapshot: i64,
    // What it received since `begin`.
    bytes: u64,
    datagrams: u64,
    messages: u64,
    positions: u64,
    entries: u64,
    overrides: u64,
}

struct Ids {
    noclip: u16,
    ready: u16,
    add_player: u16,
    snapshot: u16,
    ping: u16,
    pong: u16,
    spawn: u16,
    role: u16,
    positions: u16,
    from_client: u16,
    correction: u16,
}

struct Swarm {
    fd: i32,
    server: libc::sockaddr_in,
    clients: Vec<Client>,
    ids: Ids,
    out: Vec<(usize, Vec<u8>)>,
    measuring: bool,
    pacing: Vec<u32>,
    latency: Vec<u32>,
    kinds: HashMap<u16, (u64, u64)>,
    fps: f64,
    problems: u64,
    placed: bool,
    /// When everyone started to walk.
    gone: Option<i64>,
    ping: i64,
    /// The version the clients say they are.
    game: [u8; 3],
}

fn address(i: usize) -> u32 {
    u32::from_be_bytes([127, 1, (i / 250) as u8, (i % 250 + 1) as u8])
}
fn index(ip: u32) -> usize {
    let [_, _, a, b] = ip.to_be_bytes();
    usize::from(a) * 250 + usize::from(b) - 1
}

impl Swarm {
    fn new(port: u16, players: usize, fps: f64, paths: &[u8]) -> Self {
        unsafe {
            let fd = libc::socket(libc::AF_INET, libc::SOCK_DGRAM | libc::SOCK_NONBLOCK, 0);
            assert!(fd >= 0);
            let set = |level, name, value: i32| {
                libc::setsockopt(fd, level, name, (&raw const value).cast(), 4);
            };
            set(libc::SOL_SOCKET, libc::SO_RCVBUFFORCE, 256 << 20);
            set(libc::SOL_SOCKET, libc::SO_SNDBUFFORCE, 64 << 20);
            set(libc::IPPROTO_IP, libc::IP_PKTINFO, 1);
            set(libc::SOL_SOCKET, libc::SO_TIMESTAMPNS, 1);
            let mut own: libc::sockaddr_in = zeroed();
            own.sin_family = libc::AF_INET as u16;
            assert_eq!(libc::bind(fd, (&raw const own).cast(), size_of::<libc::sockaddr_in>() as u32), 0);
            let mut server: libc::sockaddr_in = zeroed();
            server.sin_family = libc::AF_INET as u16;
            server.sin_port = port.to_be();
            server.sin_addr.s_addr = u32::from_be_bytes([127, 0, 0, 1]).to_be();
            let number = |at: usize| u32::from_le_bytes(paths[at..at + 4].try_into().unwrap()) as usize;
            let (recorded, frames) = (number(0), number(4));
            assert!(players <= recorded, "only {recorded} paths");
            let clients = (0..players).map(|i| Client {
                path: paths[8 + i * (1 + frames * 10) + 1..][..frames * 10].to_vec(),
                spawned: false,
                respawned: None,
                index: i,
                state: State::Idle,
                asked: 0,
                time: 638_000_000_000_000_000 + i as i64,
                rx: HashMap::new(),
                tx: Tx { pending: (0..WINDOW).map(|_| None).collect(), ..Default::default() },
                unreliable: Vec::new(),
                fragments: HashMap::new(),
                pings: 0,
                hub: None,
                frame: 0,
                due: 0,
                snapshot_due: 0,
                ping_due: 0,
                sent: vec![0; 64],
                last_snapshot: 0,
                bytes: 0,
                datagrams: 0,
                messages: 0,
                positions: 0,
                entries: 0,
                overrides: 0,
            });
            Self {
                fd,
                server,
                clients: clients.collect(),
                ids: Ids {
                    noclip: message_id("PlayerRoles.FirstPersonControl.NetworkMessages.FpcNoclipToggleMessage"),
                    ready: message_id("Mirror.ReadyMessage"),
                    add_player: message_id("Mirror.AddPlayerMessage"),
                    snapshot: message_id("Mirror.TimeSnapshotMessage"),
                    ping: message_id("Mirror.NetworkPingMessage"),
                    pong: message_id("Mirror.NetworkPongMessage"),
                    spawn: message_id("Mirror.SpawnMessage"),
                    role: message_id("PlayerRoles.RoleSyncInfo"),
                    positions: message_id("PlayerRoles.FirstPersonControl.NetworkMessages.FpcPositionMessage"),
                    from_client: message_id("PlayerRoles.FirstPersonControl.NetworkMessages.FpcFromClientMessage"),
                    correction: message_id("PlayerRoles.FirstPersonControl.NetworkMessages.FpcPositionOverrideMessage"),
                },
                out: Vec::new(),
                measuring: false,
                pacing: Vec::new(),
                latency: Vec::new(),
                kinds: HashMap::new(),
                fps,
                problems: 0,
                placed: false,
                gone: None,
                ping: 50_000_000,
                game: std::env::var("SL_GAME").map_or([15, 0, 0], |text| {
                    let mut numbers = text.split('.').map(|n| n.parse().expect("SL_GAME is a version"));
                    std::array::from_fn(|_| numbers.next().unwrap_or(0))
                }),
            }
        }
    }

    fn receive(&mut self, buffers: &mut [[u8; 2048]]) {
        const BATCH: usize = 128;
        unsafe {
            loop {
                let mut names: [libc::sockaddr_in; BATCH] = zeroed();
                let mut iov: [libc::iovec; BATCH] = zeroed();
                let mut msgs: [libc::mmsghdr; BATCH] = zeroed();
                let mut control = [[0u64; 16]; BATCH];
                for i in 0..BATCH {
                    iov[i] = libc::iovec { iov_base: buffers[i].as_mut_ptr().cast(), iov_len: 2048 };
                    let h = &mut msgs[i].msg_hdr;
                    h.msg_name = (&raw mut names[i]).cast();
                    h.msg_namelen = size_of::<libc::sockaddr_in>() as u32;
                    h.msg_iov = &raw mut iov[i];
                    h.msg_iovlen = 1;
                    h.msg_control = control[i].as_mut_ptr().cast();
                    h.msg_controllen = 128;
                }
                let n = libc::recvmmsg(self.fd, msgs.as_mut_ptr(), BATCH as u32, 0, std::ptr::null_mut());
                if n <= 0 {
                    return;
                }
                for i in 0..n as usize {
                    let (mut to, mut at) = (None, 0);
                    let mut c = libc::CMSG_FIRSTHDR(&msgs[i].msg_hdr);
                    while !c.is_null() {
                        if (*c).cmsg_level == libc::IPPROTO_IP && (*c).cmsg_type == libc::IP_PKTINFO {
                            let info: libc::in_pktinfo = std::ptr::read_unaligned(libc::CMSG_DATA(c).cast());
                            to = Some(u32::from_be(info.ipi_addr.s_addr));
                        } else if (*c).cmsg_level == libc::SOL_SOCKET && (*c).cmsg_type == libc::SO_TIMESTAMPNS {
                            let t: libc::timespec = std::ptr::read_unaligned(libc::CMSG_DATA(c).cast());
                            at = t.tv_sec * 1_000_000_000 + t.tv_nsec;
                        }
                        c = libc::CMSG_NXTHDR(&msgs[i].msg_hdr, c);
                    }
                    let len = msgs[i].msg_len as usize;
                    if let Some(to) = to.map(index).filter(|&i| i < self.clients.len()) {
                        self.datagram(to, &buffers[i][..len], at, false);
                    }
                }
                if (n as usize) < BATCH {
                    return;
                }
            }
        }
    }

    fn datagram(&mut self, i: usize, p: &[u8], at: i64, nested: bool) {
        let c = &mut self.clients[i];
        if !nested && self.measuring {
            c.bytes += p.len() as u64 + 28;
            c.datagrams += 1;
        }
        match p[0] & 31 {
            // Merged
            12 => {
                let mut rest = &p[1..];
                while rest.len() > 2 {
                    let n = usize::from(u16::from_le_bytes([rest[0], rest[1]]));
                    if n == 0 || rest.len() < 2 + n {
                        self.problems += 1;
                        break;
                    }
                    self.datagram(i, &rest[2..2 + n], at, true);
                    rest = &rest[2 + n..];
                }
            }
            // Unreliable
            0 => self.batch(i, &p[1..], at),
            // Channeled and ReliableMerged
            1 | 18 => {
                let id = p[3];
                if id % 4 == 3 {
                    // Reliable sequenced: only the last one counts.
                    let mut ack = vec![2, p[1], p[2], id];
                    ack[0] = 2;
                    self.out.push((i, ack));
                    self.batch(i, &p[4..], at);
                    return;
                }
                if id % 4 == 1 {
                    self.batch(i, &p[4..], at);
                    return;
                }
                let mut ready = Vec::new();
                c.rx.entry(id).or_insert_with(|| Rx::new(id)).take(p, &mut ready);
                for p in ready {
                    self.reliable(i, &p, at);
                }
            }
            2 => c.tx.ack(p),
            // Ping
            3 => {
                let mut pong = vec![4, p[1], p[2]];
                pong.extend_from_slice(&638_000_000_000_000_000i64.to_le_bytes());
                self.out.push((i, pong));
            }
            4 => {}
            // ConnectAccept
            6 => {
                if c.state == State::Connecting {
                    c.state = State::Loading;
                    let mut w = NetworkWriter::new();
                    w.write_f64(0.);
                    for id in [self.ids.ready, self.ids.add_player] {
                        compress_var_uint(&mut w, 2);
                        w.write_u16(id);
                    }
                    let c = &mut self.clients[i];
                    c.tx.queue.push_back(w.into_vec());
                }
            }
            7 => {
                eprintln!("client {i} was disconnected: {:?}", &p[9.min(p.len())..]);
                self.problems += 1;
                c.state = State::Idle;
                c.asked = i64::MAX;
            }
            other => {
                eprintln!("client {i}: unexpected packet {other}");
                self.problems += 1;
            }
        }
    }

    fn reliable(&mut self, i: usize, p: &[u8], at: i64) {
        if p[0] & 31 == 18 {
            let mut rest = &p[4..];
            while rest.len() > 2 {
                let n = usize::from(u16::from_le_bytes([rest[0], rest[1]]));
                if n == 0 || rest.len() < 2 + n {
                    self.problems += 1;
                    break;
                }
                self.batch(i, &rest[2..2 + n], at);
                rest = &rest[2 + n..];
            }
            return;
        }
        if p[0] & 0x80 == 0 {
            return self.batch(i, &p[4..], at);
        }
        let read = |at: usize| u16::from_le_bytes([p[at], p[at + 1]]);
        let (id, part, total) = (read(4), read(6), usize::from(read(8)));
        let c = &mut self.clients[i];
        let entry = c.fragments.entry(id).or_insert_with(|| (total, HashMap::new()));
        entry.1.insert(part, p[10..].to_vec());
        if entry.1.len() == total {
            let (_, mut parts) = c.fragments.remove(&id).unwrap();
            let whole: Vec<u8> = (0..total as u16).flat_map(|i| parts.remove(&i).unwrap()).collect();
            self.batch(i, &whole, at);
        }
    }

    /// A Mirror batch: a timestamp, then messages with their lengths.
    fn batch(&mut self, i: usize, b: &[u8], at: i64) {
        if b.len() < 8 {
            self.problems += 1;
            return;
        }
        let mut pos = 8;
        while pos < b.len() {
            let mut r = NetworkReader::new(&b[pos..]);
            let Ok(len) = decompress_var_uint(&mut r) else {
                self.problems += 1;
                return;
            };
            let from = pos + r.position();
            let to = from + len as usize;
            if to > b.len() || len < 2 {
                self.problems += 1;
                return;
            }
            self.message(i, &b[from..to], at);
            pos = to;
        }
    }

    fn message(&mut self, i: usize, m: &[u8], at: i64) {
        let id = u16::from_le_bytes([m[0], m[1]]);
        let body = &m[2..];
        let measuring = self.measuring;
        if measuring {
            let k = self.kinds.entry(id).or_default();
            k.0 += 1;
            k.1 += m.len() as u64;
        }
        let c = &mut self.clients[i];
        c.messages += u64::from(measuring);
        if id == self.ids.positions {
            if measuring {
                c.positions += 1;
                c.entries += u64::from(u16::from_le_bytes([body[0], body[1]]));
                self.walkers(i, body, at);
            }
        } else if id == self.ids.snapshot {
            if measuring && c.last_snapshot != 0 {
                self.pacing.push(((at - c.last_snapshot) / 1000) as u32);
            }
            c.last_snapshot = at;
        } else if id == self.ids.ping {
            let mut w = NetworkWriter::new();
            w.write_f64(0.);
            compress_var_uint(&mut w, 10);
            w.write_u16(self.ids.pong);
            w.write_bytes(&body[..8]);
            c.unreliable.push(w.into_vec());
        } else if id == self.ids.spawn {
            // netId, isLocalPlayer
            if body[4] != 0 {
                let hub = u32::from_le_bytes(body[..4].try_into().unwrap());
                c.hub = Some(hub);
                c.state = State::Playing;
                // Without online mode a player has joined as soon as he says his name.
                let mut name = NetworkWriter::new();
                name.write_string(Some(&format!("Player {}", i + 1))).unwrap();
                let mut call = NetworkWriter::new();
                call.write_u16(CommandMessage::id());
                let function_hash = function_hash("System.Void NicknameSync::CmdSetNick(System.String)");
                CommandMessage { net_id: hub, component_index: 3, function_hash, payload: Some(name.as_slice()) }.write(&mut call).unwrap();
                let mut w = NetworkWriter::new();
                w.write_f64(0.);
                compress_var_uint(&mut w, call.as_slice().len() as u64);
                w.write_bytes(call.as_slice());
                c.tx.queue.push_back(w.into_vec());
            }
        } else if id == self.ids.role {
            let hub = u32::from_le_bytes(body[..4].try_into().unwrap());
            let role = body[4] as i8;
            // The owner's flags, which 14.2.9 does not have, the unit of those who have one, then the place.
            let own = 5 + usize::from(self.game[0] > 14);
            // Not None, spectators, SCP-079 and the like.
            if Some(hub) == c.hub && !matches!(role, -1 | 2 | 7 | 21..=30) && body.len() >= own + 9 {
                c.spawned = true;
                let from = own + usize::from(matches!(role, 4 | 11..=13 | 15));
                if self.gone.is_some() && matches!(role, 1 | 4 | 6 | 11..=13 | 15 | 18) && body[from] != 0 {
                    c.respawned = Some((at, body[from..from + 7].try_into().unwrap()));
                }
            }
        } else if id == self.ids.correction {
            c.overrides += u64::from(measuring);
        }
    }

    /// Finds how long ago the players of a position message sent what it says.
    fn walkers(&mut self, _i: usize, body: &[u8], at: i64) {
        let count = u16::from_le_bytes([body[0], body[1]]);
        let mut p = 2;
        for _ in 0..count {
            while body[p] == 255 {
                p += 1;
            }
            p += 1;
            let flags = body[p];
            p += 1;
            if flags & 64 != 0 {
                p += if body[p] == 0 { 1 } else { 7 };
            }
            if flags & 32 != 0 {
                let code = u16::from_le_bytes([body[p + 2], body[p + 3]]);
                p += 4;
                let code = usize::from(code.wrapping_sub(24576));
                let (who, frame) = (code >> 6, code & 63);
                if let Some(c) = self.clients.get(who) {
                    let lag = at - c.sent[frame];
                    if (0..900_000_000).contains(&lag) {
                        self.latency.push((lag / 1000) as u32);
                    }
                }
            }
        }
        if p != body.len() {
            self.problems += 1;
        }
    }

    fn act(&mut self, now: i64) {
        let step = (1e9 / self.fps) as i64;
        for i in 0..self.clients.len() {
            let c = &mut self.clients[i];
            match c.state {
                State::Idle | State::Connecting => {
                    // Ten new players a second and never two requests of one within a second.
                    if c.asked == i64::MAX || now < c.asked.max(self_start() + i as i64 * 20_000_000) {
                        continue;
                    }
                    c.state = State::Connecting;
                    c.asked = now + 1_000_000_000;
                    let mut p = vec![5];
                    p.extend_from_slice(&13i32.to_le_bytes());
                    p.extend_from_slice(&c.time.to_le_bytes());
                    p.extend_from_slice(&0i32.to_le_bytes());
                    p.push(16);
                    p.extend_from_slice(&[0; 16]);
                    // Client type, version, not backward compatible, no challenge.
                    let [major, minor, revision] = self.game;
                    p.extend_from_slice(&[0, major, minor, revision, 0, 0, 0, 0, 0]);
                    self.out.push((i, p));
                    continue;
                }
                State::Loading => {}
                State::Playing => {
                    if c.due == 0 {
                        c.due = now + step * i as i64 / 64;
                        c.snapshot_due = c.due;
                    }
                    if now >= c.due {
                        c.due += step;
                        if now > c.due + 100_000_000 {
                            c.due = now;
                        }
                        let at = self.gone.map_or(0, |t| ((now - t) as f64 * 60e-9) as usize);
                        if self.placed && c.spawned {
                            c.step(self.ids.from_client, at, now, self.ping);
                        }
                    }
                    if now >= c.snapshot_due {
                        c.snapshot_due += 16_666_667;
                        let mut w = NetworkWriter::new();
                        w.write_f64(now as f64 * 1e-9);
                        compress_var_uint(&mut w, 2);
                        w.write_u16(self.ids.snapshot);
                        c.unreliable.push(w.into_vec());
                    }
                }
            }
            if now >= c.ping_due {
                c.ping_due = now + 1_000_000_000;
                c.pings = c.pings.wrapping_add(1);
                let [a, b] = c.pings.to_le_bytes();
                self.out.push((i, vec![3, a, b]));
            }
            c.flush(&mut self.out, now);
        }
    }

    fn send(&mut self) {
        const BATCH: usize = 128;
        unsafe {
            for chunk in self.out.chunks(BATCH) {
                let mut iov: [libc::iovec; BATCH] = zeroed();
                let mut msgs: [libc::mmsghdr; BATCH] = zeroed();
                let mut control = [[0u64; 6]; BATCH];
                for (k, (i, p)) in chunk.iter().enumerate() {
                    iov[k] = libc::iovec { iov_base: p.as_ptr() as *mut _, iov_len: p.len() };
                    let h = &mut msgs[k].msg_hdr;
                    h.msg_name = (&raw mut self.server).cast();
                    h.msg_namelen = size_of::<libc::sockaddr_in>() as u32;
                    h.msg_iov = &raw mut iov[k];
                    h.msg_iovlen = 1;
                    h.msg_control = control[k].as_mut_ptr().cast();
                    h.msg_controllen = libc::CMSG_SPACE(size_of::<libc::in_pktinfo>() as u32) as usize;
                    let c = libc::CMSG_FIRSTHDR(h);
                    (*c).cmsg_level = libc::IPPROTO_IP;
                    (*c).cmsg_type = libc::IP_PKTINFO;
                    (*c).cmsg_len = libc::CMSG_LEN(size_of::<libc::in_pktinfo>() as u32) as usize;
                    let mut info: libc::in_pktinfo = zeroed();
                    info.ipi_spec_dst.s_addr = address(*i).to_be();
                    std::ptr::write_unaligned(libc::CMSG_DATA(c).cast(), info);
                }
                let mut done = 0;
                while done < chunk.len() {
                    let n = libc::sendmmsg(self.fd, msgs[done..].as_mut_ptr(), (chunk.len() - done) as u32, 0);
                    if n <= 0 {
                        self.problems += 1;
                        break;
                    }
                    done += n as usize;
                }
            }
        }
        self.out.clear();
    }

    fn report(&mut self, seconds: f64) -> String {
        let pick = |v: &mut Vec<u32>| {
            v.sort_unstable();
            let at = |q: f64| v.get(((v.len().max(1) - 1) as f64 * q) as usize).map_or(0., |x| f64::from(*x) / 1000.);
            let mean = v.iter().map(|x| f64::from(*x)).sum::<f64>() / v.len().max(1) as f64 / 1000.;
            format!(
                r#"{{"mean":{mean:.3},"p50":{:.3},"p95":{:.3},"p99":{:.3},"p999":{:.3},"max":{:.3},"n":{}}}"#,
                at(0.5), at(0.95), at(0.99), at(0.999), at(1.), v.len()
            )
        };
        let (pacing, latency) = (pick(&mut self.pacing), pick(&mut self.latency));
        let n = self.clients.len() as f64;
        let sum = |f: fn(&Client) -> u64| self.clients.iter().map(f).sum::<u64>() as f64 / n / seconds;
        let mut kinds: Vec<_> = self.kinds.iter().map(|(k, v)| (*k, *v)).collect();
        kinds.sort_by_key(|k| std::cmp::Reverse(k.1 .1));
        let kinds: Vec<_> = kinds.iter().take(12).map(|(k, (n, b))| format!("[{k},{n},{b}]")).collect();
        format!(
            r#"{{"seconds":{seconds:.2},"clients":{},"playing":{},"walking":{},"kB_s":{:.2},"datagrams_s":{:.2},"messages_s":{:.2},"positions_s":{:.2},"entries_s":{:.1},"overrides_s":{:.3},"problems":{},"pacing_ms":{pacing},"latency_ms":{latency},"kinds":[{}]}}"#,
            self.clients.len(),
            self.clients.iter().filter(|c| c.state == State::Playing).count(),
            self.clients.iter().filter(|c| c.spawned).count(),
            sum(|c| c.bytes) / 1000.,
            sum(|c| c.datagrams),
            sum(|c| c.messages),
            sum(|c| c.positions),
            sum(|c| c.entries),
            sum(|c| c.overrides),
            self.problems,
            kinds.join(",")
        )
    }
}
fn self_start() -> i64 {
    static START: std::sync::OnceLock<i64> = std::sync::OnceLock::new();
    *START.get_or_init(|| now_ns(libc::CLOCK_REALTIME))
}

impl Client {
    /// A frame of the client: FpcFromClientMessage with the position, the look and the state.
    fn step(&mut self, id: u16, at: usize, now: i64, ping: i64) {
        self.frame += 1;
        let mut w = NetworkWriter::new();
        w.write_f64(now as f64 * 1e-9);
        let at = at.min(self.path.len() / 10 - 1);
        let p = &self.path[at * 10..][..10];
        compress_var_uint(&mut w, 2 + 1 + 7 + 4);
        w.write_u16(id);
        w.write_u8((p[9] & 31) | 64 | 32 | (p[9] & 128));
        match self.respawned {
            // It stands where the server put it.
            Some((when, place)) if now - when >= ping => {
                w.write_bytes(&place);
                w.write_bytes(&p[7..9]);
            }
            _ => w.write_bytes(&p[..9]),
        }
        let code = (self.frame & 63) as usize;
        w.write_u16(24576 + ((self.index as u16) << 6) + code as u16);
        self.sent[code] = now;
        self.tx.queue.push_back(w.into_vec());
    }
    /// One update of LiteNetLib: acks, new and lost reliable packets and the unreliable ones, merged.
    fn flush(&mut self, out: &mut Vec<(usize, Vec<u8>)>, now: i64) {
        let mut merged: Vec<u8> = Vec::new();
        let mut count = 0;
        let index = self.index;
        let mut push = |p: &[u8], out: &mut Vec<(usize, Vec<u8>)>| {
            if merged.len() + p.len() + 3 > 1000 {
                out.push((index, std::mem::take(&mut merged)));
                count = 0;
            }
            if merged.is_empty() {
                merged.push(12);
            }
            merged.extend_from_slice(&(p.len() as u16).to_le_bytes());
            merged.extend_from_slice(p);
            count += 1;
        };
        for rx in self.rx.values_mut().filter(|r| r.due) {
            rx.due = false;
            push(&rx.ack, out);
        }
        while !self.tx.queue.is_empty() && relative(self.tx.seq, self.tx.start) < WINDOW {
            // Small packets that wait together share one.
            let first = self.tx.queue.pop_front().unwrap();
            let mut p = vec![18, 0, 0, 2];
            p.extend_from_slice(&(first.len() as u16).to_le_bytes());
            p.extend_from_slice(&first);
            while let Some(next) = self.tx.queue.front().filter(|n| p.len() + n.len() + 2 < 900) {
                p.extend_from_slice(&(next.len() as u16).to_le_bytes());
                p.extend_from_slice(next);
                self.tx.queue.pop_front();
            }
            p[1..3].copy_from_slice(&(self.tx.seq as u16).to_le_bytes());
            push(&p, out);
            self.tx.pending[(self.tx.seq % WINDOW) as usize] = Some((p, now));
            self.tx.seq = (self.tx.seq + 1) % MAX_SEQ;
        }
        let mut s = self.tx.start;
        while s != self.tx.seq {
            if let Some((p, at)) = &mut self.tx.pending[(s % WINDOW) as usize] {
                if now - *at > 60_000_000 {
                    *at = now;
                    push(p, out);
                }
            }
            s = (s + 1) % MAX_SEQ;
        }
        for p in self.unreliable.drain(..) {
            let mut q = vec![0];
            q.extend_from_slice(&p);
            push(&q, out);
        }
        if count == 1 {
            merged.drain(..3);
        }
        if count > 0 {
            out.push((index, merged));
        }
    }
}

fn main() {
    let args: Vec<String> = std::env::args().collect();
    let port = args[1].parse().unwrap();
    let players = args[2].parse().unwrap();
    let fps = args[3].parse().unwrap();
    let paths = std::fs::read(&args[4]).unwrap();
    let (tx, rx) = std::sync::mpsc::channel::<String>();
    std::thread::spawn(move || {
        for line in std::io::stdin().lock().lines().map_while(Result::ok) {
            if tx.send(line).is_err() {
                break;
            }
        }
        let _ = tx.send("quit".into());
    });
    let mut swarm = Swarm::new(port, players, fps, &paths);
    let mut buffers = vec![[0u8; 2048]; 128];
    let (mut joined, mut walking) = (false, false);
    let mut began = 0;
    let mut next = now_ns(libc::CLOCK_MONOTONIC);
    self_start();
    let say = |line: String| {
        println!("{line}");
        std::io::stdout().flush().unwrap();
    };
    loop {
        swarm.receive(&mut buffers);
        swarm.act(now_ns(libc::CLOCK_REALTIME));
        swarm.send();
        while let Ok(line) = rx.try_recv() {
            match line.trim() {
                "begin" => {
                    swarm.pacing.clear();
                    swarm.latency.clear();
                    swarm.kinds.clear();
                    swarm.problems = 0;
                    for c in &mut swarm.clients {
                        (c.bytes, c.datagrams, c.messages, c.positions, c.entries, c.overrides) = (0, 0, 0, 0, 0, 0);
                        c.last_snapshot = 0;
                    }
                    swarm.measuring = true;
                    began = now_ns(libc::CLOCK_MONOTONIC);
                }
                "end" => {
                    swarm.measuring = false;
                    let seconds = (now_ns(libc::CLOCK_MONOTONIC) - began) as f64 * 1e-9;
                    say(format!("RESULT {}", swarm.report(seconds)));
                }
                "noclip" => {
                    let mut w = NetworkWriter::new();
                    w.write_f64(0.);
                    compress_var_uint(&mut w, 2);
                    w.write_u16(swarm.ids.noclip);
                    for c in &mut swarm.clients {
                        c.tx.queue.push_back(w.as_slice().to_vec());
                    }
                }
                "place" => swarm.placed = true,
                "go" => swarm.gone = Some(now_ns(libc::CLOCK_REALTIME)),
                "quit" => return,
                _ => {}
            }
        }
        if !joined && swarm.clients.iter().all(|c| c.state == State::Playing) {
            joined = true;
            say("JOINED".into());
        }
        if joined && !walking && swarm.clients.iter().all(|c| c.spawned) {
            walking = true;
            say("SPAWNED".into());
        }
        // LiteNetLib works every few milliseconds; two are enough to measure with.
        next += 2_000_000;
        let now = now_ns(libc::CLOCK_MONOTONIC);
        if next < now {
            next = now;
        }
        unsafe {
            let t = libc::timespec { tv_sec: next / 1_000_000_000, tv_nsec: next % 1_000_000_000 };
            libc::clock_nanosleep(libc::CLOCK_MONOTONIC, libc::TIMER_ABSTIME, &t, std::ptr::null_mut());
        }
    }
}
