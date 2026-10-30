import SwiftUI
import AVKit
import Combine

@MainActor private final class InstructionVideoPlayback: ObservableObject {
    let player = AVPlayer()
    @Published var unavailable = false
    private var status: NSKeyValueObservation?
    func load(_ name: String) {
        guard let url = Bundle.main.url(forResource: name, withExtension: "mp4", subdirectory: "ReachInstructionVideos") else {
            unavailable = true; return
        }
        let item = AVPlayerItem(url: url)
        status = item.observe(\.status, options: [.initial, .new]) { [weak self] item, _ in
            let failed = item.status == .failed
            Task { @MainActor in self?.unavailable = failed }
        }
        player.isMuted = true
        player.replaceCurrentItem(with: item)
        player.play()
    }
    func stop() { player.pause(); status = nil; player.replaceCurrentItem(with: nil) }
}

struct MovementInstructionVideo: View {
    let route: ReachRoute
    let hand: AffectedHand
    var paused = false
    @StateObject private var playback = InstructionVideoPlayback()
    private var filename: String {
        let plane = route == .horizontalSweep ? "horizontal" : (route == .frontalArc ? "frontal" : "sagittal")
        return "\(plane)-\(hand.rawValue)"
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("\(hand.title) · \(route.title) 동작 영상").font(.headline)
            if playback.unavailable {
                Text("영상을 재생하지 못했어요. 아래 그림으로 동작을 확인할 수 있어요.")
                    .font(.caption).foregroundStyle(ReachTheme.muted)
                MovementSketch(route: route, hand: hand, animated: false, compact: true)
            } else {
                VideoPlayer(player: playback.player)
                    .frame(height: 220).clipShape(.rect(cornerRadius: 14))
                    .accessibilityLabel("\(hand.title) \(route.title) 동작 예시 영상")
                Button("처음부터 다시 보기") {
                    playback.player.seek(to: .zero)
                    if !paused { playback.player.play() }
                }.disabled(paused)
            }
        }
        .onAppear { playback.load(filename); if paused { playback.player.pause() } }
        .onChange(of: paused) { _, value in if value { playback.player.pause() } else { playback.player.play() } }
        .onDisappear { playback.stop() }
    }
}
