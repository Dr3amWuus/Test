import Foundation

/// Central place for brand strings. The app name is **not final** — change it
/// here and it updates everywhere in the UI. Bundle/product name lives in
/// `ios/project.yml`.
enum AppConfig {
    /// Full display name, e.g. shown as the launch wordmark.
    static let displayName = "NOVA · SOUND"

    /// Wordmark rendered with the "▶" glyph in headers/status bars.
    static let wordmark = "▶ NOVA · SOUND"

    /// Greeting shown on Home (time-of-day aware).
    static var greeting: String {
        switch Calendar.current.component(.hour, from: Date()) {
        case 5..<11:  return "GUTEN MORGEN"
        case 11..<17: return "GUTEN TAG"
        case 17..<23: return "GUTEN ABEND"
        default:      return "GUTE NACHT"
        }
    }
}
