import SwiftUI
import AVFoundation

struct EnvironmentFeedback: View {
    @Environment(ReachSession.self) private var session
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if !session.blockedRoutes.isEmpty {
                Label("손 주변 물건을 치워주세요", systemImage: "exclamationmark.triangle")
                    .foregroundStyle(ReachTheme.amber)
            } else {
                ProgressView(value: session.scanProgress).tint(ReachTheme.accent)
                Text(session.environmentHasObservation ? "주변 공간 확인 중" : "바닥과 주변을 천천히 둘러보세요")
            }
        }
    }
}

// Window confirmation for the initial bilateral capture. Per-plane cues remain spatial.
@MainActor final class ReachRecognitionSound {
    static let shared = ReachRecognitionSound()
    private var recent: [String] = []
    private lazy var player = try? AVAudioPlayer(data: Self.makeChime(), fileTypeHint: AVFileType.wav.rawValue)

    @discardableResult func playOnce(id: String) -> Bool {
        guard !id.isEmpty else { return false }
        if recent.contains(id) { return true }
        guard let player else { return false }
        player.currentTime = 0
        player.volume = 0.9
        guard player.prepareToPlay(), player.play() else { return false }
        recent.append(id)
        if recent.count > 32 { recent.removeFirst() }
        return true
    }

    static func makeChime() -> Data {
        let rate = 44100, duration = 0.52
        func note(_ t: Double, _ hz: Double) -> Double {
            guard t >= 0, t < 0.29 else { return 0 }
            let envelope = min(1,t/0.009) * pow(1-t/0.29, 2)
            let phase = 2 * Double.pi * hz * t
            return (sin(phase) + 0.25 * sin(2*phase)) * envelope / 1.25
        }
        var samples = [Int16]()
        samples.reserveCapacity(Int(duration*Double(rate)))
        for i in 0..<Int(duration*Double(rate)) {
            let t = Double(i)/Double(rate)
            let signal = note(t,740) + note(t-0.21,1109)
            samples.append(Int16(max(-1,min(1,signal)) * 26000).littleEndian)
        }
        var wav = Data("RIFF".utf8)
        func append<T: FixedWidthInteger>(_ v: T) {
            var little = v.littleEndian
            withUnsafeBytes(of: &little) { wav.append(contentsOf: $0) }
        }
        let bytes = samples.count * MemoryLayout<Int16>.size
        append(UInt32(36+bytes)); wav.append(Data("WAVEfmt ".utf8))
        append(UInt32(16)); append(UInt16(1)); append(UInt16(1)); append(UInt32(rate))
        append(UInt32(rate*2)); append(UInt16(2)); append(UInt16(16))
        wav.append(Data("data".utf8)); append(UInt32(bytes))
        samples.withUnsafeBytes { wav.append(contentsOf: $0) }
        return wav
    }
}

// The control window may close while a cue is playing. Keep speech and its
// completion gate on the same lifetime as the measurement coordinator.
@MainActor final class ReachGuidanceVoice: NSObject, AVSpeechSynthesizerDelegate {
    static let shared = ReachGuidanceVoice()
    private let synthesizer = AVSpeechSynthesizer()
    private var attemptID: String?
    private var nextCue = 0
    private var completedCue = -1
    private var pending: [(index: Int, text: String)] = []
    private var active: (index: Int, utterance: AVSpeechUtterance, fallbackAt: TimeInterval)?

    private static let movementCues = [ReachGuidanceCopy.opening] + ReachRoute.allCases.flatMap {
        [ReachGuidanceCopy.prepare($0), ReachGuidanceCopy.movement($0)]
    }

    override init() {
        super.init()
        synthesizer.delegate = self
    }

    func bind(to session: ReachSession, attemptID: @escaping () -> String?) {
        session.narrationFinished = { [weak self] cue in
            guard let self, let id = attemptID(), id == self.attemptID else { return false }
            return cue <= self.completedCue
        }
    }

    func update(_ snapshot: ReachSpatialProgressSnapshot?, attemptID: String?) {
        selectAttempt(attemptID)
        defer { playNext() }
        guard attemptID != nil, let snapshot, snapshot.visible,
              ReachRoute.allCases.indices.contains(snapshot.stage) else { return }

        for cue in ReachCueIndex.forPresentation(snapshot.state, stage: snapshot.stage) where cue >= nextCue {
            pending.append((cue, Self.movementCues[cue]))
            nextCue = cue + 1
        }
    }

    func resultPresented(attemptID: String) {
        selectAttempt(attemptID)
        guard nextCue <= Self.movementCues.count else { return }
        pending.append((Self.movementCues.count, ReachGuidanceCopy.completion))
        nextCue = Self.movementCues.count + 1
        playNext()
    }

    private func selectAttempt(_ id: String?) {
        guard attemptID != id else { return }
        active = nil
        pending.removeAll()
        synthesizer.stopSpeaking(at: .immediate)
        attemptID = id
        nextCue = 0
        completedCue = -1
    }

    private func playNext() {
        let now = ProcessInfo.processInfo.systemUptime
        if let current = active {
            // A cancelled or unavailable voice may never deliver didFinish. The
            // same instruction stays visible for a reading interval in that case.
            guard now >= current.fallbackAt, !synthesizer.isSpeaking, !synthesizer.isPaused else { return }
            completedCue = current.index
            active = nil
        }
        guard !pending.isEmpty else { return }
        let cue = pending.removeFirst()
        let utterance = AVSpeechUtterance(string: cue.text.replacingOccurrences(of: "\n", with: " "))
        let readingTime = max(2, Double(cue.text.count) * 0.14)
        active = (cue.index, utterance, now + readingTime)
        guard let voice = AVSpeechSynthesisVoice(language: "ko-KR") else { return }
        utterance.voice = voice
        utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 0.9
        synthesizer.speak(utterance)
    }

    nonisolated func speechSynthesizer(_ synthesizer: AVSpeechSynthesizer, didFinish utterance: AVSpeechUtterance) {
        Task { @MainActor [weak self] in
            guard let self, let current = active, current.utterance === utterance else { return }
            completedCue = current.index
            active = nil
            playNext()
        }
    }
}
