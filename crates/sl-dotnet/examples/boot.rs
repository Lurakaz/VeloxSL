//! Starts the LabAPI support without a game: `boot <dedicated server> <settings folder> [frames]`. Every call answers with nothing.
use sl_dotnet::{Dotnet, Options, PREPARE};
use sl_plugin::host::{Caller, Nested};

struct Nobody;
impl Caller for Nobody {
    fn call(&mut self, id: u32, args: &[u8], _: &mut Vec<u8>) -> bool {
        let name = sl_plugin::api::calls().find(|c| c.0 == id).map_or("?", |c| c.1);
        tracing::debug!("{name} ({} bytes)", args.len());
        name != "?"
    }
}
fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();
    tracing_subscriber::fmt().with_env_filter(tracing_subscriber::EnvFilter::from_default_env()).init();
    if args.first().is_some_and(|a| a == PREPARE) {
        std::process::exit(sl_dotnet::prepare_here(&args[1..]));
    }
    let options = Options {
        install: (&args[0]).into(),
        app_folder: (&args[1]).into(),
        lab_folder: std::path::Path::new(&args[1]).join("LabAPI"),
        config_folder: std::path::Path::new(&args[1]).join("config").join("7777"),
        port: 7777,
        game_version: if cfg!(feature = "v14") { "14.2.9" } else { "15.0.0" }.into(),
        veloxsl: "test".into(),
        uptime: 0.,
    };
    println!("plugins there: {}", options.has_plugins());
    let started = std::time::Instant::now();
    let dotnet = match Dotnet::start(&options, &mut Nobody) {
        Ok(dotnet) => dotnet,
        Err(e) => {
            eprintln!("{e}");
            std::process::exit(1);
        }
    };
    println!("started after {:?}", started.elapsed());
    let frames = args.get(2).and_then(|a| a.parse().ok()).unwrap_or(10);
    let begun = std::time::Instant::now();
    for frame in 0..frames {
        dotnet.tick(f64::from(frame) / 60., 1. / 60., &mut Nobody);
    }
    println!("{frames} frames in {:?}", begun.elapsed());
    dotnet.stop(&mut Nobody);
}
