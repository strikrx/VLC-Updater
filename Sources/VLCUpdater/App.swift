import AppKit
import SwiftUI
import UserNotifications

// MARK: - App Entry

struct VLCUpdaterApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @StateObject private var model = Model.shared

    var body: some Scene {
        Window("VLC Updater", id: "main") {
            Shell()
                .environmentObject(model)
                .frame(minWidth: 740, minHeight: 620)
                .preferredColorScheme(.dark)
                .tint(Phase.working.color)
                .task {
                    // Lets a notification button be handled before anything installs.
                    try? await Task.sleep(nanoseconds: 2_000_000_000)
                    while !Task.isCancelled {
                        await model.check()
                        try? await Task.sleep(nanoseconds: 4 * 3600 * 1_000_000_000)
                    }
                }
        }
        .defaultSize(width: 960, height: 780)
        .commands {
            CommandMenu("VLC") {
                Button("Check for Updates") {
                    Task { await model.check() }
                }
                .keyboardShortcut("r")
                .disabled(model.busy)

                if model.pending, let build = model.latest {
                    Button("Update to Latest Nightly") {
                        Task { await model.choose(build) }
                    }
                    .keyboardShortcut("u")
                    .disabled(model.busy)
                }

                Divider()

                Button("Launch VLC") {
                    model.openVLC()
                }
                .keyboardShortcut("l")
                .disabled(model.busy)
            }
        }

        MenuBarExtra("VLC Updater", systemImage: menuBarIcon) {
            MenuItems()
                .environmentObject(model)
        }
    }

    private var menuBarIcon: String {
        if model.pending && !model.busy {
            return "arrow.down.circle.fill"
        }
        return "arrow.triangle.2.circlepath"
    }
}

struct MenuItems: View {
    @EnvironmentObject var model: Model
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        Text(model.title)

        if let build = model.installed {
            Text("Installed: \(pretty(build))")
        }
        if model.pending, let latest = model.latest {
            Text("Available: \(pretty(latest))")
        }

        Divider()

        if model.pending, let latest = model.latest {
            Button("Update Now") {
                Task { await model.choose(latest) }
            }
            .disabled(model.busy)
        }

        Button("Check for Updates") {
            Task { await model.check() }
        }
        .disabled(model.busy)

        Button("Launch VLC") {
            model.openVLC()
        }
        .disabled(model.busy)

        Button("Open VLC Updater") {
            openWindow(id: "main")
            NSApp.activate(ignoringOtherApps: true)
        }

        Divider()

        Button("Quit") {
            NSApp.terminate(nil)
        }
        .disabled(model.busy)
    }
}

// MARK: - Formatting & Utilities

private enum BuildDate {
    private static let lock = NSLock()
    private static let parser: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone(identifier: "UTC")
        formatter.dateFormat = "yyyyMMdd-HHmm"
        return formatter
    }()

    private static let outputStyle: Date.FormatStyle = {
        var style = Date.FormatStyle(date: .abbreviated, time: .shortened)
        style.timeZone = TimeZone(identifier: "UTC")!
        return style
    }()

    static func parse(_ folder: String) -> Date? {
        lock.lock()
        defer { lock.unlock() }
        return parser.date(from: folder)
    }

    static func format(_ folder: String) -> String {
        guard let date = parse(folder) else { return folder }
        return date.formatted(outputStyle)
    }

    static func relative(_ folder: String) -> String? {
        guard let date = parse(folder) else { return nil }
        var style = Date.RelativeFormatStyle()
        style.presentation = .named
        return date.formatted(style)
    }
}

/// "20261225-0431" becomes "25 Dec 2026, 04:31" in the user's own format.
func pretty(_ folder: String) -> String {
    BuildDate.format(folder)
}

private func copyToClipboard(_ value: String) {
    let pasteboard = NSPasteboard.general
    pasteboard.clearContents()
    pasteboard.setString(value, forType: .string)
}

// MARK: - Design System

private enum Theme {
    static let canvas = Color(red: 0.047, green: 0.051, blue: 0.063)
    static let surface = Color.white.opacity(0.045)
    static let surfaceHover = Color.white.opacity(0.075)
    static let surfaceElevated = Color(red: 0.075, green: 0.080, blue: 0.098)
    static let borderTop = Color.white.opacity(0.13)
    static let borderBottom = Color.white.opacity(0.04)
    static let divider = Color.white.opacity(0.07)
}

private struct CardModifier: ViewModifier {
    var radius: CGFloat
    var padding: CGFloat
    var tint: Color?

    func body(content: Content) -> some View {
        content
            .padding(padding)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background {
                ZStack {
                    RoundedRectangle(cornerRadius: radius, style: .continuous)
                        .fill(Theme.surface)

                    if let tint {
                        RoundedRectangle(cornerRadius: radius, style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [tint.opacity(0.20), tint.opacity(0.04), .clear],
                                    startPoint: .topLeading,
                                    endPoint: .bottomTrailing
                                )
                            )
                    }
                }
            }
            .overlay {
                RoundedRectangle(cornerRadius: radius, style: .continuous)
                    .strokeBorder(
                        LinearGradient(
                            colors: [tint?.opacity(0.32) ?? Theme.borderTop, Theme.borderBottom],
                            startPoint: .topLeading,
                            endPoint: .bottomTrailing
                        ),
                        lineWidth: 1
                    )
            }
    }
}

