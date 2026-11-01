import SwiftUI
import AVKit
import Combine

// Presentation only: no ReachSession/Coordinator callbacks or measurement timers.
@MainActor final class InstructionVideoPlayback: ObservableObject {
    let player = AVPlayer()
    @Published private(set) var poster: UIImage?
    private(set) var posterActualTime: Double?
    @Published private(set) var videoFailed = false
    @Published private(set) var posterFailed = false
    @Published private(set) var ready = false
    private(set) var showsStillFrame = false
    private(set) var paused = false
    private var status: NSKeyValueObservation?
    private var ended: NSObjectProtocol?
    private var generator: AVAssetImageGenerator?
    private var posterTask: Task<Void, Never>?
    private var generation = UUID()
    private var previewStart: Double = 0

    func load(url: URL?, previewStart: Double, showsStillFrame: Bool, paused: Bool) {
        stop()
        poster = nil; posterActualTime = nil; videoFailed = false; posterFailed = false; ready = false
        self.previewStart = previewStart; self.showsStillFrame = showsStillFrame; self.paused = paused
        guard let url else { videoFailed = true; posterFailed = true; return }
        let token = generation
        let asset = AVURLAsset(url: url)
        let item = AVPlayerItem(asset: asset)
        player.isMuted = true
        status = item.observe(\.status, options: [.initial, .new]) { [weak self] item, _ in
            let value = item.status
            Task { @MainActor in
                guard let self, self.generation == token else { return }
                if value == .failed { self.videoFailed = true; self.player.pause() }
                if value == .readyToPlay {
                    self.ready = true
                    self.seekAndPlay(self.previewStart, token: token)
                }
            }
        }
        ended = NotificationCenter.default.addObserver(forName: .AVPlayerItemDidPlayToEndTime, object: item, queue: .main) { [weak self] _ in
            Task { @MainActor in
                guard let self, self.generation == token, !self.showsStillFrame, !self.paused else { return }
                // A sagittal preview starts high, then continues through the original loop.
                // Video looping never advances the measurement state.
                self.seekAndPlay(0, token: token)
            }
        }
        player.replaceCurrentItem(with: item)
        let imageGenerator = AVAssetImageGenerator(asset: asset)
        imageGenerator.appliesPreferredTrackTransform = true
        imageGenerator.requestedTimeToleranceBefore = .zero
        imageGenerator.requestedTimeToleranceAfter = .zero
        imageGenerator.maximumSize = CGSize(width: 1280, height: 720)
        generator = imageGenerator
        posterTask = Task { [weak self] in
            do {
                let frame = try await imageGenerator.image(at: CMTime(seconds: previewStart, preferredTimescale: 600))
                guard !Task.isCancelled, let self, self.generation == token else { return }
                self.posterActualTime = frame.actualTime.seconds
                self.poster = UIImage(cgImage: frame.image)
            } catch {
                guard !Task.isCancelled, let self, self.generation == token else { return }
                self.posterFailed = true
            }
        }
    }
    func synchronize(showsStillFrame: Bool, paused: Bool) {
        self.showsStillFrame = showsStillFrame; self.paused = paused
        if showsStillFrame || paused || videoFailed { player.pause() }
        else if ready { player.play() }
    }
    func replay() {
        guard !showsStillFrame, !paused, !videoFailed else { return }
        seekAndPlay(previewStart, token: generation)
    }
    private func seekAndPlay(_ seconds: Double, token: UUID) {
        player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), toleranceBefore: .zero, toleranceAfter: .zero) { [weak self] _ in
            Task { @MainActor in
                guard let self, self.generation == token, !self.showsStillFrame, !self.paused, !self.videoFailed else { return }
                self.player.play()
            }
        }
    }
    func stop() {
        generation = UUID()
        posterTask?.cancel(); posterTask = nil
        generator?.cancelAllCGImageGeneration(); generator = nil
        if let ended { NotificationCenter.default.removeObserver(ended) }; ended = nil
        status = nil; player.pause(); player.replaceCurrentItem(with: nil)
    }
}

// Explicit dependency injection for the separate QA app; normal app always uses bundled media.
private struct ReachMissingInstructionMediaKey: EnvironmentKey { static let defaultValue = false }
extension EnvironmentValues {
    var reachMissingInstructionMedia: Bool {
        get { self[ReachMissingInstructionMediaKey.self] }
        set { self[ReachMissingInstructionMediaKey.self] = newValue }
    }
}

struct MovementInstructionVideo: View {
    let route: ReachRoute
    let hand: AffectedHand
    var paused = false
    var showsStillFrame = false
    var mediaHeight: CGFloat = 280
    @Environment(\.reachMissingInstructionMedia) private var missingMedia
    @StateObject private var playback = InstructionVideoPlayback()
    private var filename: String {
        let plane = route == .horizontalSweep ? "horizontal" : (route == .frontalArc ? "frontal" : "sagittal")
        return "\(plane)-\(hand.rawValue)"
    }
    private var previewStart: Double { route == .sagittalArc ? 2.4 : 0 }
    var body: some View {
        VStack(spacing: 10) {
            Group {
                if showsStillFrame || playback.videoFailed {
                    if let poster = playback.poster {
                        Image(uiImage: poster).resizable().scaledToFit()
                    } else if playback.posterFailed {
                        fallback
                    } else { ProgressView("대표 장면을 준비하고 있어요") }
                } else {
                    VideoPlayer(player: playback.player)
                }
            }
            .frame(maxWidth: .infinity).frame(height: mediaHeight)
            .background(.black.opacity(0.12), in: .rect(cornerRadius: 12))
            .clipShape(.rect(cornerRadius: 12))
            .accessibilityLabel("\(hand.title) · \(route.title) · \(showsStillFrame ? "대표 정지 장면" : "동작 안내 영상")")
            if playback.videoFailed {
                Text("영상을 재생하지 못했어요. 위 동작 안내를 읽고 준비 버튼으로 진행할 수 있어요.")
                    .font(.caption).foregroundStyle(ReachTheme.amber).multilineTextAlignment(.center)
            } else if showsStillFrame {
                Text("동작의 대표 장면 · 측정 중에는 영상이 움직이지 않아요").font(.caption).foregroundStyle(ReachTheme.muted)
            } else {
                Button("영상 다시 보기") { playback.replay() }.font(.callout).disabled(paused)
                Text(route == .sagittalArc ? "높은 위치에서 아래로 내렸다 돌아오는 동작입니다. 가능한 높이에서만 움직이세요." : "영상의 높이와 속도를 따라 할 필요는 없어요. 가능한 범위에서 움직이세요.")
                    .font(.caption).foregroundStyle(ReachTheme.muted).multilineTextAlignment(.center)
            }
        }
        .onAppear { load() }
        .onChange(of: paused) { _, value in playback.synchronize(showsStillFrame: showsStillFrame, paused: value) }
        .onChange(of: showsStillFrame) { _, value in playback.synchronize(showsStillFrame: value, paused: paused) }
        .onChange(of: missingMedia) { _, _ in load() }
        .onDisappear { playback.stop() }
    }
    private var fallback: some View {
        VStack(spacing: 14) {
            Image(systemName: "hand.raised").font(.system(size: 44))
            Text("동작 안내를 읽고 가능한 범위에서 움직여주세요.").font(.callout).multilineTextAlignment(.center)
        }.padding(24)
    }
    private func load() {
        let url = missingMedia ? nil : Bundle.main.url(forResource: filename, withExtension: "mp4", subdirectory: "ReachInstructionVideos")
        playback.load(url: url, previewStart: previewStart, showsStillFrame: showsStillFrame, paused: paused)
    }
}
