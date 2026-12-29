//! TLS for the .NET runtime of the game.
//!
//! Its class libraries leave encryption to the engine, through a list of functions the engine hands them (`Mono.Unity.UnityTls`).
//! There is no engine here, so this is that list, with rustls behind it. Only clients are supported: plugins that ask websites.
use rustls::{
    client::danger::{HandshakeSignatureValid, ServerCertVerified, ServerCertVerifier},
    crypto::{verify_tls12_signature, verify_tls13_signature, CryptoProvider},
    pki_types::{CertificateDer, ServerName, UnixTime},
    CertificateError, ClientConfig, ClientConnection, DigitallySignedStruct, Error, RootCertStore, SignatureScheme,
};
use std::{
    ffi::{c_char, c_void},
    io::{self, Read, Write},
    ptr::{null, null_mut},
    sync::{
        atomic::{AtomicBool, Ordering},
        Arc, Mutex, OnceLock,
    },
};

/// The names of the list's fields in the class library this was written for. With any other list there is no TLS.
pub const FIELDS: &str = "UNITYTLS_INVALID_HANDLE UNITYTLS_TLSCTX_PROTOCOLRANGE_DEFAULT unitytls_errorstate_create unitytls_errorstate_raise_error \
unitytls_key_get_ref unitytls_key_parse_der unitytls_key_parse_pem unitytls_key_free unitytls_x509_export_der unitytls_x509list_get_ref \
unitytls_x509list_get_x509 unitytls_x509list_create unitytls_x509list_append unitytls_x509list_append_der unitytls_x509list_append_pem \
unitytls_x509list_free unitytls_x509verify_default_ca unitytls_x509verify_explicit_ca unitytls_tlsctx_create_server unitytls_tlsctx_create_client \
unitytls_tlsctx_server_require_client_authentication unitytls_tlsctx_set_certificate_callback unitytls_tlsctx_set_trace_callback \
unitytls_tlsctx_set_x509verify_callback unitytls_tlsctx_set_supported_ciphersuites unitytls_tlsctx_get_ciphersuite unitytls_tlsctx_get_protocol \
unitytls_tlsctx_process_handshake unitytls_tlsctx_read unitytls_tlsctx_write unitytls_tlsctx_notify_close unitytls_tlsctx_free \
unitytls_random_generate_bytes unitytls_x509verify_result_to_string unitytls_tlsctx_set_trace_level";

