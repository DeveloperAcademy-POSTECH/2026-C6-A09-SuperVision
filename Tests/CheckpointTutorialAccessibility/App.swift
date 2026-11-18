// Isolated QA host: renders the production card without Unity or game data.
import SwiftUI

@MainActor final class AppAudio {
    static let shared = AppAudio()
    func playButton() {}
}

struct TutorialQAView: View {
    private let args = ProcessInfo.processInfo.arguments
    @State private var page = 0
    @State private var completed = false

    var body: some View {
        Group {
            if completed {
                Text("튜토리얼 완료").accessibilityIdentifier("qa.completed")
            } else {
                CheckpointTutorialCard(page: $page, pages: CheckpointTutorialPage.all,
                                       onDismiss: { completed = true })
                    .frame(width: 750, height: 700)
            }
        }
        .environment(\.dynamicTypeSize, args.contains("--large") ? .accessibility5 : .large)
        .transformEnvironment(\.accessibilityEnabled) { enabled in
            if args.contains("--accessible") { enabled = true }
            // Visual capture only. Never suppress the accessibility tree in UI tests.
            if args.contains("--snapshot") { enabled = false }
        }
        .preferredColorScheme(.dark)
        .onAppear {
            if args.contains("--page2") { page = 1 }
            if args.contains("--page3") { page = 2 }
        }
    }
}

@main struct TutorialQAApp: App {
    var body: some Scene {
        WindowGroup { TutorialQAView() }
            .windowStyle(.plain)
            .windowResizability(.contentSize)
    }
}
