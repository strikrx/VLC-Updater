import SwiftUI
import UserNotifications

struct VLCUpdaterApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @StateObject private var model = Model.shared
    var body: some Scene {
        Window("VLC Updater", id: "main") {
            Shell().environmentObject(model)
                .frame(minWidth: 700, minHeight: 600)
                .preferredColorScheme(.dark)
                .tint(Phase.working.color)
                .task {
                    // Lets a notification button be handled before anything installs.
                    try? await Task.sleep(nanoseconds: 2_000_000_000)
                    repeat {
                        await model.check()
                        try? await Task.sleep(nanoseconds: 4 * 3600 * 1_000_000_000)
                    } while !Task.isCancelled
                }
        }
        .defaultSize(width: 920, height: 760)
        .commands {
            CommandMenu("VLC") {
                Button("Check for Updates") { Task { await model.check() } }.keyboardShortcut("r").disabled(model.busy)
                Button("Launch VLC") { model.openVLC() }.keyboardShortcut("l")
            }
        }
        MenuBarExtra("VLC Updater", systemImage: "arrow.triangle.2.circlepath") {
            MenuItems().environmentObject(model)
        }
    }
}

struct MenuItems: View {
    @EnvironmentObject var model: Model
    @Environment(\.openWindow) private var openWindow
    var body: some View {
        Text(model.title)
        if let build = model.installed { Text("Installed: \(pretty(build))") }
        Divider()
        Button("Check for Updates") { Task { await model.check() } }.disabled(model.busy)
        Button("Launch VLC") { model.openVLC() }
        Button("Open VLC Updater") { openWindow(id: "main"); NSApp.activate(ignoringOtherApps: true) }
        Divider()
        Button("Quit") { NSApp.terminate(nil) }.disabled(model.busy)
    }
}

/// "20261225-0431" becomes "25 Dec 2026, 04:31 build" in the user's own format.
func pretty(_ folder: String) -> String {
    let input = DateFormatter()
    input.locale = Locale(identifier: "en_US_POSIX")
    input.timeZone = TimeZone(identifier: "UTC")
    input.dateFormat = "yyyyMMdd-HHmm"
    guard let date = input.date(from: folder) else { return folder }
    var style = Date.FormatStyle(date: .abbreviated, time: .shortened)
    style.timeZone = input.timeZone
    return date.formatted(style)
}

extension View {
    func card(_ radius: CGFloat = 12) -> some View {
        padding(16).frame(maxWidth: .infinity, alignment: .leading)
            .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: radius))
            .overlay(RoundedRectangle(cornerRadius: radius).stroke(Color.white.opacity(0.08)))
    }
}

struct Shell: View {
    @EnvironmentObject var model: Model
    @State private var page: String? = "Home"
    private let pages = [("Home", "house"), ("Builds", "square.stack"), ("Settings", "gearshape"), ("About", "info.circle")]

    var body: some View {
        NavigationSplitView {
            List(pages, id: \.0, selection: $page) { Label($0.0, systemImage: $0.1) }
                .navigationSplitViewColumnWidth(190)
                .safeAreaInset(edge: .top) {
                    VStack(spacing: 6) {
                        Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 72, height: 72)
                        Text("VLC Updater").font(.headline)
                    }.padding(.vertical, 12)
                }
        } detail: {
            VStack(spacing: 12) {
                if let url = model.newApp {
                    HStack { Text("A newer VLC Updater is ready"); Spacer(); Link("Download", destination: url) }.card()
                }
                StatusCard()
                switch page {
                case "Builds": Builds()
                case "Settings": Settings()
                case "About": About()
                default: Home()
                }
                ActionBar()
            }
            .padding(20)
            .background(Color.black)
        }
    }
}

struct StatusCard: View {
    @EnvironmentObject var model: Model
    var body: some View {
        VStack(spacing: 16) {
            HStack(spacing: 18) {
                Image(systemName: model.phase.icon).font(.title2).foregroundStyle(model.phase.color)
                    .frame(width: 56, height: 56).background(model.phase.color.opacity(0.2), in: Circle())
                VStack(alignment: .leading, spacing: 4) {
                    Text(model.title).font(.title2.weight(.semibold))
                    Text(model.detail).foregroundStyle(.secondary)
                }
                Spacer()
            }
            if model.busy {
                if let p = model.progress { ProgressView(value: min(p, 1)) { Text("\(Int(p * 100))%").font(.caption.monospacedDigit()) } } else { ProgressView().progressViewStyle(.linear) }
            }
        }
        .card(16)
        .background(LinearGradient(colors: [model.phase.color.opacity(0.22), .clear], startPoint: .topLeading, endPoint: .bottomTrailing),
                    in: RoundedRectangle(cornerRadius: 16))
    }
}

struct Tile: View {
    let label: String, value: String, icon: String
    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: icon).foregroundStyle(Phase.working.color)
            VStack(alignment: .leading) {
                Text(label).font(.caption).foregroundStyle(.secondary)
                Text(value).font(.title3.weight(.semibold).monospacedDigit()).lineLimit(1).minimumScaleFactor(0.7)
            }
        }.card()
    }
}