mod code {
    pub const SUCCESS: u32 = 0;
    pub const INVALID_ARGUMENT: u32 = 1;
    pub const INVALID_FORMAT: u32 = 2;
    pub const BUFFER_OVERFLOW: u32 = 5;
    pub const INTERNAL_ERROR: u32 = 7;
    pub const NOT_SUPPORTED: u32 = 8;
    pub const ENTROPY_SOURCE_FAILED: u32 = 9;
    pub const STREAM_CLOSED: u32 = 10;
    pub const WOULD_BLOCK: u32 = 0x10_0001;
}
mod verify {
    pub const SUCCESS: u32 = 0;
    pub const NOT_DONE: u32 = 0x8000_0000;
    pub const FATAL_ERROR: u32 = 0xffff_ffff;
    pub const EXPIRED: u32 = 1;
    pub const REVOKED: u32 = 2;
    pub const CN_MISMATCH: u32 = 4;
    pub const NOT_TRUSTED: u32 = 8;
    pub const FUTURE: u32 = 512;
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct ErrorState {
    magic: u32,
    code: u32,
    reserved: u64,
}
type Errors = *mut ErrorState;
/// Only the first error counts.
unsafe fn raise(errors: Errors, code: u32) {
    if let Some(errors) = errors.as_mut() {
        if errors.code == code::SUCCESS {
            errors.code = code;
        }
    }
}
unsafe fn failed(errors: Errors) -> bool {
    errors.as_ref().is_some_and(|e| e.code != code::SUCCESS)
}

#[repr(C)]
#[derive(Clone, Copy)]
pub struct Range {
    min: u32,
    max: u32,
}
/// Reads or writes the encrypted bytes. The class library asks its socket.
type Transfer = unsafe extern "C" fn(*mut c_void, *mut u8, usize, Errors) -> usize;
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Callbacks {
    read: Transfer,
    write: Transfer,
    data: *mut c_void,
}
/// Judges the certificates of a connection.
type Verify = unsafe extern "C" fn(*mut c_void, u64, Errors) -> u32;
/// Is told every certificate of a chain and what was found.
type Found = unsafe extern "C" fn(*mut c_void, u64, u32, Errors) -> u32;

type Certificate = CertificateDer<'static>;
type Certificates = Vec<Box<Certificate>>;

/// The other one needs a C compiler with an assembler of its own on every system.
#[allow(deprecated)]
fn provider() -> Arc<CryptoProvider> {
    static PROVIDER: OnceLock<Arc<CryptoProvider>> = OnceLock::new();
    PROVIDER.get_or_init(|| Arc::new(rustls::crypto::ring::default_provider())).clone()
}
/// Checks certificates against the usual authorities.
fn authorities() -> Arc<rustls::client::WebPkiServerVerifier> {
    static VERIFIER: OnceLock<Arc<rustls::client::WebPkiServerVerifier>> = OnceLock::new();
    let make = || {
        let roots = RootCertStore { roots: webpki_roots::TLS_SERVER_ROOTS.to_vec() };
        rustls::client::WebPkiServerVerifier::builder_with_provider(Arc::new(roots), provider()).build().expect("there are authorities")
    };
    VERIFIER.get_or_init(make).clone()
}
fn check(verifier: &dyn ServerCertVerifier, chain: &[Certificate], name: &str) -> u32 {
    let Some((leaf, others)) = chain.split_first() else { return verify::NOT_TRUSTED };
    let Ok(name) = ServerName::try_from(name.to_owned()) else { return verify::CN_MISMATCH };
    match verifier.verify_server_cert(leaf, others, &name, &[], UnixTime::now()) {
        Ok(_) => verify::SUCCESS,
        Err(Error::InvalidCertificate(e)) => match e {
            CertificateError::Expired | CertificateError::ExpiredContext { .. } => verify::EXPIRED,
            CertificateError::NotValidYet | CertificateError::NotValidYetContext { .. } => verify::FUTURE,
            CertificateError::Revoked => verify::REVOKED,
            CertificateError::NotValidForName | CertificateError::NotValidForNameContext { .. } => verify::CN_MISMATCH,
            _ => verify::NOT_TRUSTED,
        },
        Err(_) => verify::FATAL_ERROR,
    }
}

/// Lets the class library decide about a certificate, with whatever plugins told it.
#[derive(Debug)]
struct Judge {
    /// The function and its data, as numbers.
    asked: Mutex<Option<(usize, usize)>>,
    result: Mutex<u32>,
}
impl Judge {
    fn result(&self) -> u32 {
        *self.result.lock().unwrap_or_else(|e| e.into_inner())
    }
}
impl ServerCertVerifier for Judge {
    fn verify_server_cert(&self, leaf: &CertificateDer<'_>, others: &[CertificateDer<'_>], name: &ServerName<'_>, _: &[u8], _: UnixTime) -> Result<ServerCertVerified, Error> {
        let chain: Vec<Certificate> = std::iter::once(leaf).chain(others).map(|c| c.clone().into_owned()).collect();
        let asked = *self.asked.lock().unwrap_or_else(|e| e.into_inner());
        let result = match asked {
            Some((function, data)) => {
                let chain: Certificates = chain.into_iter().map(Box::new).collect();
                let mut errors = ErrorState { magic: 0, code: 0, reserved: 0 };
                // SAFETY: the class library set both, and keeps them as long as the connection. The list lives until it returned.
                let result = unsafe {
                    let function = std::mem::transmute::<usize, Verify>(function);
                    function(data as *mut c_void, &raw const chain as u64, &mut errors)
                };
                if errors.code != code::SUCCESS && result == verify::SUCCESS { verify::FATAL_ERROR } else { result }
            }
            None => check(&*authorities(), &chain, &name.to_str()),
        };
        *self.result.lock().unwrap_or_else(|e| e.into_inner()) = result;
        if result == verify::SUCCESS { Ok(ServerCertVerified::assertion()) } else { Err(Error::InvalidCertificate(CertificateError::ApplicationVerificationFailure)) }
    }
    fn verify_tls12_signature(&self, message: &[u8], cert: &CertificateDer<'_>, signed: &DigitallySignedStruct) -> Result<HandshakeSignatureValid, Error> {
        verify_tls12_signature(message, cert, signed, &provider().signature_verification_algorithms)
    }
    fn verify_tls13_signature(&self, message: &[u8], cert: &CertificateDer<'_>, signed: &DigitallySignedStruct) -> Result<HandshakeSignatureValid, Error> {
        verify_tls13_signature(message, cert, signed, &provider().signature_verification_algorithms)
    }
    fn supported_verify_schemes(&self) -> Vec<SignatureScheme> {
        provider().signature_verification_algorithms.supported_schemes()
    }
}