extension View {
    func card(_ radius: CGFloat = 14) -> some View {
        modifier(CardModifier(radius: radius, padding: 16, tint: nil))
    }

    func tintedCard(_ color: Color, radius: CGFloat = 16, padding: CGFloat = 18) -> some View {
        modifier(CardModifier(radius: radius, padding: padding, tint: color))
    }
}

private struct AmbientBackground: View {
    let accent: Color

    var body: some View {
        ZStack {
            Theme.canvas
            RadialGradient(
                colors: [accent.opacity(0.16), accent.opacity(0.03), .clear],
                center: .topLeading,
                startRadius: 10,
                endRadius: 560
            )
            RadialGradient(
                colors: [Color.white.opacity(0.03), .clear],
                center: .bottomTrailing,
                startRadius: 40,
                endRadius: 420
            )
        }
        .ignoresSafeArea()
        .animation(.easeInOut(duration: 0.45), value: accent)
    }
}

private struct PillBadge: View {
    let text: String
    var color: Color = .secondary
    var filled: Bool = false

    var body: some View {
        Text(text)
            .font(.caption2.weight(.semibold))
            .monospacedDigit()
            .foregroundStyle(filled ? color : color.opacity(0.95))
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(
                Capsule(style: .continuous)
                    .fill(color.opacity(filled ? 0.18 : 0.12))
            )
            .overlay(
                Capsule(style: .continuous)
                    .strokeBorder(color.opacity(0.24), lineWidth: 0.75)
            )
    }
}

private struct EmptyStateView: View {
    let icon: String
    let title: String
    let message: String
    var actionTitle: String? = nil
    var action: (() -> Void)? = nil

    var body: some View {
        VStack(spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 26, weight: .light))
                .foregroundStyle(.secondary)
                .frame(width: 48, height: 48)
                .background(Color.white.opacity(0.05), in: Circle())

            Text(title)
                .font(.headline)

            Text(message)
                .font(.subheadline)
                .foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
                .frame(maxWidth: 320)

            if let actionTitle, let action {
                Button(actionTitle, action: action)
                    .controlSize(.small)
                    .padding(.top, 4)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .padding(.vertical, 24)
    }
}

private struct SleekProgressBar: View {
    let progress: Double?
    let color: Color
    @State private var shimmerOffset: CGFloat = -0.45

    var body: some View {
        VStack(spacing: 6) {
            GeometryReader { proxy in
                let width = proxy.size.width
                ZStack(alignment: .leading) {
                    Capsule(style: .continuous)
                        .fill(Color.white.opacity(0.09))

                    if let progress {
                        let clamped = min(max(progress, 0), 1)
                        Capsule(style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [color.opacity(0.75), color],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: max(width * clamped, 8))
                            .animation(.easeOut(duration: 0.25), value: clamped)
                    } else {
                        Capsule(style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [.clear, color.opacity(0.85), .clear],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: width * 0.38)
                            .offset(x: shimmerOffset * width)
                            .onAppear {
                                shimmerOffset = -0.45
                                withAnimation(.linear(duration: 1.25).repeatForever(autoreverses: false)) {
                                    shimmerOffset = 1.05
                                }
                            }
                    }
                }
                .clipShape(Capsule(style: .continuous))
            }
            .frame(height: 6)

            if let progress {
                let percent = Int(min(max(progress, 0), 1) * 100)
                HStack {
                    Text("Downloading & installing…")
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                    Spacer()
                    Text("\(percent)%")
                        .font(.caption2.weight(.semibold).monospacedDigit())
                        .foregroundStyle(color)
                }
            } else {
                HStack {
                    Text("Working…")
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                    Spacer()
                }
            }
        }
    }
}

// MARK: - Navigation Shell

private enum NavPage: String, CaseIterable, Identifiable {
    case home = "Home"
    case builds = "Builds"
    case settings = "Settings"
    case about = "About"

    var id: String { rawValue }

    var icon: String {
        switch self {
        case .home: return "house"
        case .builds: return "square.stack.3d.up"
        case .settings: return "gearshape"
        case .about: return "info.circle"
        }
    }

    var shortcut: KeyEquivalent {
        switch self {
        case .home: return "1"
        case .builds: return "2"
        case .settings: return "3"
        case .about: return "4"
        }
    }
}

struct Shell: View {
    @EnvironmentObject var model: Model
    @State private var page: NavPage? = .home

