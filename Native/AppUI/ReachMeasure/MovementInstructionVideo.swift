import SwiftUI
import AVKit
import Combine

// Reports instruction presentation only; never completes a movement or saves data.
@MainActor final class InstructionVideoPlayback: ObservableObject {
    let player = AVPlayer()
    @Published private(set) var poster: UIImage?
    private(set) var posterActualTime: Double?
    @Published private(set) var videoFailed = false
    @Published private(set) var posterFailed = false
    @Published private(set) var ready = false
    @Published private(set) var didPresentOnce = false
    private var watchdog: Task<Void, Never>?
    private(set) var showsStillFrame = false
    private(set) var paused = false
    private var status: NSKeyValueObservation?
    private var ended: NSObjectProtocol?
    private var generator: AVAssetImageGenerator?
    private var posterTask: Task<Void, Never>?
    private(set) var generation = UUID()
    var onEvent: (InstructionPlaybackEvent) -> Bool = { _ in true }
    private var loopSeekPending = false
    private var sourceURL: URL?
    private var previewStart: Double = 0

    func load(url: URL?, previewStart: Double, showsStillFrame: Bool, paused: Bool) {
        let token = UUID()
        if !showsStillFrame && !onEvent(.started(token)) { return }
        stop(); generation = token; sourceURL = url
        poster = nil; posterActualTime = nil; videoFailed = false; posterFailed = false; ready = false; didPresentOnce = false
        self.previewStart = previewStart; self.showsStillFrame = showsStillFrame; self.paused = paused
        guard let url else { posterFailed = true; fail(token:token); return }
        let asset = AVURLAsset(url: url)
        let item = AVPlayerItem(asset: asset)
        player.isMuted = true
        player.actionAtItemEnd = .pause
        status = item.observe(\.status, options: [.initial, .new]) { [weak self] item, _ in
            let value = item.status
            Task { @MainActor in
                guard let self, self.generation == token else { return }
                if value == .failed { self.fail(token:token) }
                if value == .readyToPlay && !self.videoFailed && !self.didPresentOnce {
                    self.ready = true
                    self.seekAndPlay(self.previewStart, token: token)
                }
            }
        }
        ended = NotificationCenter.default.addObserver(forName: .AVPlayerItemDidPlayToEndTime, object: item, queue: .main) { [weak self] _ in
            Task { @MainActor in
                guard let self, self.generation == token, !self.showsStillFrame, !self.videoFailed else { return }
                // Only the first pass unlocks readiness. Further loops must never
                // restart preparation or advance the measurement session.
                if !self.didPresentOnce {
                    self.didPresentOnce = true
                    _ = self.onEvent(.completed(token))
                }
                self.seekAndPlay(self.previewStart, token: token)
            }
        }
        player.replaceCurrentItem(with: item)
        watchdog = Task { [weak self] in
            var stagnant = 0.0, previous = -1.0
            while !Task.isCancelled {
                do { try await Task.sleep(for: .milliseconds(250)) } catch { return }
                guard let self, self.generation == token else { return }
                if self.videoFailed { return }
                if self.paused || self.showsStillFrame { stagnant = 0; continue }
                let time = self.player.currentTime().seconds
                stagnant = time.isFinite && time > previous+0.01 ? 0 : stagnant+0.25
                previous = time
                if stagnant >= 8 { self.fail(token:token); return }
            }
        }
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
        else if ready && !loopSeekPending { player.play() }
    }
    func replay(allowStillFrame: Bool = false) {
        guard (!showsStillFrame || allowStillFrame), !paused, !videoFailed else { return }
        // A new item gives each replay its own observers, watchdog and immutable token.
        // Notify the session synchronously before seeking or replacing the old item.
        load(url:sourceURL, previewStart:previewStart, showsStillFrame:false, paused:false)
    }
    private func fail(token: UUID) {
        guard generation == token, !videoFailed else { return }
        videoFailed = true; player.pause()
        // Once presented, a later media failure must not revoke readiness.
        if !didPresentOnce { _ = onEvent(.failed(token)) }
    }
    private func seekAndPlay(_ seconds: Double, token: UUID) {
        loopSeekPending = true
        player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), toleranceBefore: .zero, toleranceAfter: .zero) { [weak self] finished in
            Task { @MainActor in
                guard let self, self.generation == token else { return }
                self.loopSeekPending = false
                guard finished, !self.showsStillFrame, !self.paused, !self.videoFailed else { return }
                self.player.play()
            }
        }
    }
    func stop() {
        generation = UUID()
        loopSeekPending = false
        watchdog?.cancel(); watchdog = nil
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
    var compact = false
    var allowsReplay = false
    var instructionEvent: (InstructionPlaybackEvent) -> Bool = { _ in true }
    @Environment(\.reachMissingInstructionMedia) private var missingMedia
    @StateObject private var playback = InstructionVideoPlayback()
    private var filename: String {
        let plane = route == .horizontalSweep ? "horizontal" : (route == .frontalArc ? "frontal" : "sagittal")
        return "\(plane)-\(hand.rawValue)"
    }
    private var previewStart: Double { 0 }
    var body: some View {
        VStack(spacing: 10) {
            Group {
                if showsStillFrame || playback.videoFailed {
                    if let poster = playback.poster {
                        Image(uiImage: poster).resizable().scaledToFit()
                    } else if playback.posterFailed {
                        fallback
                    } else { ProgressView(dynoText("대표 장면을 준비하고 있어요", "Preparing the preview")) }
                } else {
                    ReachInstructionPlayer(player: playback.player)
                }
            }
            .frame(maxWidth: .infinity).frame(height: mediaHeight)
            .background(.black.opacity(0.12), in: .rect(cornerRadius: 12))
            .overlay(alignment: .bottomTrailing) {
                if compact && allowsReplay && !playback.videoFailed {
                    Button { playback.replay(allowStillFrame: allowsReplay) } label: { Image(systemName: "arrow.counterclockwise") }
                        .buttonStyle(.bordered).buttonBorderShape(.circle).disabled(paused)
                        .accessibilityLabel(dynoText("영상 다시 보기", "Replay Video")).padding(10)
                }
            }
            .overlay(alignment: .top) {
                if compact && playback.videoFailed {
                    Text(dynoText("영상 재생 불가 · 위 안내를 보고 진행할 수 있어요", "Video unavailable · Follow the instructions above"))
                        .font(.caption).padding(8).background(.regularMaterial, in: .capsule).padding(8)
                }
            }
            .clipShape(.rect(cornerRadius: 12))
            .accessibilityIdentifier("reach.media")
            .accessibilityLabel("\(hand.title) · \(route.title) · \(showsStillFrame ? dynoText("대표 정지 장면", "Still image") : dynoText("동작 안내 영상", "Movement video"))")
            if !compact {
                if playback.videoFailed {
                    Text(dynoText("영상을 재생하지 못했어요. 동작 안내를 읽고 손을 편하게 두면 자동으로 준비해요.", "The video couldn’t play. Read the instructions and rest your hand to get ready automatically."))
                        .font(.caption).foregroundStyle(ReachTheme.amber).multilineTextAlignment(.center)
                } else if allowsReplay {
                    Button(dynoText("영상 다시 보기", "Replay Video")) { playback.replay(allowStillFrame: allowsReplay) }.font(.callout).disabled(paused)
                }
            }

        }
        .onAppear { load() }
        .onChange(of: paused) { _, value in playback.synchronize(showsStillFrame: showsStillFrame, paused: value) }
        .onChange(of: showsStillFrame) { _, value in playback.synchronize(showsStillFrame: value, paused: paused) }
        .onChange(of: filename) { _, _ in load() }
        .onChange(of: missingMedia) { _, _ in load() }
        .onDisappear { playback.stop() }
    }
    private var fallback: some View {
        VStack(spacing: 14) {
            Image(systemName: "hand.raised").font(.system(size: 44))
            Text(dynoText("동작 안내를 읽고 가능한 범위에서 움직여주세요.", "Read the instructions and move within a comfortable range.")).font(.callout).multilineTextAlignment(.center)
        }.padding(24)
    }
    private func load() {
        playback.onEvent = instructionEvent
        let url = missingMedia ? nil : Bundle.main.url(forResource: filename, withExtension: "mp4", subdirectory: "ReachInstructionVideos")
        playback.load(url: url, previewStart: previewStart, showsStillFrame: showsStillFrame, paused: paused)
    }
}

