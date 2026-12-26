import SwiftUI
import AppKit
import CryptoKit

/// The Mac's real chip, so an Intel build running under Rosetta still fetches Apple Silicon VLC.
let cpu: String = {
    var flag: Int32 = 0
    var size = MemoryLayout<Int32>.size
    return sysctlbyname("hw.optional.arm64", &flag, &size, nil, 0) == 0 && flag == 1 ? "arm64" : "x86_64"
}()
let channel = URL(string: "https://artifacts.videolan.org/vlc/nightly-macos-\(cpu)/")!
let vlcApp = URL(fileURLWithPath: "/Applications/VLC.app")

enum Phase {
    case working, good, warn, bad
    var color: Color {
        switch self {
        case .working: return Color(red: 1, green: 0.533, blue: 0)
        case .good: return Color(red: 0.42, green: 0.796, blue: 0.373)
        case .warn: return Color(red: 0.988, green: 0.882, blue: 0)
        case .bad: return Color(red: 1, green: 0.42, blue: 0.42)
        }
    }
    var icon: String {
        switch self {
        case .working: return "arrow.triangle.2.circlepath"
        case .good: return "checkmark"
        case .warn: return "exclamationmark.triangle"
        case .bad: return "xmark"
        }
    }
}

struct Commit: Decodable, Identifiable {
    let id: String, title: String, author_name: String, web_url: String
    var area: String { title.contains(":") ? String(title.prefix { $0 != ":" }).lowercased() : "other" }
}

struct Failure: LocalizedError {
    let errorDescription: String?
    init(_ text: String) { errorDescription = text }
}

@MainActor final class Model: ObservableObject {
    static let shared = Model()
    @Published var title = "Starting…"
    @Published var detail = ""
    @Published var phase = Phase.working
    @Published var progress: Double?
    @Published var busy = false
    @Published var builds: [String] = []
    @Published var commits: [Commit] = []
    @Published var newApp: URL?
    @Published var installed = UserDefaults.standard.string(forKey: "installed") { didSet { save(installed, "installed") } }
    @Published var previous = UserDefaults.standard.string(forKey: "previous") { didSet { save(previous, "previous") } }
    @Published var skipped = UserDefaults.standard.string(forKey: "skipped") { didSet { save(skipped, "skipped") } }
    @Published var history = UserDefaults.standard.stringArray(forKey: "history") ?? [] { didSet { save(history, "history") } }
    @AppStorage("auto") var auto = true
    @AppStorage("launch") var launch = false

    var latest: String? { builds.first }
    var pending: Bool { latest != nil && latest! > (installed ?? "") && latest != skipped }
    var vlcRunning: Bool { !NSRunningApplication.runningApplications(withBundleIdentifier: "org.videolan.vlc").isEmpty }
    private func save(_ value: Any?, _ key: String) { UserDefaults.standard.set(value, forKey: key) }

    private func set(_ t: String, _ d: String, _ p: Phase) { (title, detail, phase, progress) = (t, d, p, nil) }

    private func run(_ work: () async throws -> Void) async {
        guard !busy else { return }
        busy = true
        defer { busy = false }
        do { try await work() } catch { set("Couldn't finish that", error.localizedDescription, .bad) }
    }

