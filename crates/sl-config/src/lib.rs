//! File-based configuration for the SCP:SL dedicated server.
#![forbid(unsafe_code)]

pub mod paths;
pub mod settings;
pub mod yaml;

pub use paths::{lab_api_folder, strip_path, ConfigPaths};
pub use settings::{
    relative_time_to_seconds, FriendlyFireAction, FriendlyFireDetector, GameConfig, GeoblockingMode,
};
pub use yaml::{parse_comma_separated_string, YamlConfig};

#[cfg(test)]
mod tests;
