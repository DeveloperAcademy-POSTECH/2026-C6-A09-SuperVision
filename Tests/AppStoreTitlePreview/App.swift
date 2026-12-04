// UI-only QA target: all services below are isolated from the user's app data.
import SwiftUI
import Combine
import Observation

@MainActor final class AppAudio {
    static let shared = AppAudio()
    func playButton() {}
}
@MainActor final class StartupARAuthorization: ObservableObject {
    static let shared = StartupARAuthorization()
    @Published var requesting = false
    var denied = ProcessInfo.processInfo.arguments.contains("--permission-denied")
    func retry() async {}
    func requestIfNeeded() async {
        if ProcessInfo.processInfo.arguments.contains("--permission-delay") {
            requesting = true
            try? await Task.sleep(for: .seconds(2))
            requesting = false
        }
        if ProcessInfo.processInfo.arguments.contains("--permission-wait") {
            requesting = true
            try? await Task.sleep(for: .seconds(60))
            requesting = false
        }
    }
}
@MainActor final class DevelopmentSessionRecovery: ObservableObject {
    static let shared = DevelopmentSessionRecovery()
    @Published var suspended = false
    var suspendedPhase = 0
    var retainedSeconds = 0
    var resuming = false
    var resumeError: String?
    func resumeRetained(_ open: () async -> OpenImmersiveSpaceAction.Result) async {}
    func recoverToTitle() async {}
}
struct DevelopmentLaunchRecovery: ViewModifier {
    var isTitle: Bool
    func body(content: Content) -> some View { content }
}
@MainActor enum DynoSplashPresentation {
    private static var hasPresented = false
    static func claim() -> Bool {
        guard ProcessInfo.processInfo.arguments.contains("--startup"), !hasPresented else { return false }
        hasPresented = true
        return true
    }
}
@MainActor enum PreviewEvents {
    private static var events: [String] = []
    static func record(_ event: String) {
        events.append(event)
        let url = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("qa-flow-events.json")
        try? JSONEncoder().encode(events).write(to: url, options: .atomic)
    }
}
@MainActor @Observable final class ReachMeasurementWindowRoute {
    static let shared = ReachMeasurementWindowRoute()
    var resumesMeasurement = false
    func beginNewMeasurement() {
        PreviewEvents.record("measurement")
        resumesMeasurement = true
    }
}
struct ReachWorkspaceResult { var attemptID: String }
enum PreviewHand { case left; var title: String { "왼손" } }
actor ReachWorkspaceStore {
    struct PlayableMeasurement: Identifiable {
        var id: String { folder.lastPathComponent }
        let folder: URL
        let createdAt: Date
        let hand: PreviewHand
        var handLabel: String { hand.title }
    }
    func playableMeasurements() async throws -> [PlayableMeasurement] {
        let args = ProcessInfo.processInfo.arguments
        await PreviewEvents.record("lookup")
        if args.contains("--slow-store") { try await Task.sleep(for: .seconds(2)) }
        if args.contains("--store-error") { throw CocoaError(.fileReadNoPermission) }
        return args.contains("--empty") ? [] : [
            .init(folder: URL(fileURLWithPath: "/preview/one"),
                  createdAt: ISO8601DateFormatter().date(from: "2026-11-28T05:00:00Z")!, hand: .left),
            .init(folder: URL(fileURLWithPath: "/preview/two"),
                  createdAt: ISO8601DateFormatter().date(from: "2026-11-20T05:00:00Z")!, hand: .left)
        ]
    }
    func loadPlayableMeasurement(_ folder: URL) async throws -> ReachWorkspaceResult {
        await PreviewEvents.record("load:" + folder.lastPathComponent)
        if ProcessInfo.processInfo.arguments.contains("--invalid-at-launch") { throw CocoaError(.fileReadCorruptFile) }
        return .init(attemptID: folder.lastPathComponent)
    }
}
@MainActor func openClimbingGame(result: ReachWorkspaceResult?, openSpace: OpenImmersiveSpaceAction,
                                dismissSpace: DismissImmersiveSpaceAction,
                                progress: (String) -> Void) async -> String? {
    PreviewEvents.record("game:" + (result?.attemptID ?? "none"))
    return "UI preview only"
}

