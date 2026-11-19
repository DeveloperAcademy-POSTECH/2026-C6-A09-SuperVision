import SwiftUI
import AVFoundation

struct EnvironmentFeedback: View {
    @Environment(ReachSession.self) private var session
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if !session.blockedRoutes.isEmpty {
                Label(dynoText("손 주변 물건을 치워주세요", "Clear objects away from your hand"), systemImage: "exclamationmark.triangle")
                    .foregroundStyle(ReachTheme.amber)
            } else {
                ProgressView(value: session.scanProgress).tint(ReachTheme.accent)
                Text(session.environmentHasObservation ? dynoText("주변 공간 확인 중", "Checking your surroundings") : dynoText("바닥과 주변을 천천히 둘러보세요", "Slowly look around and down at the floor"))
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

// Results are presented in the native explanation window. In-game speech is driven by Unity.
@MainActor final class ReachGuidanceVoice {
    static let shared = ReachGuidanceVoice()
    private let synthesizer = AVSpeechSynthesizer()
    private var lastResult: String?

    func resultPresented(attemptID: String) {
        guard lastResult != attemptID else { return }
        lastResult = attemptID
        let utterance = AVSpeechUtterance(string: ReachGuidanceCopy.completion)
        utterance.voice = AVSpeechSynthesisVoice(language: "ko-KR")
        utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 0.9
        synthesizer.speak(utterance)
    }
}