    var body: some View {
        NavigationSplitView {
            VStack(spacing: 0) {
                VStack(spacing: 8) {
                    Image(nsImage: NSApp.applicationIconImage)
                        .resizable()
                        .aspectRatio(contentMode: .fit)
                        .frame(width: 68, height: 68)
                        .shadow(color: model.phase.color.opacity(0.28), radius: 14, y: 6)

                    Text("VLC Updater")
                        .font(.headline)

                    if let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String, !version.isEmpty {
                        PillBadge(text: "v\(version)", color: .secondary)
                    }
                }
                .padding(.top, 18)
                .padding(.bottom, 16)

                List(NavPage.allCases, selection: $page) { item in
                    HStack(spacing: 8) {
                        Label(item.rawValue, systemImage: item.icon)
                        Spacer()
                        badge(for: item)
                    }
                    .tag(item)
                }
                .listStyle(.sidebar)
                .scrollContentBackground(.hidden)

                Divider()
                    .overlay(Theme.divider)

                SidebarFooter()
            }
            .navigationSplitViewColumnWidth(min: 195, ideal: 215, max: 250)
        } detail: {
            VStack(spacing: 0) {
                VStack(spacing: 14) {
                    if let url = model.newApp {
                        UpdateBanner(url: url)
                    }

                    StatusCard()

                    Group {
                        switch page ?? .home {
                        case .home:
                            Home()
                        case .builds:
                            Builds()
                        case .settings:
                            Settings()
                        case .about:
                            About()
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                }
                .padding(.horizontal, 22)
                .padding(.top, 18)
                .padding(.bottom, 14)

                ActionBar()
            }
            .background(AmbientBackground(accent: model.phase.color))
            .background {
                // Hidden buttons providing ⌘1–⌘4 tab navigation shortcuts.
                ForEach(NavPage.allCases) { item in
                    Button("") { page = item }
                        .keyboardShortcut(item.shortcut, modifiers: .command)
                        .hidden()
                }
            }
            .animation(.easeInOut(duration: 0.18), value: page)
        }
    }

    @ViewBuilder
    private func badge(for item: NavPage) -> some View {
        switch item {
        case .home where model.pending && !model.commits.isEmpty:
            PillBadge(text: "\(model.commits.count)", color: Phase.warn.color, filled: true)
        case .builds where !model.builds.isEmpty:
            Text("\(model.builds.count)")
                .font(.caption2.monospacedDigit())
                .foregroundStyle(.secondary)
        default:
            EmptyView()
        }
    }
}

private struct SidebarFooter: View {
    @EnvironmentObject var model: Model

    var body: some View {
        HStack(spacing: 8) {
            Circle()
                .fill(model.phase.color)
                .frame(width: 7, height: 7)
                .shadow(color: model.phase.color.opacity(0.6), radius: 4)

            Text(model.busy ? "Working…" : (model.pending ? "Update available" : "Ready"))
                .font(.caption)
                .foregroundStyle(.secondary)
                .lineLimit(1)

            Spacer()
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
    }
}

private struct UpdateBanner: View {
    let url: URL

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: "sparkles")
                .font(.subheadline.weight(.semibold))
                .foregroundStyle(Phase.working.color)
                .frame(width: 30, height: 30)
                .background(Phase.working.color.opacity(0.16), in: Circle())

            VStack(alignment: .leading, spacing: 1) {
                Text("A newer VLC Updater is ready")
                    .font(.subheadline.weight(.semibold))
                Text("Download the latest app release to stay up to date.")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }

            Spacer()

            Link(destination: url) {
                Label("Download", systemImage: "arrow.down.circle.fill")
                    .font(.subheadline.weight(.medium))
            }
            .buttonStyle(.borderedProminent)
            .controlSize(.small)
        }
        .tintedCard(Phase.working.color, radius: 13, padding: 12)
    }
}

// MARK: - Status Hero

struct StatusCard: View {
    @EnvironmentObject var model: Model
    @State private var pulse = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 16) {
                ZStack {
                    Circle()
                        .fill(model.phase.color.opacity(0.12))
                        .frame(width: 66, height: 66)
                        .scaleEffect(model.busy && pulse ? 1.1 : 1.0)
                        .opacity(model.busy && pulse ? 0.55 : 0.9)

                    Circle()
                        .fill(model.phase.color.opacity(0.22))
                        .frame(width: 50, height: 50)
                        .overlay(
                            Circle()
                                .strokeBorder(model.phase.color.opacity(0.35), lineWidth: 1)
                        )

                    Image(systemName: model.phase.icon)
                        .font(.system(size: 21, weight: .semibold))
                        .foregroundStyle(model.phase.color)
                }
                .onChange(of: model.busy) { busy in
                    if busy {
                        withAnimation(.easeInOut(duration: 1.0).repeatForever(autoreverses: true)) {
                            pulse = true
                        }
                    } else {
                        withAnimation(.easeOut(duration: 0.2)) {
                            pulse = false
                        }
                    }
                }
                .onAppear {
                    if model.busy {
                        withAnimation(.easeInOut(duration: 1.0).repeatForever(autoreverses: true)) {
                            pulse = true
                        }
                    }
                }

                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 8) {
                        Text(model.title)
                            .font(.title3.weight(.semibold))
                            .lineLimit(1)

                        if model.pending && !model.busy {
                            PillBadge(text: "UPDATE READY", color: Phase.warn.color, filled: true)
                        } else if model.busy {
                            PillBadge(text: "IN PROGRESS", color: model.phase.color, filled: true)
                        }
                    }

                    Text(model.detail)
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                        .lineLimit(2)
                        .fixedSize(horizontal: false, vertical: true)
                }

                Spacer(minLength: 8)
            }

            if model.busy {
                SleekProgressBar(progress: model.progress, color: model.phase.color)
            }
        }
        .tintedCard(model.phase.color, radius: 16, padding: 16)
    }
}

// MARK: - Home

struct Home: View {
    @EnvironmentObject var model: Model
    @State private var filter = ""
    @State private var selectedArea: String?

    private var areaCounts: [(area: String, count: Int)] {
        Dictionary(grouping: model.commits, by: \.area)
            .map { (area: $0.key, count: $0.value.count) }
            .sorted {
                if $0.count != $1.count { return $0.count > $1.count }
                return $0.area.localizedCaseInsensitiveCompare($1.area) == .orderedAscending
            }
    }

