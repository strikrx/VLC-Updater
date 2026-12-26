import SwiftUI
import UserNotifications

@main struct Entry {
    @MainActor static func main() {
        guard CommandLine.arguments.contains("--background-check") else { return VLCUpdaterApp.main() }
        Task { await Background.run(); exit(0) }
        dispatchMain()
    }
}

/// A per-user LaunchAgent starts the app with --background-check. It only notifies and never installs.
enum Background {
    static let label = "surf.devs.vlcupdater.background"
    static let choices = [1, 3, 6, 12, 24]
    static let plist = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(label).plist")
    static var installed: Bool { Bundle.main.bundlePath.contains("/Applications/") }

    static func schedule(on: Bool, hours: Int) throws {
        let user = "gui/\(getuid())"
        try Installer.sh("/bin/launchctl", ["bootout", "\(user)/\(label)"]) // fails harmlessly if not loaded
        guard on else {
            if FileManager.default.fileExists(atPath: plist.path) { try FileManager.default.removeItem(at: plist) }
            return
        }
        guard let exe = Bundle.main.executablePath else { throw Failure("The app's own path wasn't found.") }
        let job: [String: Any] = ["Label": label, "ProgramArguments": [exe, "--background-check"],
                                  "RunAtLoad": true, "StartInterval": hours * 3600]
        try FileManager.default.createDirectory(at: plist.deletingLastPathComponent(), withIntermediateDirectories: true)
        try PropertyListSerialization.data(fromPropertyList: job, format: .xml, options: 0).write(to: plist)
        guard try Installer.sh("/bin/launchctl", ["bootstrap", user, plist.path]) == 0
        else { throw Failure("macOS didn't accept the schedule. Turn it off and on again.") }
    }

    static func register() {
        let actions = [("update", "Update now", UNNotificationActionOptions.foreground),
                       ("skip", "Skip this build", []), ("remind", "Remind me later", [])]
            .map { UNNotificationAction(identifier: $0.0, title: $0.1, options: $0.2) }
        UNUserNotificationCenter.current().setNotificationCategories(
            [UNNotificationCategory(identifier: "nightly", actions: actions, intentIdentifiers: [])])
    }

    @MainActor static func run() async {
        let store = UserDefaults.standard
        guard let build = await Model.shared.newestBuild() else { return }
        store.set(Date(), forKey: "lastBackground")
        guard build > (store.string(forKey: "installed") ?? ""),
              build != store.string(forKey: "skipped"),
              build != store.string(forKey: "notified"),
              Date() >= (store.object(forKey: "snooze") as? Date ?? .distantPast) else { return }
        register()
        let content = UNMutableNotificationContent()
        content.title = "New VLC nightly available"
        content.body = "\(build). Open VLC Updater to install it."
        content.categoryIdentifier = "nightly"
        content.userInfo = ["build": build]
        do {
            try await UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: "nightly", content: content, trigger: nil))
            store.set(build, forKey: "notified")
        } catch { NSLog("Notification failed: \(error.localizedDescription)") }
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate, UNUserNotificationCenterDelegate {
    private let started = Date()

    func applicationWillFinishLaunching(_ notification: Notification) {
        UNUserNotificationCenter.current().delegate = self
        Background.register()
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification) async -> UNNotificationPresentationOptions { [.banner] }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        let action = response.actionIdentifier
        let build = response.notification.request.content.userInfo["build"] as? String
        await handle(action, build)
    }

    @MainActor private func handle(_ action: String, _ build: String?) async {
        let model = Model.shared
        switch action {
        case "skip": model.skipped = build
        case "remind":
            UserDefaults.standard.set(Date().addingTimeInterval(86400), forKey: "snooze")
            UserDefaults.standard.removeObject(forKey: "notified")
        case "update":
            await model.check()
            if model.pending, let newest = model.latest { await model.choose(newest) }
            return
        default: return
        }
        // Opened only to handle the button: close again before anything installs.
        if Date().timeIntervalSince(started) < 2 { NSApp.terminate(nil) }
    }
}