/// One connection.
pub struct Context {
    connection: ClientConnection,
    callbacks: Callbacks,
    judge: Arc<Judge>,
    /// The beginning of the record that is arriving.
    record: Vec<u8>,
}
/// The encrypted side of a connection.
struct Wire(Callbacks);
impl Wire {
    fn transfer(&self, function: Transfer, data: *mut u8, length: usize) -> io::Result<usize> {
        let mut errors = ErrorState { magic: 0, code: 0, reserved: 0 };
        // SAFETY: the class library gave these with the context, for buffers of the length it is told.
        let count = unsafe { function(self.0.data, data, length, &mut errors) };
        match errors.code {
            code::SUCCESS => Ok(count.min(length)),
            code if (code::WOULD_BLOCK..code::WOULD_BLOCK + 3).contains(&code) => Err(io::ErrorKind::WouldBlock.into()),
            code::STREAM_CLOSED => Ok(0),
            _ => Err(io::ErrorKind::ConnectionAborted.into()),
        }
    }
}
impl Write for Wire {
    fn write(&mut self, buffer: &[u8]) -> io::Result<usize> {
        self.transfer(self.0.write, buffer.as_ptr().cast_mut(), buffer.len())
    }
    fn flush(&mut self) -> io::Result<()> {
        Ok(())
    }
}
impl Context {
    /// Sends what waits to be sent. `Some` with an error code if it could not.
    fn send(&mut self) -> Option<u32> {
        let mut wire = Wire(self.callbacks);
        while self.connection.wants_write() {
            match self.connection.write_tls(&mut wire) {
                Ok(0) => return Some(code::STREAM_CLOSED),
                Ok(_) => {}
                Err(e) if e.kind() == io::ErrorKind::WouldBlock => return Some(code::WOULD_BLOCK),
                Err(_) => return Some(code::INTERNAL_ERROR),
            }
        }
        None
    }
    /// Takes in one record of the other side. The class library waits for as many bytes as it was asked for, so never ask for more than will come.
    fn receive(&mut self) -> Result<(), u32> {
        let wire = Wire(self.callbacks);
        loop {
            let have = self.record.len();
            // What kind of record it is, two bytes of version, and the length of the rest.
            let need = if have < 5 { 5 } else { 5 + usize::from(u16::from_be_bytes([self.record[3], self.record[4]])) };
            if have >= 5 && have == need {
                break;
            }
            self.record.resize(need, 0);
            let read = wire.transfer(self.callbacks.read, self.record[have..].as_mut_ptr(), need - have);
            self.record.truncate(have + *read.as_ref().unwrap_or(&0));
            match read {
                Ok(0) => return Err(code::STREAM_CLOSED),
                Ok(_) => {}
                Err(e) if e.kind() == io::ErrorKind::WouldBlock => return Err(code::WOULD_BLOCK),
                Err(_) => return Err(code::INTERNAL_ERROR),
            }
        }
        let mut record = self.record.as_slice();
        while !record.is_empty() {
            let taken = self.connection.read_tls(&mut record);
            if !matches!(taken, Ok(1..)) || self.connection.process_new_packets().is_err() {
                // The alert that says why.
                let _ = self.send();
                return Err(code::INTERNAL_ERROR);
            }
        }
        self.record.clear();
        Ok(())
    }
    fn shake_hands(&mut self) -> Result<u32, u32> {
        loop {
            if let Some(error) = self.send() {
                return Err(error);
            }
            if !self.connection.is_handshaking() {
                return Ok(self.judge.result());
            }
            match self.receive() {
                Ok(()) => {}
                // A certificate nobody trusts is a result, not an error.
                Err(code::INTERNAL_ERROR) if !matches!(self.judge.result(), verify::SUCCESS | verify::NOT_DONE) => return Ok(self.judge.result()),
                Err(error) => return Err(error),
            }
        }
    }
    fn read(&mut self, buffer: &mut [u8]) -> Result<usize, u32> {
        loop {
            match self.connection.reader().read(buffer) {
                Ok(0) if !buffer.is_empty() => return Err(code::STREAM_CLOSED),
                Ok(count) => return Ok(count),
                Err(e) if e.kind() == io::ErrorKind::WouldBlock => self.receive()?,
                Err(_) => return Err(code::STREAM_CLOSED),
            }
            if let Some(error) = self.send().filter(|e| *e != code::WOULD_BLOCK) {
                return Err(error);
            }
        }
    }
}