struct PreviewRoot: View {
    @State private var selection: String? = ProcessInfo.processInfo.arguments.contains("--selected") ? "one" : nil
    @State private var deleting = false
    @State private var deletionScope: MeasurementDeletionScope = .selected
    @State private var managementActionsPresented = false
    @State private var measurementRoute = ReachMeasurementWindowRoute.shared
    private let args = ProcessInfo.processInfo.arguments
    var body: some View {
        Group {
            if measurementRoute.resumesMeasurement {
                VStack(spacing: 16) {
                    Text("측정 플로우 진입 확인").font(.title.bold())
                    Text("QA 화면 · 실제 손 추적은 실행하지 않습니다").font(.body)
                }
                .padding(34)
                .frame(width: 830, height: 720)
                .glassBackgroundEffect()
            } else if args.contains("--picker") {
                SavedMeasurementPicker(rows: [
                    .init(id: "one", title: SavedMeasurementRow.title(for: Date(timeIntervalSince1970: 1794893400)), accessibilityDetail: "오후 2:30 · 왼손", isRecent: true),
                    .init(id: "two", title: SavedMeasurementRow.title(for: Date(timeIntervalSince1970: 1794878100)), accessibilityDetail: "오전 10:15 · 왼손", isRecent: false)
                ], selection: $selection, managementActionsPresented: $managementActionsPresented, onBack: {}, onLoad: {}, onDelete: { scope in deletionScope = scope; deleting = true }, onRetry: {})
                    .modifier(MeasurementDeletionConfirmation(isPresented: $deleting, scope: deletionScope, count: 2, onDelete: {}))
                    .task {
                        // Only the isolated QA app can present these states automatically.
                        try? await Task.sleep(for: .milliseconds(700))
                        if args.contains("--delete-menu") { managementActionsPresented = true }
                        if args.contains("--delete-confirm") { deleting = true }
                        if args.contains("--delete-all-confirm") { deletionScope = .listed; deleting = true }
                    }
            } else if args.contains("--tutorial") {
                TitleTutorialView(onDismiss: {})
            } else if args.contains("--preparation") {
                GamePreparationPanel(message: "손과 머리 추적을 준비하고 있어요.", detail: "한 손을 시야 앞에 보여 주세요. 손바닥과 손가락 관절을 확인한 뒤 시작합니다.")
                    .glassBackgroundEffect()
            } else if args.contains("--splash") {
                DynoSplashView().frame(width: 960, height: 458)
            } else {
                ProductionTitleView()
            }
        }
        .preferredColorScheme(.dark)
        .dynamicTypeSize(args.contains("--large-type") ? .accessibility3 : .large)
        .background {
            GeometryReader { geometry in
                Color.clear.task(id: geometry.size) {
                    let data = try? JSONSerialization.data(withJSONObject: ["width": geometry.size.width, "height": geometry.size.height])
                    let documents = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask)[0]
                    try? data?.write(to: documents.appendingPathComponent("qa-layout.json"), options: .atomic)
                    if args.contains("--startup") {
                        let historyURL = documents.appendingPathComponent("qa-startup-layouts.json")
                        let previous = try? Data(contentsOf: historyURL)
                        var history = previous.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [[String: Double]] } ?? []
                        history.append(["time": ProcessInfo.processInfo.systemUptime,
                                        "width": geometry.size.width, "height": geometry.size.height])
                        let encoded = try? JSONSerialization.data(withJSONObject: history)
                        try? encoded?.write(to: historyURL, options: .atomic)
                    }
                }
            }
        }
    }
}
@main struct AppStoreTitlePreview: App {
    init() {
        let args = ProcessInfo.processInfo.arguments
        if args.contains("--english") {
            UserDefaults.standard.set("en", forKey: DynoLanguage.storageKey)
        } else if args.contains("--korean") {
            UserDefaults.standard.set("ko", forKey: DynoLanguage.storageKey)
        } else {
            UserDefaults.standard.removeObject(forKey: DynoLanguage.storageKey)
        }
    }

    var body: some Scene {
        WindowGroup { PreviewRoot() }
            .windowStyle(.plain)
            .windowResizability(.contentSize)
    }
}
