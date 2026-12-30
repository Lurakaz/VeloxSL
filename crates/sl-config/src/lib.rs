//! File-based configuration for the SCP:SL dedicated server.
#![forbid(unsafe_code)]

/// Whether this is built for SCP:SL 14.2.9 instead of 15.0. The code for both is in the same
/// places, so that whoever changes one sees the other.
pub const V14: bool = cfg!(feature = "v14");

/// GameCore.Version.VersionString.
pub const GAME_VERSION: &str = if V14 { "14.2.9" } else { "15.0.0-public-beta-2-78f82a89" };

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