unsafe fn bytes<'a>(data: *const u8, length: usize) -> &'a [u8] {
    if data.is_null() { &[] } else { std::slice::from_raw_parts(data, length) }
}
/// Lists and certificates go around as the address of what they are.
unsafe fn list<'a>(handle: u64) -> &'a [Box<Certificate>] {
    (handle as usize as *const Certificates).as_ref().map_or(&[], Vec::as_slice)
}

extern "C" fn errorstate_create() -> ErrorState {
    ErrorState { magic: 0x06cb_fac7, code: code::SUCCESS, reserved: 0 }
}
unsafe extern "C" fn errorstate_raise(errors: Errors, code: u32) {
    raise(errors, code);
}
// Keys are only for servers and for clients with a certificate of their own.
unsafe extern "C" fn key_ref(key: *mut c_void, _: Errors) -> u64 {
    key as u64
}
unsafe extern "C" fn key_parse(_: *const u8, _: usize, _: *const u8, _: usize, errors: Errors) -> *mut c_void {
    raise(errors, code::NOT_SUPPORTED);
    null_mut()
}
extern "C" fn key_free(_: *mut c_void) {}

unsafe extern "C" fn x509_export(certificate: u64, buffer: *mut u8, length: usize, errors: Errors) -> usize {
    let Some(certificate) = (certificate as usize as *const Certificate).as_ref() else {
        raise(errors, code::INVALID_ARGUMENT);
        return 0;
    };
    if !buffer.is_null() {
        if length < certificate.len() {
            raise(errors, code::BUFFER_OVERFLOW);
            return 0;
        }
        buffer.copy_from_nonoverlapping(certificate.as_ptr(), certificate.len());
    }
    certificate.len()
}
unsafe extern "C" fn list_ref(list: *mut Certificates, _: Errors) -> u64 {
    list as u64
}
unsafe extern "C" fn list_get(handle: u64, index: usize, _: Errors) -> u64 {
    // The end of the list is an invalid handle, and no error.
    list(handle).get(index).map_or(0, |c| &raw const **c as u64)
}
extern "C" fn list_create(_: Errors) -> *mut Certificates {
    Box::into_raw(Box::default())
}
unsafe extern "C" fn list_append(list: *mut Certificates, certificate: u64, errors: Errors) {
    match (list.as_mut(), (certificate as usize as *const Certificate).as_ref()) {
        (Some(list), Some(certificate)) => list.push(Box::new(certificate.clone())),
        _ => raise(errors, code::INVALID_ARGUMENT),
    }
}
unsafe extern "C" fn list_append_der(list: *mut Certificates, data: *const u8, length: usize, errors: Errors) {
    match list.as_mut() {
        Some(list) if length > 0 => list.push(Box::new(CertificateDer::from(bytes(data, length).to_vec()))),
        _ => raise(errors, code::INVALID_ARGUMENT),
    }
}
unsafe extern "C" fn list_append_pem(_: *mut Certificates, _: *const u8, _: usize, errors: Errors) {
    raise(errors, code::NOT_SUPPORTED);
}
unsafe extern "C" fn list_free(list: *mut Certificates) {
    if !list.is_null() {
        drop(Box::from_raw(list));
    }
}
unsafe fn chain_of(handle: u64) -> Vec<Certificate> {
    list(handle).iter().map(|c| (**c).clone()).collect()
}
/// The class library fills the chain it shows to plugins with this.
unsafe fn found(chain: u64, result: u32, tell: Option<Found>, data: *mut c_void, errors: Errors) -> u32 {
    if let Some(tell) = tell {
        for certificate in list(chain) {
            tell(data, &raw const **certificate as u64, result, errors);
        }
    }
    result
}
unsafe extern "C" fn verify_default(chain: u64, name: *const u8, length: usize, tell: Option<Found>, data: *mut c_void, errors: Errors) -> u32 {
    let Ok(name) = std::str::from_utf8(bytes(name, length)) else {
        raise(errors, code::INVALID_FORMAT);
        return verify::FATAL_ERROR;
    };
    found(chain, check(&*authorities(), &chain_of(chain), name), tell, data, errors)
}
unsafe extern "C" fn verify_explicit(chain: u64, trusted: u64, name: *const u8, length: usize, tell: Option<Found>, data: *mut c_void, errors: Errors) -> u32 {
    let Ok(name) = std::str::from_utf8(bytes(name, length)) else {
        raise(errors, code::INVALID_FORMAT);
        return verify::FATAL_ERROR;
    };
    let mut roots = RootCertStore::empty();
    roots.add_parsable_certificates(chain_of(trusted));
    let result = match rustls::client::WebPkiServerVerifier::builder_with_provider(Arc::new(roots), provider()).build() {
        Ok(verifier) => check(&*verifier, &chain_of(chain), name),
        Err(_) => verify::NOT_TRUSTED,
    };
    found(chain, result, tell, data, errors)
}

