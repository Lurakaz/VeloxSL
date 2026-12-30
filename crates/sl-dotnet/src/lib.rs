//! Runs plugins written for LabAPI, the plugin framework of the game's original server.
//!
//! These plugins are .NET libraries that use LabAPI and the game's own classes. VeloxSL has neither: it takes both, and
//! the .NET runtime, from the dedicated server the user has installed anyway. The game's files are prepared once on the user's
//! computer (`dotnet/Weaver`): what would talk to the engine or to the original server talks to `dotnet/Bridge` instead,
//! and that talks to this server through the calls of `sl_plugin`. Nothing of the game is part of VeloxSL.
//!
//! Without a plugin in LabAPI's folders none of this is loaded.
mod mono;
mod tls;

use mono::{Assembly, Method, Object, Place, Runtime};
use sha2::{Digest, Sha256};
use sl_plugin::api::Player;
use sl_plugin::command::{Command, CommandCall};
use sl_plugin::host::{Caller, Nested};
use std::cell::{Cell, RefCell};
use std::ffi::{c_int, c_void};
use std::path::{Path, PathBuf};
use std::time::{Duration, Instant, SystemTime};
use tracing::{error, info, warn};

/// Lets the runtime collect garbage in steps of a millisecond, like the game's engine does. All at once takes long enough for everybody
/// to notice. The runtime has to know before it starts, and nobody else may read the environment meanwhile.
pub fn collect_in_steps() {
    if std::env::var_os("MONO_GC_PARAMS").is_none() {
        std::env::set_var("MONO_GC_PARAMS", "incremental=1");
    }
}

/// The two .NET files of this repository, built by `dotnet/build.sh`.
static WEAVER: &[u8] = include_bytes!("../../../dotnet/bin/VeloxSL.Weaver.exe");
#[cfg(not(feature = "v14"))]
static BRIDGE: &[u8] = include_bytes!("../../../dotnet/bin/VeloxSL.Bridge.dll");
#[cfg(feature = "v14")]
static BRIDGE: &[u8] = include_bytes!("../../../dotnet/bin/14.2.9/VeloxSL.Bridge.dll");
/// Whether this is the program for 14.2.9.
const V14: bool = cfg!(feature = "v14");
/// The library with the game's own code.
const GAME: &str = if V14 { "Assembly-CSharp.dll" } else { "Northwood.SCPSL.dll" };
const UNITY: &str = if V14 { "6000.0.43f1" } else { "6000.4.11f1" };
/// The bridge. Tests can use one that is not in the repository yet.
fn bridge() -> std::borrow::Cow<'static, [u8]> {
    #[cfg(debug_assertions)]
    if let Some(path) = std::env::var_os("VELOXSL_BRIDGE") {
        return std::fs::read(path).expect("VELOXSL_BRIDGE names a file").into();
    }
    BRIDGE.into()
}
/// Says so if a folder has the dedicated server of the version this program is not for.
pub fn other_version(install: &Path) -> Option<String> {
    let managed = install.join("SCPSL_Data").join("Managed");
    // The game's own code moved to this library with 15.0.
    let newer = managed.join("Northwood.SCPSL.dll").is_file();
    let (own, kind, program) = if V14 { ("14.2.9", "a newer", "sl-server") } else { ("15.0", "an older", "sl-server-14.2.9") };
    (managed.join("LabApi.dll").is_file() && newer == V14).then(|| {
        format!("this program is for SCP:SL {own}, and {} has {kind} dedicated server: start it with overseer, or with {program}", install.display())
    })
}
/// The argument that makes the program of the server prepare the game's files instead of being one.
pub const PREPARE: &str = "--prepare-labapi";

