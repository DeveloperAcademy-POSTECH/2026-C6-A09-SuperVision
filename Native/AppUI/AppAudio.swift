import AVFoundation

@MainActor
final class AppAudio {
    static let shared = AppAudio()

    private var buttonPlayer: AVAudioPlayer?

    private init() {}

    func playButton() {
        buttonPlayer?.stop()
        buttonPlayer = player(named: "ButtonSelect", loop: false)
        buttonPlayer?.volume = 0.65
        buttonPlayer?.play()
    }

    private func player(named name: String, loop: Bool) -> AVAudioPlayer? {
        guard let url = Bundle.main.url(forResource: name, withExtension: "mp3", subdirectory: "AppAudio") else {
            print("[AppAudio] Missing bundled sound: \(name).mp3")
            return nil
        }
        do {
            let player = try AVAudioPlayer(contentsOf: url)
            player.numberOfLoops = loop ? -1 : 0
            player.prepareToPlay()
            return player
        } catch {
            print("[AppAudio] Unable to load \(name).mp3: \(error)")
            return nil
        }
    }
}