unsafe extern "C" fn create_server(_: Range, _: Callbacks, _: u64, _: u64, errors: Errors) -> *mut Context {
    raise(errors, code::NOT_SUPPORTED);
    null_mut()
}
unsafe extern "C" fn create_client(_: Range, callbacks: Callbacks, name: *const u8, length: usize, errors: Errors) -> *mut Context {
    let name = std::str::from_utf8(bytes(name, length)).ok().and_then(|n| ServerName::try_from(n.to_owned()).ok());
    let Some(name) = name else {
        raise(errors, code::INVALID_ARGUMENT);
        return null_mut();
    };
    let judge = Arc::new(Judge { asked: Mutex::new(None), result: Mutex::new(verify::NOT_DONE) });
    let versions = ClientConfig::builder_with_provider(provider()).with_safe_default_protocol_versions();
    let config = versions.map(|c| c.dangerous().with_custom_certificate_verifier(judge.clone()).with_no_client_auth());
    match config.and_then(|c| ClientConnection::new(Arc::new(c), name)) {
        Ok(connection) => Box::into_raw(Box::new(Context { connection, callbacks, judge, record: Vec::new() })),
        Err(_) => {
            raise(errors, code::INTERNAL_ERROR);
            null_mut()
        }
    }
}
extern "C" fn require_authentication(_: *mut Context, _: u64, _: Errors) {}
extern "C" fn set_unused(_: *mut Context, _: *const c_void, _: *mut c_void, _: Errors) {}
unsafe extern "C" fn set_verify(context: *mut Context, function: *const c_void, data: *mut c_void, errors: Errors) {
    match context.as_ref() {
        Some(context) => {
            let asked = (!function.is_null()).then_some((function as usize, data as usize));
            *context.judge.asked.lock().unwrap_or_else(|e| e.into_inner()) = asked;
        }
        None => raise(errors, code::INVALID_ARGUMENT),
    }
}
extern "C" fn set_suites(_: *mut Context, _: *const u32, _: usize, _: Errors) {}
unsafe extern "C" fn get_suite(context: *mut Context, _: Errors) -> u32 {
    let suite = context.as_ref().and_then(|c| c.connection.negotiated_cipher_suite());
    suite.map_or(0xff_ffff, |s| u16::from(s.suite()).into())
}
extern "C" fn get_protocol(_: *mut Context, _: Errors) -> u32 {
    // The newest it has a name for.
    2
}
unsafe extern "C" fn handshake(context: *mut Context, errors: Errors) -> u32 {
    let Some(context) = context.as_mut().filter(|_| !failed(errors)) else {
        raise(errors, code::INVALID_ARGUMENT);
        return verify::NOT_DONE;
    };
    match context.shake_hands() {
        Ok(result) => result,
        Err(error) => {
            raise(errors, error);
            verify::NOT_DONE
        }
    }
}
unsafe extern "C" fn read(context: *mut Context, buffer: *mut u8, length: usize, errors: Errors) -> usize {
    let Some(context) = context.as_mut().filter(|_| !buffer.is_null() && !failed(errors)) else {
        raise(errors, code::INVALID_ARGUMENT);
        return 0;
    };
    // SAFETY: the class library pins an array of at least this length.
    match context.read(std::slice::from_raw_parts_mut(buffer, length)) {
        Ok(count) => count,
        Err(error) => {
            raise(errors, error);
            0
        }
    }
}
unsafe extern "C" fn write(context: *mut Context, buffer: *const u8, length: usize, errors: Errors) -> usize {
    let Some(context) = context.as_mut().filter(|_| !failed(errors)) else {
        raise(errors, code::INVALID_ARGUMENT);
        return 0;
    };
    // Everything is taken in at once. What the socket does not take now goes with the next call.
    let taken = context.connection.writer().write(bytes(buffer, length)).unwrap_or(0);
    match context.send() {
        Some(code::WOULD_BLOCK) | None => {}
        Some(error) => raise(errors, error),
    }
    taken
}
unsafe extern "C" fn notify_close(context: *mut Context, _: Errors) {
    if let Some(context) = context.as_mut() {
        context.connection.send_close_notify();
        let _ = context.send();
    }
}
unsafe extern "C" fn free(context: *mut Context) {
    if !context.is_null() {
        drop(Box::from_raw(context));
    }
}
unsafe extern "C" fn random(buffer: *mut u8, length: usize, errors: Errors) {
    if buffer.is_null() || provider().secure_random.fill(std::slice::from_raw_parts_mut(buffer, length)).is_err() {
        raise(errors, code::ENTROPY_SOURCE_FAILED);
    }
}
extern "C" fn result_text(result: u32) -> *const c_char {
    match result {
        verify::SUCCESS => c"The certificate is valid.",
        verify::NOT_TRUSTED => c"The certificate is not trusted.",
        verify::EXPIRED => c"The certificate has expired.",
        verify::CN_MISMATCH => c"The certificate is for another name.",
        _ => c"The certificate is not valid.",
    }
    .as_ptr()
}
extern "C" fn set_level(_: *mut Context, _: u32) {}