/// What the support needs to know.
#[derive(Clone, Debug)]
pub struct Options {
    /// The folder of the dedicated server.
    pub install: PathBuf,
    /// The folder `SCP Secret Laboratory` with the settings.
    pub app_folder: PathBuf,
    /// The folder `LabAPI` with the plugins.
    pub lab_folder: PathBuf,
    /// The folder with the settings of this port.
    pub config_folder: PathBuf,
    pub port: u16,
    pub game_version: String,
    pub veloxsl: String,
    /// When the server started, in seconds of its clock.
    pub uptime: f64,
}
impl Options {
    /// The dedicated server this program lies in, or in which it was started.
    pub fn find_install() -> Option<PathBuf> {
        let own = std::env::current_exe().ok().and_then(|p| p.parent().map(Path::to_owned));
        let folders = own.into_iter().chain(std::env::current_dir().ok());
        folders.into_iter().find(|f| f.join("SCPSL_Data").join("Managed").join("LabApi.dll").is_file())
    }
    fn managed(&self) -> PathBuf {
        self.install.join("SCPSL_Data").join("Managed")
    }
    fn plugin_folders(&self) -> [PathBuf; 2] {
        let plugins = self.lab_folder.join("plugins");
        [plugins.join("global"), plugins.join(self.port.to_string())]
    }
    /// Whether there is anything to run.
    pub fn has_plugins(&self) -> bool {
        fn library(folder: &Path, depth: u32) -> bool {
            let Ok(entries) = std::fs::read_dir(folder) else { return false };
            entries.flatten().any(|e| {
                let path = e.path();
                path.extension().is_some_and(|x| x.eq_ignore_ascii_case("dll")) || depth > 0 && path.is_dir() && library(&path, depth - 1)
            })
        }
        self.plugin_folders().iter().any(|f| library(f, 8))
    }
}

/// The calls of the bridge that are not part of the plugin API.
mod call {
    pub const PRINT: u32 = 1;
    pub const SHUTDOWN: u32 = 2;
    pub const ANSWER: u32 = 3;
    pub const REPLY: u32 = 4;
    pub const LISTENED: u32 = 8;
    pub const COMMANDS: u32 = 9;
    pub const TLS: u32 = 17;
    /// Whether the process survives failures on threads of plugins.
    pub const FORGIVE: u32 = 22;
    /// The ids of the messages plugins want to look at.
    pub const EXAMINED: u32 = 25;
}
/// What [`Entry::Run`](../../../dotnet/Bridge/Server/Entry.cs) is asked to do.
#[derive(Clone, Copy)]
enum Op {
    Start,
    Event,
    Tick,
    Command,
    Message,
    Stop,
    Describe,
    Examine,
}

/// The server, lent to the plugins while they run. The last one is the one in use.
struct Lent {
    server: *mut dyn Caller,
    /// What the running method answers.
    reply: Vec<u8>,
}
thread_local! {
    static LENT: RefCell<Vec<Lent>> = const { RefCell::new(Vec::new()) };
    /// An answer that did not fit into the buffer of the bridge.
    static KEPT: RefCell<Vec<u8>> = const { RefCell::new(Vec::new()) };
    static SHUTDOWN: Cell<bool> = const { Cell::new(false) };
    /// Which events somebody listens to, if that is new.
    static LISTENED: RefCell<Option<Vec<bool>>> = const { RefCell::new(None) };
    static EXAMINED: RefCell<Option<Vec<u16>>> = const { RefCell::new(None) };
    /// The commands of the plugins, if they changed.
    static COMMANDS: RefCell<Option<[Vec<Command>; 3]>> = const { RefCell::new(None) };
}

/// `Native.Call` of the bridge.
unsafe extern "C" fn native_call(id: u32, args: *const u8, length: c_int, answer: *mut u8, room: c_int) -> c_int {
    let args = if args.is_null() { &[] } else { std::slice::from_raw_parts(args, length.max(0) as usize) };
    // A panic must not reach the frames of the runtime.
    let result = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| run_call(id, args)));
    let bytes = match result {
        Ok(Ok(bytes)) => bytes,
        Ok(Err(code)) => return code,
        Err(_) => return -3,
    };
    if bytes.len() <= room.max(0) as usize {
        if !bytes.is_empty() {
            std::ptr::copy_nonoverlapping(bytes.as_ptr(), answer, bytes.len());
        }
        return bytes.len() as c_int;
    }
    let length = bytes.len() as c_int;
    KEPT.set(bytes);
    length
}
fn run_call(id: u32, args: &[u8]) -> Result<Vec<u8>, c_int> {
    match id {
        call::PRINT => {
            print(args);
            return Ok(Vec::new());
        }
        call::SHUTDOWN => {
            SHUTDOWN.set(true);
            return Ok(Vec::new());
        }
        call::ANSWER => return Ok(KEPT.take()),
        call::LISTENED => {
            LISTENED.set(Some(args.iter().map(|b| *b != 0).collect()));
            return Ok(Vec::new());
        }
        call::EXAMINED => {
            let Ok(ids) = postcard::from_bytes(args) else { return Err(-3) };
            EXAMINED.set(Some(ids));
            return Ok(Vec::new());
        }
        call::COMMANDS => {
            let Ok(commands) = postcard::from_bytes(args) else { return Err(-3) };
            COMMANDS.set(Some(commands));
            return Ok(Vec::new());
        }
        call::FORGIVE => {
            mono::forgive(args.first() == Some(&1));
            return Ok(Vec::new());
        }
        call::TLS => return Ok(vec![tls::offer(args).into()]),
        call::REPLY => {
            return LENT.with_borrow_mut(|lent| match lent.last_mut() {
                Some(lent) => {
                    lent.reply = args.to_vec();
                    Ok(Vec::new())
                }
                None => Err(-2),
            });
        }
        _ => {}
    }
    let Some(server) = LENT.with_borrow(|lent| lent.last().map(|l| l.server)) else { return Err(-2) };
    // The bridge uses its buffers again if this call makes the server show events.
    let args = args.to_vec();
    let mut answer = Vec::new();
    // SAFETY: `enter` borrowed the server until the running method returns, and everything between here and there is
    // waiting for this call.
    if unsafe { (*server).call(id, &args, &mut answer) } { Ok(answer) } else { Err(-1) }
}
/// Writes a line into the log. The second byte is the colour a line of LabAPI wants plus one.
fn print(args: &[u8]) {
    let [level, _color, text @ ..] = args else { return };
    let text = String::from_utf8_lossy(text);
    match level {
        1 => error!(target: "labapi", "{text}"),
        2 => warn!(target: "labapi", "{text}"),
        4 => tracing::debug!(target: "labapi", "{text}"),
        _ => info!(target: "labapi", "{text}"),
    }
}

