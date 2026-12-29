//! Mono, the .NET runtime that comes with the game's dedicated server, through its functions for programs that embed it.
use libloading::Library;
use std::ffi::{c_char, c_int, c_void, CStr, CString};
use std::path::{Path, PathBuf};
use std::sync::OnceLock;

macro_rules! opaque {
    ($($name:ident)*) => { $( #[repr(C)] pub struct $name([u8; 0]); )* };
}
opaque!(Domain Assembly AssemblyName Image Class Method Object MonoString Thread);

type PreloadHook = unsafe extern "C" fn(*mut AssemblyName, *mut *mut c_char, *mut c_void) -> *mut Assembly;

macro_rules! functions {
    ($( $(#[$meta:meta])* fn $name:ident($($arg:ident: $ty:ty),*) $(-> $ret:ty)?; )*) => {
        /// The functions of the library. It is never unloaded.
        #[allow(clippy::type_complexity)]
        pub struct Mono {
            $( $(#[$meta])* pub $name: unsafe extern "C" fn($($ty),*) $(-> $ret)?, )*
        }
        impl Mono {
            /// # Safety
            /// The library is Mono.
            unsafe fn from(library: &Library) -> Result<Self, String> {
                Ok(Self { $( $name: {
                    let symbol = library.get(concat!(stringify!($name), "\0").as_bytes());
                    *symbol.map_err(|_| concat!("it has no ", stringify!($name)))?
                }, )* })
            }
        }
    };
}
functions! {
    fn mono_set_dirs(assemblies: *const c_char, config: *const c_char);
    fn mono_set_assemblies_path(path: *const c_char);
    fn mono_config_parse(path: *const c_char);
    fn mono_config_parse_memory(text: *const c_char);
    fn mono_dllmap_insert(image: *mut Image, library: *const c_char, function: *const c_char, target: *const c_char, target_function: *const c_char);
    fn mono_set_signal_chaining(on: c_int);
    fn mono_debug_init(format: c_int);
    fn mono_jit_init_version(name: *const c_char, version: *const c_char) -> *mut Domain;
    fn mono_domain_set_config(domain: *mut Domain, folder: *const c_char, file: *const c_char);
    fn mono_thread_current() -> *mut Thread;
    fn mono_thread_set_main(thread: *mut Thread);
    fn mono_install_assembly_preload_hook(hook: PreloadHook, data: *mut c_void);
    fn mono_assembly_name_get_name(name: *mut AssemblyName) -> *const c_char;
    fn mono_image_open_from_data_with_name(data: *const c_char, len: u32, copy: c_int, status: *mut c_int, reflection: c_int, name: *const c_char) -> *mut Image;
    fn mono_assembly_load_from_full(image: *mut Image, name: *const c_char, status: *mut c_int, reflection: c_int) -> *mut Assembly;
    fn mono_assembly_get_image(assembly: *mut Assembly) -> *mut Image;
    fn mono_class_from_name(image: *mut Image, namespace: *const c_char, name: *const c_char) -> *mut Class;
    fn mono_class_get_method_from_name(class: *mut Class, name: *const c_char, parameters: c_int) -> *mut Method;
    fn mono_add_internal_call(name: *const c_char, method: *const c_void);
    fn mono_runtime_invoke(method: *mut Method, object: *mut c_void, arguments: *mut *mut c_void, exception: *mut *mut Object) -> *mut Object;
    fn mono_object_unbox(object: *mut Object) -> *mut c_void;
    fn mono_object_to_string(object: *mut Object, exception: *mut *mut Object) -> *mut MonoString;
    fn mono_string_to_utf8(string: *mut MonoString) -> *mut c_char;
    fn mono_free(memory: *mut c_void);
    fn mono_jit_exec(domain: *mut Domain, assembly: *mut Assembly, count: c_int, arguments: *mut *mut c_char) -> c_int;
}

/// Changes what happens to the process after a failure on a thread that a plugin started: 0 is what Unity uses, which only ends
/// the thread, and 1 ends the process.
type Policy = unsafe extern "C" fn(c_int);
/// The functions for that. Not every library has the first one.
static POLICY: OnceLock<(Option<Policy>, unsafe extern "C" fn(*const c_char))> = OnceLock::new();
/// Lets the process survive such failures, or puts things back so that the next one is told to the program again. Any thread
/// may do that, also the one with the failure.
pub fn forgive(on: bool) {
    const SETTING: &CStr = c"<configuration><runtime><legacyUnhandledExceptionPolicy enabled=\"1\"/></runtime></configuration>";
    match POLICY.get() {
        // SAFETY: both functions only change one setting of the runtime.
        Some((Some(policy), _)) => unsafe { policy(c_int::from(!on)) },
        Some((None, parse)) if on => unsafe { parse(SETTING.as_ptr()) },
        _ => {}
    }
}

/// Where the runtime is and what it needs.
#[derive(Clone, Debug)]
pub struct Place {
    pub library: PathBuf,
    /// The folders with its class libraries and its settings.
    pub folders: (PathBuf, PathBuf),
}
impl Place {
    /// The runtime next to the files of a dedicated server. No other one fits the game's class libraries.
    pub fn find(install: &Path) -> Option<Self> {
        let data = install.join("SCPSL_Data");
        let (mono, library) = if cfg!(windows) {
            (install.join("MonoBleedingEdge"), Path::new("EmbedRuntime").join("mono-2.0-bdwgc.dll"))
        } else {
            (data.join("MonoBleedingEdge"), Path::new("x86_64").join("libmonobdwgc-2.0.so"))
        };
        let place = Self { library: mono.join(library), folders: (data.join("Managed"), mono.join("etc")) };
        place.library.is_file().then_some(place)
    }
    /// The native libraries its class libraries ask for, by the name they use. They lie next to the runtime of the game,
    /// whose player finds them on its own.
    fn helpers(&self) -> Vec<(String, PathBuf)> {
        let Some(folder) = self.library.parent() else { return Vec::new() };
        let known: &[(&str, &str)] = if cfg!(windows) {
            &[("MonoPosixHelper", "MonoPosixHelper.dll")]
        } else {
            &[
                ("System.Native", "libmono-native.so"),
                ("System.Net.Security.Native", "libmono-native.so"),
                ("MonoPosixHelper", "libMonoPosixHelper.so"),
                ("libmono-btls-shared", "libmono-btls-shared.so"),
            ]
        };
        known.iter().map(|(name, file)| (name.to_string(), folder.join(file))).filter(|(_, file)| file.is_file()).collect()
    }
}
/// The native libraries of the game itself, like the one for voices, by the names its classes use.
fn plugins(managed: &Path) -> Vec<(String, PathBuf)> {
    let Some(folder) = managed.parent().map(|data| data.join("Plugins")) else { return Vec::new() };
    let mut found = Vec::new();
    for folder in [folder.join("x86_64"), folder] {
        for file in std::fs::read_dir(folder).into_iter().flatten().flatten().map(|e| e.path()) {
            let Some(stem) = file.file_stem().and_then(|s| s.to_str()) else { continue };
            if file.extension().is_some_and(|x| x == std::env::consts::DLL_EXTENSION) {
                found.push((stem.to_owned(), file.clone()));
                if let Some(short) = stem.strip_prefix("lib") {
                    found.push((short.to_owned(), file));
                }
            }
        }
    }
    found
}

fn text(s: &str) -> CString {
    CString::new(s.replace('\0', "")).expect("there is no zero left")
}
fn path_text(p: &Path) -> CString {
    text(&p.to_string_lossy())
}

/// # Safety
/// The initializers of the library have to be sound.
unsafe fn open(path: &Path) -> Result<Library, libloading::Error> {
    #[cfg(unix)]
    {
        // The other libraries of the runtime look for the functions of this one.
        use libloading::os::unix::{Library, RTLD_GLOBAL, RTLD_NOW};
        Library::open(Some(path), RTLD_NOW | RTLD_GLOBAL).map(Into::into)
    }
    #[cfg(not(unix))]
    Library::new(path)
}

/// A started runtime. There can be one per process.
pub struct Runtime {
    pub mono: &'static Mono,
    pub domain: *mut Domain,
}
/// The folder whose files go before those with the same name elsewhere.
struct Preferred(PathBuf);
unsafe extern "C" fn preload(name: *mut AssemblyName, _: *mut *mut c_char, data: *mut c_void) -> *mut Assembly {
    let (mono, Preferred(folder)) = &*data.cast::<(&'static Mono, Preferred)>();
    let name = CStr::from_ptr((mono.mono_assembly_name_get_name)(name)).to_string_lossy();
    let path = folder.join(format!("{name}.dll"));
    match std::fs::read(&path) {
        Ok(bytes) => load(mono, &bytes, &path.to_string_lossy()).unwrap_or(std::ptr::null_mut()),
        Err(_) => std::ptr::null_mut(),
    }
}
/// Loads an assembly from memory.
fn load(mono: &Mono, bytes: &[u8], name: &str) -> Result<*mut Assembly, String> {
    let (name, mut status) = (text(name), 0);
    // SAFETY: the runtime copies the bytes, and checks them.
    unsafe {
        let image = (mono.mono_image_open_from_data_with_name)(bytes.as_ptr().cast(), bytes.len() as u32, 1, &mut status, 0, name.as_ptr());
        if image.is_null() {
            return Err(format!("the runtime cannot read {} (status {status})", name.to_string_lossy()));
        }
        let assembly = (mono.mono_assembly_load_from_full)(image, name.as_ptr(), &mut status, 0);
        if assembly.is_null() {
            return Err(format!("the runtime cannot load {} (status {status})", name.to_string_lossy()));
        }
        Ok(assembly)
    }
}
impl Runtime {
    /// Starts the runtime on this thread, which becomes its main thread.
    pub fn start(place: &Place, managed: &Path, preferred: Option<&Path>) -> Result<Self, String> {
        // SAFETY: loading Mono runs its initializers, which have no conditions.
        let library = unsafe { open(&place.library) }.map_err(|e| format!("{} cannot be loaded: {e}", place.library.display()))?;
        // SAFETY: a file with this name is Mono.
        let mono = unsafe { Mono::from(&library) }.map_err(|e| format!("{} is no usable runtime: {e}", place.library.display()))?;
        // SAFETY: Unity's Mono has this function with this signature.
        let policy = unsafe { library.get::<Policy>(b"mono_runtime_unhandled_exception_policy_set\0") }.ok().map(|f| *f);
        let _ = POLICY.set((policy, mono.mono_config_parse_memory));
        std::mem::forget(library);
        let mono: &'static Mono = Box::leak(Box::new(mono));
        // SAFETY: this is the order Mono's documentation asks for, on one thread.
        unsafe {
            let (assemblies, etc) = &place.folders;
            (mono.mono_set_dirs)(path_text(assemblies).as_ptr(), path_text(etc).as_ptr());
            (mono.mono_set_assemblies_path)(path_text(assemblies).as_ptr());
            (mono.mono_config_parse)(std::ptr::null());
            for (name, file) in place.helpers().into_iter().chain(plugins(managed)) {
                (mono.mono_dllmap_insert)(std::ptr::null_mut(), text(&name).as_ptr(), std::ptr::null(), path_text(&file).as_ptr(), std::ptr::null());
            }
            // Rust reports overflowing stacks with the signals the runtime uses for null references.
            (mono.mono_set_signal_chaining)(1);
            // 1 is MONO_DEBUG_FORMAT_MONO: lines of the source in stack traces, for plugins that bring a .pdb.
            (mono.mono_debug_init)(1);
            let domain = (mono.mono_jit_init_version)(c"VeloxSL".as_ptr(), c"v4.0.30319".as_ptr());
            if domain.is_null() {
                return Err("the runtime does not start".into());
            }
            (mono.mono_domain_set_config)(domain, path_text(managed).as_ptr(), c"".as_ptr());
            (mono.mono_thread_set_main)((mono.mono_thread_current)());
            // The hook that was installed last is asked first.
            if let Some(folder) = preferred {
                let data = Box::leak(Box::new((mono, Preferred(folder.to_owned()))));
                (mono.mono_install_assembly_preload_hook)(preload, std::ptr::from_mut(data).cast());
            }
            Ok(Self { mono, domain })
        }
    }
    pub fn load(&self, bytes: &[u8], name: &str) -> Result<*mut Assembly, String> {
        load(self.mono, bytes, name)
    }
    /// Runs the Main method of a program.
    pub fn run(&self, program: *mut Assembly, name: &str, arguments: &[String]) -> i32 {
        let arguments: Vec<CString> = std::iter::once(name).chain(arguments.iter().map(String::as_str)).map(text).collect();
        let mut pointers: Vec<*mut c_char> = arguments.iter().map(|a| a.as_ptr().cast_mut()).collect();
        // SAFETY: the assembly is loaded and the arguments live until it is done.
        unsafe { (self.mono.mono_jit_exec)(self.domain, program, pointers.len() as c_int, pointers.as_mut_ptr()) }
    }
    pub fn method(&self, assembly: *mut Assembly, namespace: &str, class: &str, name: &str, parameters: i32) -> Result<*mut Method, String> {
        // SAFETY: the assembly is loaded, and null means there is no such thing.
        unsafe {
            let found = (self.mono.mono_class_from_name)((self.mono.mono_assembly_get_image)(assembly), text(namespace).as_ptr(), text(class).as_ptr());
            if found.is_null() {
                return Err(format!("there is no class {namespace}.{class}"));
            }
            let method = (self.mono.mono_class_get_method_from_name)(found, text(name).as_ptr(), parameters);
            if method.is_null() { Err(format!("{class} has no method {name}")) } else { Ok(method) }
        }
    }
    /// The text of an exception.
    pub fn describe(&self, exception: *mut Object) -> String {
        // SAFETY: the exception came from the runtime just now, so the collector knows it from this stack.
        unsafe {
            let mut other = std::ptr::null_mut();
            let string = (self.mono.mono_object_to_string)(exception, &mut other);
            if string.is_null() || !other.is_null() {
                return "an exception that cannot be shown".into();
            }
            let utf8 = (self.mono.mono_string_to_utf8)(string);
            let text = CStr::from_ptr(utf8).to_string_lossy().into_owned();
            (self.mono.mono_free)(utf8.cast());
            text
        }
    }
}