    private var filteredCommits: [String: [Int]] {
        // Group indices for lightweight matching while keeping commit access safe and exact.
        var map: [String: [Int]] = [:]
        let trimmed = filter.trimmingCharacters(in: .whitespacesAndNewlines)
        for index in model.commits.indices {
            let c = model.commits[index]
            if let selectedArea, c.area != selectedArea { continue }
            if !trimmed.isEmpty {
                let haystack = "\(c.title) \(c.author_name) \(c.area)"
                if !haystack.localizedCaseInsensitiveContains(trimmed) { continue }
            }
            map[c.area, default: []].append(index)
        }
        return map
    }

    var body: some View {
        let grouped = filteredCommits
        let sortedGroups = grouped.sorted {
            if $0.value.count != $1.value.count { return $0.value.count > $1.value.count }
            return $0.key.localizedCaseInsensitiveCompare($1.key) == .orderedAscending
        }
        let totalShown = grouped.values.reduce(0) { $0 + $1.count }

        VStack(spacing: 14) {
            HStack(spacing: 12) {
                StatTile(
                    label: "INSTALLED",
                    value: model.installed.map(pretty) ?? "—",
                    sublabel: model.installed.flatMap(BuildDate.relative) ?? "Not detected",
                    icon: "checkmark.seal.fill",
                    accent: Phase.good.color
                )
                StatTile(
                    label: "LATEST NIGHTLY",
                    value: model.latest.map(pretty) ?? "—",
                    sublabel: model.latest.flatMap(BuildDate.relative) ?? "Check for updates",
                    icon: "arrow.down.to.line.circle.fill",
                    accent: Phase.working.color
                )
                StatTile(
                    label: "BEHIND",
                    value: model.pending ? "\(model.commits.count)" : "0",
                    sublabel: model.pending
                        ? (model.commits.count == 1 ? "1 commit behind" : "\(model.commits.count) commits behind")
                        : "Up to date",
                    icon: model.pending ? "clock.badge.exclamationmark" : "sparkles",
                    accent: model.pending ? Phase.warn.color : Phase.good.color
                )
            }

            VStack(alignment: .leading, spacing: 12) {
                HStack(spacing: 8) {
                    Text(model.pending ? "Commits since your build" : "What changed in your last update")
                        .font(.headline)

                    if !model.commits.isEmpty {
                        PillBadge(
                            text: totalShown == model.commits.count
                                ? "\(model.commits.count)"
                                : "\(totalShown) of \(model.commits.count)",
                            color: Phase.working.color
                        )
                    }

                    Spacer()

                    if !filter.isEmpty || selectedArea != nil {
                        Button("Reset") {
                            withAnimation(.easeOut(duration: 0.15)) {
                                filter = ""
                                selectedArea = nil
                            }
                        }
                        .buttonStyle(.plain)
                        .font(.caption.weight(.medium))
                        .foregroundStyle(Phase.working.color)
                    }
                }

                // Search bar
                HStack(spacing: 8) {
                    Image(systemName: "magnifyingglass")
                        .foregroundStyle(.secondary)
                        .font(.caption)

                    TextField("Filter by title, author, or area…", text: $filter)
                        .textFieldStyle(.plain)
                        .font(.subheadline)

                    if !filter.isEmpty {
                        Button {
                            filter = ""
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .foregroundStyle(.secondary)
                        }
                        .buttonStyle(.plain)
                        .accessibilityLabel("Clear filter")
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                .overlay(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .strokeBorder(Theme.borderTop.opacity(0.6), lineWidth: 0.75)
                )

                // Area filter chips
                if areaCounts.count > 1 {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 6) {
                            AreaChip(
                                title: "All",
                                count: model.commits.count,
                                selected: selectedArea == nil
                            ) {
                                withAnimation(.easeOut(duration: 0.15)) { selectedArea = nil }
                            }

                            ForEach(areaCounts, id: \.area) { entry in
                                AreaChip(
                                    title: entry.area.capitalized,
                                    count: entry.count,
                                    selected: selectedArea == entry.area
                                ) {
                                    withAnimation(.easeOut(duration: 0.15)) {
                                        selectedArea = selectedArea == entry.area ? nil : entry.area
                                    }
                                }
                            }
                        }
                        .padding(.vertical, 1)
                    }
                }

                Divider()
                    .overlay(Theme.divider)

                if sortedGroups.isEmpty {
                    EmptyStateView(
                        icon: filter.isEmpty && selectedArea == nil ? "tray" : "magnifyingglass",
                        title: filter.isEmpty && selectedArea == nil ? "No changes yet" : "No matching commits",
                        message: filter.isEmpty && selectedArea == nil
                            ? "Once an update is found or installed, commit details will appear here."
                            : "Try adjusting your search query or clearing the area filter.",
                        actionTitle: (!filter.isEmpty || selectedArea != nil) ? "Clear Filters" : nil
                    ) {
                        filter = ""
                        selectedArea = nil
                    }
                } else {
                    ScrollView {
                        LazyVStack(alignment: .leading, spacing: 14) {
                            ForEach(sortedGroups, id: \.key) { group in
                                VStack(alignment: .leading, spacing: 4) {
                                    HStack(spacing: 6) {
                                        Text(group.key.uppercased())
                                            .font(.caption2.weight(.bold))
                                            .tracking(0.8)
                                            .foregroundStyle(.secondary)

                                        Text("· \(group.value.count)")
                                            .font(.caption2.weight(.semibold).monospacedDigit())
                                            .foregroundStyle(.tertiary)
                                    }
                                    .padding(.horizontal, 8)
                                    .padding(.bottom, 2)

                                    ForEach(group.value, id: \.self) { index in
                                        let commit = model.commits[index]
                                        CommitRow(
                                            title: commit.title,
                                            author: commit.author_name,
                                            urlString: commit.web_url
                                        )
                                    }
                                }
                            }
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.trailing, 4)
                    }
                }
            }
            .card(16)
            .frame(maxHeight: .infinity)
        }
    }
}