/// The list, field by field as [`FIELDS`] names them.
#[repr(C)]
struct Interface {
    invalid: u64,
    versions: Range,
    functions: [*const c_void; 33],
}
// SAFETY: nobody changes it.
unsafe impl Sync for Interface {}

static INTERFACE: Interface = Interface {
    invalid: 0,
    versions: Range { min: 2, max: 2 },
    functions: [
        errorstate_create as *const c_void,
        errorstate_raise as *const c_void,
        key_ref as *const c_void,
        key_parse as *const c_void,
        key_parse as *const c_void,
        key_free as *const c_void,
        x509_export as *const c_void,
        list_ref as *const c_void,
        list_get as *const c_void,
        list_create as *const c_void,
        list_append as *const c_void,
        list_append_der as *const c_void,
        list_append_pem as *const c_void,
        list_free as *const c_void,
        verify_default as *const c_void,
        verify_explicit as *const c_void,
        create_server as *const c_void,
        create_client as *const c_void,
        require_authentication as *const c_void,
        set_unused as *const c_void,
        set_unused as *const c_void,
        set_verify as *const c_void,
        set_suites as *const c_void,
        get_suite as *const c_void,
        get_protocol as *const c_void,
        handshake as *const c_void,
        read as *const c_void,
        write as *const c_void,
        notify_close as *const c_void,
        free as *const c_void,
        random as *const c_void,
        result_text as *const c_void,
        set_level as *const c_void,
    ],
};

/// Whether the class library of this game has the list this one is for.
static KNOWN: AtomicBool = AtomicBool::new(false);
/// Compares the names of the fields. Without a match, encrypted connections fail in the class library, with a message that says so.
pub fn offer(fields: &[u8]) -> bool {
    let known = fields == FIELDS.as_bytes();
    KNOWN.store(known, Ordering::Relaxed);
    known
}
/// What the class library asks for: the address of the list.
pub extern "C" fn interface() -> *const c_void {
    if KNOWN.load(Ordering::Relaxed) { (&raw const INTERFACE).cast() } else { null() }
}