    private func get(_ url: URL) async throws -> Data {
        let (data, response) = try await URLSession.shared.data(from: url)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw Failure("\(url.host ?? "The server") didn't answer. Try again later.") }
        return data
    }

    private func matches(_ pattern: String, in data: Data) -> [String] {
        let text = String(decoding: data, as: UTF8.self)
        let regex = try! NSRegularExpression(pattern: pattern)
        return regex.matches(in: text, range: NSRange(text.startIndex..., in: text))
            .compactMap { Range($0.range(at: 1), in: text).map { String(text[$0]) } }
    }

    /// The newest build that already has its .dmg, or nil if offline or still uploading.
    func newestBuild() async -> String? {
        guard let page = try? await get(channel),
              let folder = matches(#"href="(\d{8}-\d{4})/""#, in: page).max(),
              let files = try? await get(channel.appendingPathComponent(folder, isDirectory: true)),
              !matches(#"href="([^"/]+\.dmg)""#, in: files).isEmpty else { return nil }
        return folder
    }

    func check() async {
        await run {
            set("Checking for updates…", "\(cpu) nightly channel", .working)
            await checkSelf()
            let folders = matches(#"href="(\d{8}-\d{4})/""#, in: try await get(channel))
            builds = Array(Set(folders).sorted(by: >).prefix(15))
            guard let newest = latest else { throw Failure("No nightly builds are listed.") }
            if !FileManager.default.fileExists(atPath: vlcApp.path) { installed = nil }
            if !pending {
                if newest == skipped { set("Build skipped", "\(newest) was skipped.", .good) }
                else { set("VLC is up to date", "You're on the newest nightly.", .good) }
            } else if auto && vlcRunning {
                set("Update ready", "VLC is open. Quit it, or press Update now.", .warn)
            } else if auto && (installed != nil || !FileManager.default.fileExists(atPath: vlcApp.path)) {
                // A VLC this app didn't install is only replaced when you ask.
                try await install(newest)
            } else {
                set("Update available", "\(installed ?? "Unknown") → \(newest)", .warn)
            }
        }
        await loadCommits()
    }

    func choose(_ folder: String) async {
        await run { try await install(folder) }
        await loadCommits()
    }

    private func install(_ folder: String) async throws {
        set("Downloading", folder, .working)
        let base = channel.appendingPathComponent(folder, isDirectory: true)
        guard let name = matches(#"href="([^"/]+\.dmg)""#, in: try await get(base)).first(where: { !$0.contains("debug") })
        else { throw Failure("That build has no .dmg yet.") }

        let sums = String(decoding: try await get(base.appendingPathComponent("SHA512SUM")), as: UTF8.self)
        guard let expected = sums.split(whereSeparator: \.isNewline).first(where: { $0.hasSuffix(name) })?
            .split(separator: " ").first?.lowercased()
        else { throw Failure("No checksum for \(name), so it wasn't installed.") }

        let watcher = Watcher { [weak self] value in Task { @MainActor in self?.progress = value } }
        let (file, response) = try await URLSession.shared.download(from: base.appendingPathComponent(name), delegate: watcher)
        defer { try? FileManager.default.removeItem(at: file) }
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw Failure("The download failed.") }

        set("Verifying download…", "Checking SHA-512", .working)
        let data = try Data(contentsOf: file, options: .mappedIfSafe)
        guard SHA512.hash(data: data).map({ String(format: "%02x", $0) }).joined() == expected
        else { throw Failure("SHA-512 mismatch. Nothing was installed.") }

        set("Installing…", folder, .working)
        try await quitVLC()
        try await Task.detached { try Installer.install(dmg: file) }.value

        if installed != folder { previous = installed }
        installed = folder
        skipped = nil
        history = Array((["\(Date().formatted(date: .abbreviated, time: .shortened))  ·  \(folder)"] + history).prefix(20))
        set("VLC updated", "You now have nightly \(folder). Your settings were kept.", .good)
        if launch { openVLC() }
    }

    /// Asks VLC to quit, and forces it only if it hasn't after five seconds.
    private func quitVLC() async throws {
        let running = NSRunningApplication.runningApplications(withBundleIdentifier: "org.videolan.vlc")
        running.forEach { _ = $0.terminate() }
        for _ in 0..<20 where running.contains(where: { !$0.isTerminated }) {
            try await Task.sleep(nanoseconds: 250_000_000)
        }
        running.filter { !$0.isTerminated }.forEach { _ = $0.forceTerminate() }
    }

    func undo() async {
        guard let back = previous, let bad = installed else { return }
        await choose(back)
        if installed == back { skipped = bad }
    }

    func skip() {
        skipped = latest
        set("Build skipped", "You'll get the next nightly.", .good)
    }

    func openVLC() { NSWorkspace.shared.open(vlcApp) }

    private func hash(_ folder: String) async -> String? {
        guard let page = try? await get(channel.appendingPathComponent(folder, isDirectory: true)) else { return nil }
        return matches(#"-([0-9a-f]{7,40})\.dmg""#, in: page).first
    }

    private func loadCommits() async {
        commits = []
        guard let from = pending ? installed : previous, let to = pending ? latest : installed, from < to,
              let a = await hash(from), let b = await hash(to),
              let url = URL(string: "https://code.videolan.org/api/v4/projects/videolan%2Fvlc/repository/compare?from=\(a)&to=\(b)")
        else { return }
        struct Compare: Decodable { let commits: [Commit] }
        if let data = try? await get(url), let result = try? JSONDecoder().decode(Compare.self, from: data) {
            commits = Array(result.commits.reversed().prefix(150))
        }
    }

    /// Looks for a newer Mac build on the newest GitHub release that has one. It only offers the page; nothing self-installs.
    private func checkSelf() async {
        struct Release: Decodable { let html_url: URL; let draft: Bool; let prerelease: Bool; let assets: [Asset] }
        struct Asset: Decodable { let name: String }
        guard let mine = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String else { return }
        for page in 1...5 {
            guard let url = URL(string: "https://api.github.com/repos/strikrx/VLC-Updater/releases?per_page=100&page=\(page)"),
                  let data = try? await get(url), let releases = try? JSONDecoder().decode([Release].self, from: data),
                  !releases.isEmpty else { return }
            for release in releases where !release.draft && !release.prerelease {
                let versions = release.assets.compactMap { asset -> String? in
                    let parts = asset.name.split(separator: "-")
                    return parts.count == 4 && asset.name.hasPrefix("VLCUpdater-macOS-") && asset.name.hasSuffix("-\(cpu).dmg") ? String(parts[2]) : nil
                }
                guard !versions.isEmpty else { continue }
                newApp = versions.contains { $0.compare(mine, options: .numeric) == .orderedDescending } ? release.html_url : nil
                return
            }
        }
    }
}

final class Watcher: NSObject, URLSessionTaskDelegate {
    private let report: (Double) -> Void
    private var observation: NSKeyValueObservation?
    init(_ report: @escaping (Double) -> Void) { self.report = report }
    func urlSession(_ session: URLSession, didCreateTask task: URLSessionTask) {
        observation = task.progress.observe(\.fractionCompleted) { [report] p, _ in report(p.fractionCompleted) }
    }
}

enum Installer {
    @discardableResult static func sh(_ tool: String, _ args: [String]) throws -> Int32 {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        try p.run()
        p.waitUntilExit()
        return p.terminationStatus
    }

    /// Copies the new VLC beside the old one first, so a failure leaves the old app in place.
    static func install(dmg: URL) throws {
        let fm = FileManager.default
        let mount = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        guard try sh("/usr/bin/hdiutil", ["attach", dmg.path, "-nobrowse", "-readonly", "-mountpoint", mount.path]) == 0
        else { throw Failure("The disk image couldn't be opened.") }
        defer { _ = try? sh("/usr/bin/hdiutil", ["detach", mount.path, "-force"]) }

        let staged = URL(fileURLWithPath: "/Applications/.VLC-new.app")
        try? fm.removeItem(at: staged)
        defer { try? fm.removeItem(at: staged) }
        // Don't rely on the bundle keeping its name in future builds.
        let apps = try fm.contentsOfDirectory(at: mount, includingPropertiesForKeys: nil).filter { $0.pathExtension == "app" }
        guard let source = apps.first(where: { $0.lastPathComponent == "VLC.app" }) ?? apps.first
        else { throw Failure("No app was found in the disk image.") }
        guard try sh("/usr/bin/ditto", [source.path, staged.path]) == 0
        else { throw Failure("Couldn't copy VLC to Applications. An administrator account is needed.") }

        do {
            if fm.fileExists(atPath: vlcApp.path) { _ = try fm.replaceItemAt(vlcApp, withItemAt: staged) }
            else { try fm.moveItem(at: staged, to: vlcApp) }
        } catch {
            throw Failure("macOS blocked replacing VLC. Allow VLC Updater in System Settings, Privacy & Security, App Management, then try again.")
        }
    }
}