private struct StatTile: View {
    let label: String
    let value: String
    let sublabel: String
    let icon: String
    let accent: Color

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Image(systemName: icon)
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(accent)
                    .frame(width: 24, height: 24)
                    .background(accent.opacity(0.15), in: RoundedRectangle(cornerRadius: 7, style: .continuous))

                Text(label)
                    .font(.caption2.weight(.bold))
                    .tracking(0.7)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)

                Spacer(minLength: 0)
            }

            VStack(alignment: .leading, spacing: 2) {
                Text(value)
                    .font(.title3.weight(.semibold).monospacedDigit())
                    .lineLimit(1)
                    .minimumScaleFactor(0.68)

                Text(sublabel)
                    .font(.caption2)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
        }
        .modifier(CardModifier(radius: 14, padding: 14, tint: nil))
    }
}

private struct AreaChip: View {
    let title: String
    let count: Int
    let selected: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 5) {
                Text(title)
                    .font(.caption.weight(selected ? .semibold : .medium))
                Text("\(count)")
                    .font(.caption2.monospacedDigit())
                    .opacity(0.75)
            }
            .foregroundStyle(selected ? Color.white : Color.secondary)
            .padding(.horizontal, 10)
            .padding(.vertical, 4)
            .background(
                Capsule(style: .continuous)
                    .fill(selected ? Phase.working.color.opacity(0.32) : Color.white.opacity(0.05))
            )
            .overlay(
                Capsule(style: .continuous)
                    .strokeBorder(selected ? Phase.working.color.opacity(0.65) : Theme.borderTop.opacity(0.5), lineWidth: 0.75)
            )
        }
        .buttonStyle(.plain)
    }
}

private struct CommitRow: View {
    let title: String
    let author: String
    let urlString: String
    @State private var hovered = false

    private var url: URL? { URL(string: urlString) }

    var body: some View {
        Group {
            if let url {
                Link(destination: url) {
                    rowContent(hasLink: true)
                }
                .buttonStyle(.plain)
            } else {
                rowContent(hasLink: false)
            }
        }
        .onHover { hovered = $0 }
        .contextMenu {
            if let url {
                Button("Open in Browser") { NSWorkspace.shared.open(url) }
                Button("Copy Commit Link") { copyToClipboard(url.absoluteString) }
            }
            Button("Copy Commit Title") { copyToClipboard(title) }
            if !author.isEmpty {
                Button("Copy Author") { copyToClipboard(author) }
            }
        }
    }

    private func rowContent(hasLink: Bool) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 10) {
            Circle()
                .fill(hovered && hasLink ? Phase.working.color : Color.white.opacity(0.24))
                .frame(width: 5, height: 5)
                .alignmentGuide(.firstTextBaseline) { $0[VerticalAlignment.center] + 1 }

            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.subheadline)
                    .foregroundStyle(hovered && hasLink ? Phase.working.color : .primary)
                    .multilineTextAlignment(.leading)

                if !author.isEmpty {
                    Text(author)
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                }
            }

            Spacer(minLength: 8)

            if hasLink {
                Image(systemName: "arrow.up.right")
                    .font(.caption2.weight(.semibold))
                    .foregroundStyle(hovered ? Phase.working.color : .secondary.opacity(0.4))
                    .opacity(hovered ? 1 : 0.45)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 7)
        .background(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(hovered ? Theme.surfaceHover : .clear)
        )
        .contentShape(Rectangle())
    }
}

// MARK: - Builds

struct Builds: View {
    @EnvironmentObject var model: Model
    @State private var search = ""

