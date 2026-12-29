//! The game and the plugins run on the main thread, sometimes one inside of the other several times. Linux gives that thread 8 MB,
//! Windows what the program asks for.
fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    let of = |name| std::env::var(name).unwrap_or_default();
    if of("CARGO_CFG_TARGET_OS") == "windows" {
        let size = 16 << 20;
        let flag = if of("CARGO_CFG_TARGET_ENV") == "msvc" { format!("/STACK:{size}") } else { format!("-Wl,--stack,{size}") };
        println!("cargo:rustc-link-arg-bins={flag}");
    }
}