struct Home: View {
    @EnvironmentObject var model: Model
    @State private var filter = ""
    var body: some View {
        let shown = model.commits.filter { filter.isEmpty || "\($0.title) \($0.author_name)".localizedCaseInsensitiveContains(filter) }
        let groups = Dictionary(grouping: shown, by: \.area).sorted { $0.value.count > $1.value.count }
        HStack(spacing: 12) {
            Tile(label: "INSTALLED", value: model.installed.map(pretty) ?? "—", icon: "checkmark")
            Tile(label: "LATEST NIGHTLY", value: model.latest.map(pretty) ?? "—", icon: "arrow.down.to.line")
            Tile(label: "BEHIND", value: model.pending ? "\(model.commits.count)" : "0", icon: "clock.arrow.circlepath")
        }
        VStack(alignment: .leading, spacing: 8) {
            Text(model.pending ? "Commits since your build" : "What changed in your last update").bold()
            TextField("Filter by text or author…", text: $filter).textFieldStyle(.roundedBorder)
            if shown.isEmpty {
                Text(filter.isEmpty ? "No changes to list yet." : "Nothing matches that filter.").foregroundStyle(.secondary)
            }
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 6) {
                    ForEach(groups, id: \.key) { group in
                        Text("\(group.key.capitalized) · \(group.value.count)").font(.caption).foregroundStyle(.secondary)
                        ForEach(group.value) { c in
                            if let url = URL(string: c.web_url) { Link(c.title, destination: url).foregroundStyle(.primary) }
                        }
                    }
                }.frame(maxWidth: .infinity, alignment: .leading)
            }
        }.card().frame(maxHeight: .infinity)
    }
}

struct Builds: View {
    @EnvironmentObject var model: Model
    var body: some View {
        ScrollView {
            VStack(spacing: 12) {
                VStack {
                    ForEach(model.builds, id: \.self) { build in
                        HStack {
                            VStack(alignment: .leading) {
                                Text(pretty(build))
                                Text(build).font(.caption.monospacedDigit()).foregroundStyle(.secondary)
                            }
                            if build == model.installed { Image(systemName: "checkmark.circle.fill").foregroundStyle(Phase.good.color) }
                            Spacer()
                            Button(build == model.installed ? "Reinstall" : "Install") { Task { await model.choose(build) } }
                                .disabled(model.busy)
                        }
                    }
                }.card()
                VStack(alignment: .leading, spacing: 6) {
                    Text("Installs").bold()
                    ForEach(model.history, id: \.self) { Text($0).font(.caption) }
                }.card()
            }
        }
    }
}

struct Settings: View {
    @EnvironmentObject var model: Model
    @AppStorage("background") private var background = false
    @AppStorage("backgroundHours") private var hours = 6
    @State private var problem = ""

    private func apply() {
        do { try Background.schedule(on: background, hours: hours); problem = "" }
        catch { problem = error.localizedDescription }
    }

    var body: some View {
        Form {
            Toggle("Update VLC automatically", isOn: $model.auto)
            Toggle("Open VLC after updating", isOn: $model.launch)
            Section("Background") {
                Toggle("Check for new nightlies in the background", isOn: $background)
                    .disabled(!Background.installed)
                    .onChange(of: background) { on in
                        if on {
                            UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { granted, _ in
                                if !granted { Task { @MainActor in problem = "Allow notifications for VLC Updater in System Settings." } }
                            }
                        }
                        apply()
                    }
                if background {
                    Picker("How often", selection: $hours) {
                        ForEach(Background.choices, id: \.self) { Text($0 == 1 ? "Every hour" : $0 == 24 ? "Once a day" : "Every \($0) hours").tag($0) }
                    }.onChange(of: hours) { _ in apply() }
                    if let last = UserDefaults.standard.object(forKey: "lastBackground") as? Date {
                        Text("Last check \(last.formatted(date: .abbreviated, time: .shortened))").font(.caption)
                    }
                }
                if !Background.installed { Text("Move VLC Updater to Applications to use this.").font(.caption) }
                if !problem.isEmpty { Text(problem).font(.caption).foregroundStyle(Phase.bad.color) }
            }
            Link("Website", destination: URL(string: "https://vlc.devs.surf/home")!)
            Link("Docs", destination: URL(string: "https://vlc.devs.surf/docs#macos")!)
            Link("GitHub", destination: URL(string: "https://github.com/strikrx/VLC-Updater")!)
        }.formStyle(.grouped).scrollContentBackground(.hidden)
    }
}

struct About: View {
    private let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? ""
    var body: some View {
        VStack(spacing: 10) {
            Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 128, height: 128)
            Text("VLC Updater \(version)").font(.title2.bold())
            Text("The final macOS release. It is not supported: no security updates are planned. A 27.11 may be issued only if a VLC change breaks the app.")
                .multilineTextAlignment(.center).foregroundStyle(.secondary).frame(maxWidth: 420)
            Text("This app has not been tested.").foregroundStyle(Phase.warn.color)
            Link("Website", destination: URL(string: "https://vlc.devs.surf/docs#macos")!)
            Text("Not affiliated with VLC or VideoLAN.").font(.caption).foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

struct ActionBar: View {
    @EnvironmentObject var model: Model
    var body: some View {
        HStack {
            Spacer()
            if model.previous != nil { Button("Undo") { Task { await model.undo() } } }
            if model.pending { Button("Skip this build") { model.skip() } }
            Button("Launch VLC") { model.openVLC() }
            Button(model.pending ? "Update now" : "Check again") {
                Task {
                    if model.pending, let build = model.latest { await model.choose(build) } else { await model.check() }
                }
            }.buttonStyle(.borderedProminent)
        }.disabled(model.busy)
    }
}