    private var filteredBuilds: [String] {
        let trimmed = search.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return model.builds }
        return model.builds.filter {
            $0.localizedCaseInsensitiveContains(trimmed)
                || pretty($0).localizedCaseInsensitiveContains(trimmed)
        }
    }

    var body: some View {
        ScrollView {
            VStack(spacing: 14) {
                VStack(alignment: .leading, spacing: 12) {
                    HStack(spacing: 8) {
                        Text("Available Nightly Builds")
                            .font(.headline)

                        if !model.builds.isEmpty {
                            PillBadge(text: "\(model.builds.count)", color: Phase.working.color)
                        }

                        Spacer()

                        if !model.builds.isEmpty {
                            HStack(spacing: 6) {
                                Image(systemName: "magnifyingglass")
                                    .font(.caption2)
                                    .foregroundStyle(.secondary)
                                TextField("Search builds…", text: $search)
                                    .textFieldStyle(.plain)
                                    .font(.caption)
                                    .frame(width: 140)
                                if !search.isEmpty {
                                    Button { search = "" } label: {
                                        Image(systemName: "xmark.circle.fill")
                                            .font(.caption2)
                                            .foregroundStyle(.secondary)
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                            .padding(.horizontal, 8)
                            .padding(.vertical, 5)
                            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                        }
                    }

                    if filteredBuilds.isEmpty {
                        EmptyStateView(
                            icon: model.builds.isEmpty ? "square.stack.3d.up" : "magnifyingglass",
                            title: model.builds.isEmpty ? "No builds loaded" : "No matching builds",
                            message: model.builds.isEmpty
                                ? "Check for updates to load the latest VLC nightly builds."
                                : "Try a different date or build identifier.",
                            actionTitle: !search.isEmpty ? "Clear Search" : nil
                        ) {
                            search = ""
                        }
                    } else {
                        VStack(spacing: 0) {
                            ForEach(Array(filteredBuilds.enumerated()), id: \.element) { idx, build in
                                BuildRow(
                                    build: build,
                                    isInstalled: build == model.installed,
                                    isLatest: build == model.latest,
                                    disabled: model.busy
                                ) {
                                    Task { await model.choose(build) }
                                }

                                if idx < filteredBuilds.count - 1 {
                                    Divider()
                                        .overlay(Theme.divider)
                                        .padding(.horizontal, 8)
                                }
                            }
                        }
                    }
                }
                .card(16)

                VStack(alignment: .leading, spacing: 12) {
                    HStack(spacing: 8) {
                        Text("Install History")
                            .font(.headline)

                        if !model.history.isEmpty {
                            PillBadge(text: "\(model.history.count)", color: .secondary)
                        }

                        Spacer()
                    }

                    if model.history.isEmpty {
                        Text("Your past installs and rollbacks will be recorded here.")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                            .padding(.vertical, 6)
                    } else {
                        VStack(alignment: .leading, spacing: 0) {
                            ForEach(Array(model.history.enumerated()), id: \.offset) { idx, entry in
                                HistoryRow(
                                    entry: entry,
                                    isFirst: idx == 0,
                                    isLast: idx == model.history.count - 1
                                )
                            }
                        }
                    }
                }
                .card(16)
            }
            .padding(.trailing, 2)
        }
    }
}

private struct BuildRow: View {
    let build: String
    let isInstalled: Bool
    let isLatest: Bool
    let disabled: Bool
    let action: () -> Void
    @State private var hovered = false

    var body: some View {
        HStack(spacing: 12) {
            ZStack {
                Circle()
                    .fill((isInstalled ? Phase.good.color : Color.white.opacity(0.08)).opacity(isInstalled ? 0.18 : 1))
                    .frame(width: 34, height: 34)
                Image(systemName: isInstalled ? "checkmark.circle.fill" : (isLatest ? "sparkles" : "shippingbox"))
                    .font(.subheadline.weight(.medium))
                    .foregroundStyle(isInstalled ? Phase.good.color : (isLatest ? Phase.working.color : .secondary))
            }

            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 7) {
                    Text(pretty(build))
                        .font(.subheadline.weight(.semibold))

                    if isInstalled {
                        PillBadge(text: "INSTALLED", color: Phase.good.color, filled: true)
                    }
                    if isLatest {
                        PillBadge(text: "LATEST", color: Phase.working.color, filled: true)
                    }
                }

                HStack(spacing: 6) {
                    Text(build)
                        .font(.caption.monospacedDigit())
                        .foregroundStyle(.secondary)
                        .textSelection(.enabled)

                    if let rel = BuildDate.relative(build) {
                        Text("· \(rel)")
                            .font(.caption2)
                            .foregroundStyle(.tertiary)
                    }
                }
            }

            Spacer()

            Group {
                if isLatest && !isInstalled {
                    Button("Install", action: action)
                        .buttonStyle(.borderedProminent)
                } else {
                    Button(isInstalled ? "Reinstall" : "Install", action: action)
                        .buttonStyle(.bordered)
                }
            }
            .controlSize(.small)
            .disabled(disabled)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 9)
        .background(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(hovered ? Theme.surfaceHover : .clear)
        )
        .onHover { hovered = $0 }
        .contextMenu {
            Button("Copy Build ID") { copyToClipboard(build) }
            Button("Copy Formatted Date") { copyToClipboard(pretty(build)) }
        }
    }
}

private struct HistoryRow: View {
    let entry: String
    let isFirst: Bool
    let isLast: Bool

    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            VStack(spacing: 0) {
                Rectangle()
                    .fill(isFirst ? Color.clear : Theme.borderTop)
                    .frame(width: 1, height: 6)

                Circle()
                    .fill(isFirst ? Phase.working.color : Color.white.opacity(0.28))
                    .frame(width: 7, height: 7)

                Rectangle()
                    .fill(isLast ? Color.clear : Theme.borderTop)
                    .frame(width: 1, height: 14)
            }
            .frame(width: 10)

            Text(entry)
                .font(.caption.monospacedDigit())
                .foregroundStyle(isFirst ? .primary : .secondary)
                .textSelection(.enabled)
                .padding(.top, 1)

            Spacer()
        }
    }
}

// MARK: - Settings

struct Settings: View {
    @EnvironmentObject var model: Model
    @AppStorage("background") private var background = false
    @AppStorage("backgroundHours") private var hours = 6
    @State private var problem = ""
    @State private var notificationsDenied = false

    private func apply() {
        do {
            try Background.schedule(on: background, hours: hours)
            problem = ""
        } catch {
            problem = error.localizedDescription
        }
    }

    private func refreshNotificationStatus() {
        UNUserNotificationCenter.current().getNotificationSettings { settings in
            let denied = settings.authorizationStatus == .denied
            Task { @MainActor in
                notificationsDenied = denied
                if denied && background && problem.isEmpty {
                    problem = "Allow notifications for VLC Updater in System Settings."
                }
            }
        }
    }