/// The running support.
pub struct Dotnet {
    runtime: Runtime,
    run: *mut Method,
}
impl Dotnet {
    /// Starts the runtime, prepares the game's files if that was not done yet, and loads LabAPI with its plugins.
    pub fn start(options: &Options, server: &mut dyn Caller) -> Result<Self, String> {
        let managed = options.managed();
        if let Some(other) = other_version(&options.install) {
            return Err(other);
        }
        for needed in [GAME, "LabApi.dll", "UnityEngine.CoreModule.dll", "mscorlib.dll"] {
            if !managed.join(needed).is_file() {
                return Err(format!("{} has no {needed}", managed.display()));
            }
        }
        let Some(place) = Place::find(&options.install) else {
            return Err(format!(
                "the .NET runtime of the dedicated server for this system is missing: there is none in the MonoBleedingEdge folder of {}",
                options.install.display()
            ));
        };
        let cache = prepare(options, &managed)?;
        let runtime = Runtime::start(&place, &managed, Some(&cache))?;
        info!("LabAPI plugins run with {}", place.library.display());
        Self::boot(runtime, options, server)
    }
    fn boot(runtime: Runtime, options: &Options, server: &mut dyn Caller) -> Result<Self, String> {
        // SAFETY: the method has this signature in the bridge.
        unsafe {
            (runtime.mono.mono_add_internal_call)(c"VeloxSL.Bridge.Server.Native::Call".as_ptr(), native_call as *const c_void);
            (runtime.mono.mono_add_internal_call)(c"Mono.Unity.UnityTls::GetUnityTlsInterface".as_ptr(), tls::interface as *const c_void);
        }
        let bridge = runtime.load(&bridge(), "VeloxSL.Bridge.dll")?;
        let run = runtime.method(bridge, "VeloxSL.Bridge.Server", "Entry", "Run", 4)?;
        let this = Self { runtime, run };
        let start = (
            options.install.join("SCPSL_Data").to_string_lossy().into_owned(),
            options.managed().to_string_lossy().into_owned(),
            options.app_folder.to_string_lossy().into_owned(),
            options.config_folder.to_string_lossy().into_owned(),
            &options.game_version,
            UNITY,
            &options.veloxsl,
            options.port,
            options.uptime,
        );
        let data = postcard::to_stdvec(&start).map_err(|e| e.to_string())?;
        this.enter(Op::Start, 0, &data, server).map(|_| this)
    }
    /// Runs a method of the bridge, which can use the server until it is done.
    fn enter(&self, op: Op, index: usize, data: &[u8], server: &mut dyn Caller) -> Result<Vec<u8>, String> {
        let server: *mut (dyn Caller + '_) = server;
        // SAFETY: only the lifetime changes. The entry is gone before this function returns, which is before the borrow ends.
        let server: *mut dyn Caller = unsafe { std::mem::transmute(server) };
        LENT.with_borrow_mut(|lent| lent.push(Lent { server, reply: Vec::new() }));
        let (mut op_arg, mut index, mut pointer, mut length) = (op as c_int, index as c_int, data.as_ptr(), data.len() as c_int);
        let mut arguments: [*mut c_void; 4] =
            [(&raw mut op_arg).cast(), (&raw mut index).cast(), (&raw mut pointer).cast(), (&raw mut length).cast()];
        let mut exception: *mut Object = std::ptr::null_mut();
        // SAFETY: the method takes an int, an int, an IntPtr and an int, all of them by the address of their value, and gives
        // back an int. This is the thread the runtime was started on.
        let result = unsafe {
            let result = (self.runtime.mono.mono_runtime_invoke)(self.run, std::ptr::null_mut(), arguments.as_mut_ptr(), &mut exception);
            if !exception.is_null() {
                Err(self.runtime.describe(exception))
            } else if result.is_null() {
                Err("it gave nothing back".into())
            } else {
                Ok(*(self.runtime.mono.mono_object_unbox)(result).cast::<c_int>())
            }
        };
        let lent = LENT.with_borrow_mut(Vec::pop).expect("it was pushed above");
        match result {
            Ok(1) => Ok(lent.reply),
            Ok(_) => Err("the lines above say why".into()),
            Err(e) => Err(e),
        }
    }
    fn enter_or_log(&self, op: Op, index: usize, data: &[u8], server: &mut dyn Caller) -> Vec<u8> {
        self.enter(op, index, data, server).unwrap_or_else(|e| {
            error!(target: "labapi", "LabAPI support failed: {e}");
            Vec::new()
        })
    }

}
impl Nested for Dotnet {
    fn listened(&self) -> Option<Vec<bool>> {
        LISTENED.take()
    }
    fn emit(&self, event: usize, data: &mut Vec<u8>, server: &mut dyn Caller) -> bool {
        let changed = self.enter_or_log(Op::Event, event, data, server);
        let answered = !changed.is_empty();
        if answered {
            *data = changed;
        }
        answered
    }
    fn tick(&self, now: f64, delta: f32, server: &mut dyn Caller) {
        let data = postcard::to_stdvec(&(now, delta)).expect("numbers serialize");
        self.enter_or_log(Op::Tick, 0, &data, server);
    }
    fn commands(&self) -> Option<[Vec<Command>; 3]> {
        COMMANDS.take()
    }
    fn command(&self, list: usize, call: &CommandCall, server: &mut dyn Caller) -> Option<Result<String, String>> {
        let mut run = || -> Result<Option<(bool, String)>, String> {
            let data = postcard::to_stdvec(call).map_err(|e| e.to_string())?;
            let answer = self.enter(Op::Command, list, &data, server)?;
            postcard::from_bytes(&answer).map_err(|e| e.to_string())
        };
        match run() {
            Ok(answer) => answer.map(|(success, text)| if success { Ok(text) } else { Err(text) }),
            Err(e) => Some(Err(format!("Command execution failed! {e}"))),
        }
    }
    fn message(&self, player: Player, message: &[u8], server: &mut dyn Caller) {
        self.enter_or_log(Op::Message, player.0 as usize, message, server);
    }
    fn examine(&self, player: Player, look: bool, time: f64, message: &[u8], server: &mut dyn Caller) -> bool {
        let mut data = Vec::with_capacity(9 + message.len());
        data.push(look.into());
        data.extend(time.to_le_bytes());
        data.extend(message);
        // It only answers if the game must not have the message.
        self.enter_or_log(Op::Examine, player.0 as usize, &data, server).is_empty()
    }
    fn examined(&self) -> Option<Vec<u16>> {
        EXAMINED.take()
    }
    fn stop(&self, server: &mut dyn Caller) {
        self.enter_or_log(Op::Stop, 0, &[], server);
    }
    fn describe(&self, server: &mut dyn Caller) -> String {
        postcard::from_bytes(&self.enter_or_log(Op::Describe, 0, &[], server)).unwrap_or_default()
    }
    fn wants_shutdown(&self) -> bool {
        SHUTDOWN.take()
    }
}

/// Written into the folder with prepared files whenever a server starts with them.
const USED: &str = "used.txt";
/// Removes prepared files that nobody has used for long. Another server may still run with older ones.
fn forget_old(root: &Path) {
    const UNUSED: Duration = Duration::from_secs(90 * 24 * 60 * 60);
    for entry in std::fs::read_dir(root).into_iter().flatten().flatten() {
        let used = std::fs::metadata(entry.path().join(USED)).or_else(|_| entry.metadata());
        let age = used.and_then(|m| m.modified()).ok().and_then(|t| t.elapsed().ok());
        if age.is_some_and(|a| a > UNUSED) {
            let _ = std::fs::remove_dir_all(entry.path());
        }
    }
}
/// The folder with the prepared files of the game. They are made by another process of this program, whose memory goes away with it.
fn prepare(options: &Options, managed: &Path) -> Result<PathBuf, String> {
    let started = Instant::now();
    let mut hash = Sha256::new();
    hash.update(WEAVER);
    hash.update(bridge());
    let mut files: Vec<PathBuf> = std::fs::read_dir(managed)
        .map_err(|e| format!("{} cannot be read: {e}", managed.display()))?
        .flatten()
        .map(|e| e.path())
        .filter(|p| p.extension().is_some_and(|x| x.eq_ignore_ascii_case("dll")))
        .collect();
    files.sort();
    for file in &files {
        hash.update(file.file_name().unwrap_or_default().as_encoded_bytes());
        hash.update(std::fs::read(file).map_err(|e| format!("{} cannot be read: {e}", file.display()))?);
    }
    let name: String = hash.finalize()[..8].iter().map(|b| format!("{b:02x}")).collect();
    let root = options.app_folder.join("VeloxSL").join("labapi");
    let cache = root.join(&name);
    let used = || drop(std::fs::write(cache.join(USED), "These files are made from the game's own. VeloxSL makes them again if they are gone."));
    if cache.join("problems.txt").is_file() {
        used();
        return Ok(cache);
    }
    info!("Preparing the game's .NET files for LabAPI plugins. This happens once per version of the game and of VeloxSL.");
    forget_old(&root);
    let now = SystemTime::now().duration_since(SystemTime::UNIX_EPOCH).unwrap_or_default();
    let unfinished = root.join(format!("{name}.{}-{}", std::process::id(), now.as_nanos()));
    std::fs::create_dir_all(&unfinished).map_err(|e| format!("{} cannot be created: {e}", unfinished.display()))?;
    let program = std::env::current_exe().map_err(|e| format!("the server cannot find its own program: {e}"))?;
    let output = std::process::Command::new(program)
        .env_remove("MONO_GC_PARAMS")
        .arg(PREPARE)
        .arg(&options.install)
        .arg(&unfinished)
        .stdin(std::process::Stdio::null())
        .output()
        .map_err(|e| format!("the preparation does not start: {e}"))?;
    let said = String::from_utf8_lossy(&output.stderr);
    for line in said.lines().filter(|l| !l.trim().is_empty()) {
        warn!(target: "labapi", "{line}");
    }
    if !output.status.success() {
        let _ = std::fs::remove_dir_all(&unfinished);
        return Err(format!("the game's .NET files could not be prepared ({})", output.status));
    }
    if let Err(e) = std::fs::rename(&unfinished, &cache) {
        let _ = std::fs::remove_dir_all(&unfinished);
        // Several servers can start at the same time, and another one may have been faster.
        if !cache.join("problems.txt").is_file() {
            return Err(format!("{} cannot be created: {e}", cache.display()));
        }
    }
    used();
    info!("The files are ready after {:.1} s.", started.elapsed().as_secs_f32());
    Ok(cache)
}
/// What the program does when it was started with [`PREPARE`]: the exit code.
pub fn prepare_here(arguments: &[String]) -> i32 {
    let [install, output] = arguments else { return 2 };
    let (install, output) = (Path::new(install), Path::new(output));
    let managed = install.join("SCPSL_Data").join("Managed");
    let run = || -> Result<i32, String> {
        let bridge = output.join("VeloxSL.Bridge.dll");
        std::fs::write(&bridge, self::bridge()).map_err(|e| format!("{} cannot be written: {e}", bridge.display()))?;
        let place = Place::find(install).ok_or("there is no .NET runtime")?;
        let runtime = Runtime::start(&place, &managed, None)?;
        let weaver: *mut Assembly = runtime.load(WEAVER, "VeloxSL.Weaver.exe")?;
        let text = |p: &Path| p.to_string_lossy().into_owned();
        Ok(runtime.run(weaver, "VeloxSL.Weaver.exe", &[text(&managed), text(&bridge), text(output)]))
    };
    match run() {
        Ok(code) => code,
        Err(e) => {
            eprintln!("{e}");
            1
        }
    }
}