// One presentation geometry for guidance, preparation and measuring. The original
// clips are 1920:1080; both AVPlayer and UIImage fit inside this box without cropping.
struct ReachMovementLayout {
    static let aspect: CGFloat = 16.0 / 9.0
    static let inset: CGFloat = 12
    static let spacing: CGFloat = 10
    static let progressHeight: CGFloat = 18
    static let headingHeight: CGFloat = 76
    static let statusHeight: CGFloat = 62
    let available: CGSize
    var mediaHeight: CGFloat {
        let width = max(1, available.width - Self.inset * 2)
        let fixed = Self.inset * 2 + Self.spacing * 3 + Self.progressHeight + Self.headingHeight + Self.statusHeight
        return min(width / Self.aspect, max(120, available.height - fixed))
    }
    var mediaWidth: CGFloat { mediaHeight * Self.aspect }
}

// The guidance has only one replay action; avoid AVPlayerViewController's large
// transport controls covering the demonstrated hand. Playback ownership stays above.
private struct ReachInstructionPlayer: UIViewRepresentable {
    let player: AVPlayer
    final class PlayerView: UIView {
        override class var layerClass: AnyClass { AVPlayerLayer.self }
        var playerLayer: AVPlayerLayer { layer as! AVPlayerLayer }
    }
    func makeUIView(context: Context) -> PlayerView {
        let view = PlayerView()
        view.playerLayer.videoGravity = .resizeAspect
        view.playerLayer.player = player
        return view
    }
    func updateUIView(_ view: PlayerView, context: Context) { view.playerLayer.player = player }
    static func dismantleUIView(_ view: PlayerView, coordinator: ()) { view.playerLayer.player = nil }
}