    var body: some View {
        ScrollView {
            VStack(spacing: 14) {
                // Updates card
                VStack(alignment: .leading, spacing: 12) {
                    Text("Updates")
                        .font(.headline)

                    SettingToggleRow(
                        title: "Update VLC automatically",
                        subtitle: "Download and install new nightly builds without waiting for confirmation.",
                        isOn: $model.auto
                    )

                    Divider().overlay(Theme.divider)

                    SettingToggleRow(
                        title: "Open VLC after updating",
                        subtitle: "Automatically relaunch VLC once an update finishes installing.",
                        isOn: $model.launch
                    )
                }
                .card(16)

                // Background card
                VStack(alignment: .leading, spacing: 12) {
                    HStack {
                        Text("Background Checks")
                            .font(.headline)

                        Spacer()

                        if !Background.installed {
                            PillBadge(text: "REQUIRES APPLICATIONS", color: Phase.warn.color)
                        } else if background {
                            PillBadge(text: "ACTIVE", color: Phase.good.color, filled: true)
                        } else {
                            PillBadge(text: "OFF", color: .secondary)
                        }
                    }

                    SettingToggleRow(
                        title: "Check for new nightlies in the background",
                        subtitle: "Uses a scheduled background job even when the main window is closed.",
                        isOn: $background
                    )
                    .disabled(!Background.installed)
                    .opacity(Background.installed ? 1 : 0.55)
                    .onChange(of: background) { on in
                        if on {
                            UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { granted, _ in
                                Task { @MainActor in
                                    notificationsDenied = !granted
                                    if !granted {
                                        problem = "Allow notifications for VLC Updater in System Settings."
                                    }
                                }
                            }
                        } else {
                            notificationsDenied = false
                        }
                        apply()
                    }

                    if background && Background.installed {
                        Divider().overlay(Theme.divider)

                        HStack {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("Check interval")
                                    .font(.subheadline.weight(.medium))
                                if let last = UserDefaults.standard.object(forKey: "lastBackground") as? Date {
                                    Text("Last check \(last.formatted(date: .abbreviated, time: .shortened))")
                                        .font(.caption)
                                        .foregroundStyle(.secondary)
                                }
                            }

                            Spacer()

                            Picker("", selection: $hours) {
                                ForEach(Background.choices, id: \.self) { choice in
                                    Text(choice == 1 ? "Every hour" : choice == 24 ? "Once a day" : "Every \(choice) hours")
                                        .tag(choice)
                                }
                            }
                            .labelsHidden()
                            .frame(width: 150)
                            .onChange(of: hours) { _ in apply() }
                        }
                    }

                    if !Background.installed {
                        HStack(spacing: 8) {
                            Image(systemName: "folder.badge.questionmark")
                                .foregroundStyle(Phase.warn.color)
                            Text("Move VLC Updater to your Applications folder to enable background checks.")
                                .font(.caption)
                                .foregroundStyle(.secondary)
                        }
                        .padding(10)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Phase.warn.color.opacity(0.08), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                    }

                    if !problem.isEmpty {
                        HStack(spacing: 10) {
                            Image(systemName: "exclamationmark.triangle.fill")
                                .foregroundStyle(Phase.bad.color)
                            Text(problem)
                                .font(.caption)
                                .foregroundStyle(Phase.bad.color)
                            Spacer()
                            if notificationsDenied,
                               let url = URL(string: "x-apple.systempreferences:com.apple.Notifications-Settings.extension") {
                                Button("Open Settings") {
                                    NSWorkspace.shared.open(url)
                                }
                                .controlSize(.mini)
                            }
                        }
                        .padding(10)
                        .background(Phase.bad.color.opacity(0.10), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                    }
                }
                .card(16)

                // Resources card
                VStack(alignment: .leading, spacing: 8) {
                    Text("Resources")
                        .font(.headline)
                        .padding(.bottom, 2)

                    ResourceLinkRow(
                        title: "Website",
                        subtitle: "vlc.devs.surf/home",
                        icon: "globe",
                        url: URL(string: "https://vlc.devs.surf/home")!
                    )
                    Divider().overlay(Theme.divider)
                    ResourceLinkRow(
                        title: "Documentation",
                        subtitle: "macOS setup & troubleshooting",
                        icon: "book.closed",
                        url: URL(string: "https://vlc.devs.surf/docs#macos")!
                    )
                    Divider().overlay(Theme.divider)
                    ResourceLinkRow(
                        title: "GitHub Repository",
                        subtitle: "Source code & releases",
                        icon: "chevron.left.forwardslash.chevron.right",
                        url: URL(string: "https://github.com/strikrx/VLC-Updater")!
                    )
                }
                .card(16)
            }
            .padding(.trailing, 2)
        }
        .onAppear {
            refreshNotificationStatus()
        }
    }
}

private struct SettingToggleRow: View {
    let title: String
    let subtitle: String
    @Binding var isOn: Bool

    var body: some View {
        Toggle(isOn: $isOn) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.subheadline.weight(.medium))
                Text(subtitle)
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
        }
        .toggleStyle(.switch)
    }
}

private struct ResourceLinkRow: View {
    let title: String
    let subtitle: String
    let icon: String
    let url: URL
    @State private var hovered = false

