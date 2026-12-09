import SwiftUI
import AVFoundation

// Window confirmation for the initial bilateral capture. In-sweep cues remain spatial.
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

// Window narration plays here. Unity plays the clips for the immersive measurement.
@MainActor final class ReachGuidanceVoice {
    static let shared = ReachGuidanceVoice()
    private let synthesizer = AVSpeechSynthesizer()
    private var lastResult: String?
    private var windowPlayer: AVAudioPlayer?
    private var windowCue: (clip: ReachNarrationClip, id: String)?
    private var isWindowCuePaused = false

    @discardableResult
    func playWindowCue(_ clip: ReachNarrationClip, id: String) -> Bool {
        guard !DynoLanguage.isEnglish else { return false }
        if windowCue?.clip == clip && windowCue?.id == id {
            if isWindowCuePaused {
                isWindowCuePaused = false
                return windowPlayer?.play() == true
            }
            return windowPlayer != nil
        }
        windowPlayer?.stop()
        windowPlayer = nil
        windowCue = (clip, id)
        isWindowCuePaused = false
        guard let url = Bundle.main.url(forResource: clip.rawValue, withExtension: "mp3", subdirectory: "AppAudio/ReachNarration"),
              let player = try? AVAudioPlayer(contentsOf: url), player.play() else { return false }
        windowPlayer = player
        return true
    }

    func isPlayingWindowCue(_ clip: ReachNarrationClip) -> Bool {
        windowCue?.clip == clip && windowPlayer?.isPlaying == true
    }

    func pauseWindowCue(_ clip: ReachNarrationClip) {
        guard isPlayingWindowCue(clip) else { return }
        windowPlayer?.pause()
        isWindowCuePaused = true
    }

    func stopWindowCue(_ clip: ReachNarrationClip) {
        guard windowCue?.clip == clip else { return }
        windowPlayer?.stop()
        windowPlayer = nil
        windowCue = nil
        isWindowCuePaused = false
    }

    func resultPresented(attemptID: String, startsGame: Bool) {
        guard lastResult != attemptID else { return }
        lastResult = attemptID
        let clip: ReachNarrationClip = startsGame ? .gameEntry : .completion
        if playWindowCue(clip, id: attemptID) { return }
        let message = startsGame ? DynoLanguage.localized("측정을 마쳤습니다. 잠시 후 클라이밍을 시작합니다.") : ReachGuidanceCopy.completion
        let utterance = AVSpeechUtterance(string: message)
        utterance.voice = AVSpeechSynthesisVoice(language: DynoLanguage.isEnglish ? "en-US" : "ko-KR")
        utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 0.9
        synthesizer.speak(utterance)
    }

    func isPlayingGameEntryCue(attemptID: String) -> Bool {
        guard lastResult == attemptID else { return false }
        if windowCue?.clip == .gameEntry, windowCue?.id == attemptID, let windowPlayer {
            return windowPlayer.isPlaying || isWindowCuePaused
        }
        return synthesizer.isSpeaking
    }

    func stopResultCue() {
        stopWindowCue(.completion)
        stopWindowCue(.gameEntry)
        synthesizer.stopSpeaking(at: .immediate)
    }
}
