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


// Window dismissal leaves the coordinator in charge of both the spatial card and its voice.
@MainActor final class ReachGuidanceVoice {
    private let synthesizer = AVSpeechSynthesizer()
    private var lastCue: String?
    private var readingOpening = false

    func update(_ snapshot: ReachSpatialProgressSnapshot?) {
        guard let snapshot, snapshot.visible else {
            if lastCue != nil {
                synthesizer.stopSpeaking(at: .immediate)
                lastCue = nil
                readingOpening = false
            }
            return
        }
        let voiced = ["observingStart", "preparing", "measuring", "returning"]
        guard voiced.contains(snapshot.state) else {
            if ["paused", "completed", "interrupted"].contains(snapshot.state), synthesizer.isSpeaking {
                synthesizer.stopSpeaking(at: .immediate)
                lastCue = nil
                readingOpening = false
            }
            return
        }
        let key = "\(snapshot.attempt)/\(snapshot.stage)/\(snapshot.state)"
        guard key != lastCue else { return }
        // Finish the opening sentence. On the next tick speak the then-current card.
        if readingOpening && synthesizer.isSpeaking { return }
        synthesizer.stopSpeaking(at: .immediate)
        let utterance = AVSpeechUtterance(string: snapshot.instruction.replacingOccurrences(of: "\n", with: " "))
        utterance.voice = AVSpeechSynthesisVoice(language: "ko-KR")
        utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 0.9
        synthesizer.speak(utterance)
        readingOpening = snapshot.state == "observingStart"
        lastCue = key
    }
}