    var body: some View {
        Link(destination: url) {
            HStack(spacing: 12) {
                Image(systemName: icon)
                    .font(.subheadline)
                    .foregroundStyle(Phase.working.color)
                    .frame(width: 28, height: 28)
                    .background(Phase.working.color.opacity(0.12), in: RoundedRectangle(cornerRadius: 7, style: .continuous))

                VStack(alignment: .leading, spacing: 1) {
                    Text(title)
                        .font(.subheadline.weight(.medium))
                        .foregroundStyle(.primary)
                    Text(subtitle)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }

                Spacer()

                Image(systemName: "arrow.up.right")
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(hovered ? Phase.working.color : .secondary)
            }
            .padding(.vertical, 5)
            .padding(.horizontal, 6)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(hovered ? Theme.surfaceHover : .clear)
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
    }
}

// MARK: - About

struct About: View {
    private let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? ""
    private let build = Bundle.main.infoDictionary?["CFBundleVersion"] as? String ?? ""

    var body: some View {
        ScrollView {
            VStack(spacing: 18) {
                VStack(spacing: 10) {
                    Image(nsImage: NSApp.applicationIconImage)
                        .resizable()
                        .aspectRatio(contentMode: .fit)
                        .frame(width: 112, height: 112)
                        .shadow(color: Phase.working.color.opacity(0.28), radius: 22, y: 10)

                    Text("VLC Updater")
                        .font(.title.bold())

                    if !version.isEmpty {
                        PillBadge(
                            text: build.isEmpty || build == version ? "Version \(version)" : "Version \(version) (\(build))",
                            color: .secondary
                        )
                    }
                }
                .padding(.top, 12)

                VStack(alignment: .leading, spacing: 10) {
                    HStack(alignment: .top, spacing: 10) {
                        Image(systemName: "info.circle.fill")
                            .foregroundStyle(.secondary)
                            .padding(.top, 1)
                        Text("The final macOS release. It is not supported: no security updates are planned. A 27.11 may be issued only if a VLC change breaks the app.")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }

                    Divider().overlay(Theme.divider)

                    HStack(spacing: 10) {
                        Image(systemName: "exclamationmark.triangle.fill")
                            .foregroundStyle(Phase.warn.color)
                        Text("This app has not been tested.")
                            .font(.subheadline.weight(.medium))
                            .foregroundStyle(Phase.warn.color)
                    }
                }
                .card(16)
                .frame(maxWidth: 480)

                HStack(spacing: 10) {
                    Link(destination: URL(string: "https://vlc.devs.surf/docs#macos")!) {
                        Label("Website & Docs", systemImage: "globe")
                    }
                    .buttonStyle(.borderedProminent)

                    Link(destination: URL(string: "https://github.com/strikrx/VLC-Updater")!) {
                        Label("GitHub", systemImage: "chevron.left.forwardslash.chevron.right")
                    }
                    .buttonStyle(.bordered)
                }

                Text("Not affiliated with VLC or VideoLAN.")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .padding(.top, 2)
            }
            .frame(maxWidth: .infinity)
            .padding(.bottom, 16)
        }
    }
}

// MARK: - Action Bar

struct ActionBar: View {
    @EnvironmentObject var model: Model
    @State private var confirmUndo = false
    @State private var confirmSkip = false

    var body: some View {
        VStack(spacing: 0) {
            Divider()
                .overlay(Theme.divider)

            HStack(spacing: 10) {
                if let installed = model.installed {
                    Text("Installed \(pretty(installed))")
                        .font(.caption.monospacedDigit())
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }

                Spacer()

                if model.previous != nil {
                    Button {
                        confirmUndo = true
                    } label: {
                        Label("Undo", systemImage: "arrow.uturn.backward")
                    }
                    .help("Revert VLC to the previously installed build")
                    .confirmationDialog(
                        "Revert to previous VLC build?",
                        isPresented: $confirmUndo,
                        titleVisibility: .visible
                    ) {
                        Button("Revert Build", role: .destructive) {
                            Task { await model.undo() }
                        }
                        Button("Cancel", role: .cancel) {}
                    } message: {
                        Text("This will replace the current VLC app with the previous version.")
                    }
                }

                if model.pending {
                    Button {
                        confirmSkip = true
                    } label: {
                        Label("Skip", systemImage: "forward.end")
                    }
                    .help("Ignore this nightly build until a newer one is released")
                    .confirmationDialog(
                        "Skip this nightly build?",
                        isPresented: $confirmSkip,
                        titleVisibility: .visible
                    ) {
                        Button("Skip Build") {
                            model.skip()
                        }
                        Button("Cancel", role: .cancel) {}
                    } message: {
                        Text("You won’t be notified about this build again, though you can still install it manually from Builds.")
                    }
                }

                Button {
                    model.openVLC()
                } label: {
                    Label("Launch VLC", systemImage: "play.fill")
                }
                .help("Open VLC (⌘L)")

                Button {
                    Task {
                        if model.pending, let build = model.latest {
                            await model.choose(build)
                        } else {
                            await model.check()
                        }
                    }
                } label: {
                    Label(
                        model.pending ? "Update Now" : "Check Again",
                        systemImage: model.pending ? "arrow.down.circle.fill" : "arrow.clockwise"
                    )
                }
                .buttonStyle(.borderedProminent)
                .help(model.pending ? "Install the latest nightly build (⌘U)" : "Check for new nightly builds (⌘R)")
            }
            .disabled(model.busy)
            .padding(.horizontal, 22)
            .padding(.vertical, 12)
            .background(Theme.surfaceElevated.opacity(0.88))
        }
    }
}