#[cfg(test)]
mod tests {
    use super::*;
    /// An authority made for this test, and a certificate it gave to `plugins.example`.
    const AUTHORITY: &str = "308201893082012fa00302010202144581672718b147f3c80635bf225f3713138c8029300a06082a8648ce3d04030230193117301506035504030c0e5465737420\
        417574686f726974793020170d3236313232383039333631385a180f32313236313230343039333631385a30193117301506035504030c0e546573742041757468\
        6f726974793059301306072a8648ce3d020106082a8648ce3d030107034200042f2510309ed5fc0e6bff959094919d5cd24e7f38d423b7c39c647628a630203454\
        95449981b5a5a91fa1e23d0f7330904b8ee3bb84b670953d1f98a4d4568a0da3533051301d0603551d0e04160414febf3605985134064565637b68297b6b35178d\
        8d301f0603551d23041830168014febf3605985134064565637b68297b6b35178d8d300f0603551d130101ff040530030101ff300a06082a8648ce3d0403020348\
        0030450221008a02ff9dfdde1c114e68457c94fd7718b0511c4cfff7b22cfc0b4bbff5dcd04302205227539747d299856e0c17ccb1c0c85dd699d80b5c1fe18ea5\
        2acee1400d46f0";
    const CERTIFICATE: &str = "308201a030820146a00302010202147f35208d619b004dcce12199942d8e25bba2319d300a06082a8648ce3d04030230193117301506035504030c0e5465737420\
        417574686f726974793020170d3236313232383039333631385a180f32313236313230343039333631385a301a3118301606035504030c0f706c7567696e732e65\
        78616d706c653059301306072a8648ce3d020106082a8648ce3d03010703420004599d958364328b4c3fa46a8aff38074aefdbaae255ca49800630e2801ea11dfb\
        baae9623955ab203f7c61e2ac0eb7520f2e9e70a6308b2dfa511b155a4c1a36ca3693067301a0603551d1104133011820f706c7567696e732e6578616d706c6530\
        090603551d1304023000301d0603551d0e0416041473e3e3cb6072f176d1e25bf966622b21eb7db5c3301f0603551d23041830168014febf360598513406456563\
        7b68297b6b35178d8d300a06082a8648ce3d0403020348003045022100b7983ed8f414d86c0cb882b6e7e5be7cefc454d24e8c4cbd588244cd2020db600220487f\
        743cb23954788116b1a4f219331da2f688cdbc662be513201d84ddda0d3f";
    fn der(text: &str) -> Vec<u8> {
        (0..text.len()).step_by(2).map(|i| u8::from_str_radix(&text[i..i + 2], 16).unwrap()).collect()
    }
    #[test]
    fn the_list_has_a_function_for_every_name() {
        assert_eq!(FIELDS.split(' ').count(), INTERFACE.functions.len() + 2);
        assert_eq!(size_of::<Interface>(), 16 + 8 * INTERFACE.functions.len());
    }
    #[test]
    fn only_known_authorities_and_the_right_name_are_trusted() {
        unsafe extern "C" fn count(data: *mut c_void, certificate: u64, _: u32, _: Errors) -> u32 {
            *data.cast::<usize>() += (certificate as usize as *const Certificate).as_ref().map_or(0, |c| c.len());
            0
        }
        unsafe {
            let errors = &mut errorstate_create();
            let (chain, trusted, nobody) = (list_create(errors), list_create(errors), list_create(errors));
            let (leaf, authority) = (der(CERTIFICATE), der(AUTHORITY));
            list_append_der(chain, leaf.as_ptr(), leaf.len(), errors);
            list_append_der(trusted, authority.as_ptr(), authority.len(), errors);
            let mut seen = 0usize;
            let mut judge = |trusted: *mut Certificates, name: &str| {
                verify_explicit(list_ref(chain, errors), list_ref(trusted, errors), name.as_ptr(), name.len(), Some(count), (&raw mut seen).cast(), errors)
            };
            assert_eq!(judge(trusted, "plugins.example"), verify::SUCCESS);
            assert_eq!(judge(trusted, "other.example"), verify::CN_MISMATCH);
            assert_eq!(judge(nobody, "plugins.example"), verify::NOT_TRUSTED);
            assert_eq!(seen, 3 * leaf.len());
            let name = "plugins.example";
            assert_eq!(verify_default(list_ref(chain, errors), name.as_ptr(), name.len(), None, null_mut(), errors), verify::NOT_TRUSTED);
            assert_eq!(errors.code, code::SUCCESS);
            for list in [chain, trusted, nobody] {
                list_free(list);
            }
        }
    }
}
