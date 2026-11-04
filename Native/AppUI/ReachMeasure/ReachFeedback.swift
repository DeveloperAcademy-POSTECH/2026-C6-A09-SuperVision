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

// Non-spatial recognition feedback while the native control Window is still visible.
// Spatial start/route checks are played by Unity from authoritative snapshot IDs.
@MainActor final class ReachRecognitionSound {
    static let shared = ReachRecognitionSound()
    var volume: Float = 0.18
    private var recent: [String] = []
    private var player: AVAudioPlayer?
    func playOnce(id: String) {
        guard !id.isEmpty, !recent.contains(id) else { return }
        recent.append(id); if recent.count > 32 { recent.removeFirst() }
        let rate = 44100, count = Int(0.24 * 44100)
        var pcm = Data()
        func append<T: FixedWidthInteger>(_ v: T, to data: inout Data) {
            var value = v.littleEndian; withUnsafeBytes(of: &value) { data.append(contentsOf:$0) }
        }
        for i in 0..<count {
            let t = Double(i)/Double(rate), attack = min(1,t/0.012), release = max(0,1-t/0.24)
            let wave = (sin(2 * .pi * 660 * t) + 0.5 * sin(2 * .pi * 880 * t)) / 1.5
            append(Int16(wave * attack * release * release * 16000),to:&pcm)
        }
        var wav = Data("RIFF".utf8); append(UInt32(36+pcm.count),to:&wav); wav.append(Data("WAVEfmt ".utf8))
        append(UInt32(16),to:&wav); append(UInt16(1),to:&wav); append(UInt16(1),to:&wav)
        append(UInt32(rate),to:&wav); append(UInt32(rate*2),to:&wav); append(UInt16(2),to:&wav); append(UInt16(16),to:&wav)
        wav.append(Data("data".utf8)); append(UInt32(pcm.count),to:&wav); wav.append(pcm)
        player = try? AVAudioPlayer(data:wav); player?.volume = volume; player?.play()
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

    private static let movementCues = [ReachGuidanceCopy.opening] + ReachRoute.allCases.flatMap { route in
        [ReachGuidanceCopy.prepare(route), ReachGuidanceCopy.movement(route), ReachGuidanceCopy.returning]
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

        let preparation = ReachCueIndex.preparation(snapshot.stage)
        let lastCue: Int
        switch snapshot.state {
        case "observingStart", "demonstrating": lastCue = ReachCueIndex.approach(snapshot.stage)
        case "preparing", "startRecognized": lastCue = preparation
        case "movementInstruction", "measuring": lastCue = ReachCueIndex.movement(snapshot.stage)
        case "returning", "movementCompleted": lastCue = preparation + 2
        case "completed": lastCue = Self.movementCues.count - 1
        default: return
        }
        while nextCue <= lastCue {
            pending.append((nextCue, Self.movementCues[nextCue]))
            nextCue += 1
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
