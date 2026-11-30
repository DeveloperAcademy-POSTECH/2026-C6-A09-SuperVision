//
//  GameplayViews.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/31/26.
//
import SwiftUI
import Combine
import UnityFramework

fileprivate struct GameSnapshot {
    let phase: Int
    let environmentReady: Bool
    let countdown: Int
    let checkpointFlag: Bool
    let ropePhase: Int
    var resting: Bool { ropePhase == 1 || ropePhase == 2 }
    let duration: Double
    let remaining: Double
    let reason: Int
    let completed: Int
    let total: Int
    let simulated: Bool
    init() {
        let d = UserDefaults.standard
        phase = d.integer(forKey: "DYNO.Development.phase")
        environmentReady = d.bool(forKey: DevelopmentPausePolicy.environmentReadyKey)
        countdown = d.integer(forKey: "DYNO.Development.countdown")
        checkpointFlag = d.bool(forKey: "DYNO.Development.showCheckpointFlag")
        ropePhase = d.integer(forKey: "DYNO.Development.ropePhase")
        duration = d.object(forKey: "DYNO.Development.duration") == nil ? 180 : d.double(forKey: "DYNO.Development.duration")
        remaining = d.object(forKey: "DYNO.Development.remaining") == nil ? duration : d.double(forKey: "DYNO.Development.remaining")
        reason = d.integer(forKey: "DYNO.Development.reason")
        completed = d.integer(forKey: "DYNO.Development.completed")
        total = d.integer(forKey: "DYNO.Development.total")
        simulated = d.bool(forKey: "DYNO.Development.simulatedEnd")
    }
    var time: String { let t = max(0, Int(ceil(remaining))); return String(format: "%d:%02d", t / 60, t % 60) }
    var ending: String { reason == 3 ? DynoLanguage.localized("완등 성공!") : reason == 2 ? DynoLanguage.localized("시간 종료!") : DynoLanguage.localized("등반 종료") }
}
private func gameCommand(_ value: Int) { UserDefaults.standard.set(value, forKey: "DYNO.Development.command") }
@MainActor private func playedGameCommand(_ value: Int) {
    AppAudio.shared.playButton()
    gameCommand(value)
}

// The title owns the window material. This view supplies only the loading
// content so it inherits the same surface instead of drawing a darker card.
struct GamePreparationPanel: View {
    let message: String
    let detail: String?

    var body: some View {
        VStack(spacing: 16) {
            ProgressView()
                .controlSize(.large)
                .accessibilityHidden(true)
            Text(message)
                .font(.title.bold())
                .multilineTextAlignment(.center)
                .accessibilityAddTraits(.isHeader)
                .fixedSize(horizontal: false, vertical: true)
            if let detail, !detail.isEmpty {
                Text(detail)
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(32)
        .frame(width: 500)
        .frame(minHeight: 270)
    }
}

// Let Unity consume the exit while its immersive update loop is still running.
@MainActor func prepareDevelopmentReturnToTitle() async {
    gameCommand(2)
    let defaults = UserDefaults.standard
    let deadline = Date().addingTimeInterval(1)
    while defaults.integer(forKey: "DYNO.Development.phase") != 0 && Date() < deadline {
        try? await Task.sleep(for: .milliseconds(50))
    }
    GameMovementCapture.shared.stop()
    ReachUnityTransport.configure(right: true, running: false)
    if defaults.integer(forKey: "DYNO.Development.command") == 2 {
        defaults.removeObject(forKey: "DYNO.Development.command")
    }
}

// Used when opening the next space failed before Unity received a start command.
// Sending the ordinary title command in that case races the measurement teardown
// and can leave the following attempt with tracking disabled.
@MainActor func cancelPendingDevelopmentGameStart() {
    GameMovementCapture.shared.stop()
    let defaults = UserDefaults.standard
    if [1, 9, 10, 12, 13, 15].contains(defaults.integer(forKey: "DYNO.Development.command")) {
        defaults.removeObject(forKey: "DYNO.Development.command")
    }
    defaults.removeObject(forKey: "DYNO.Development.measuredGame")
    ReachUnityTransport.configure(right: true, running: false)
}
private let gameClock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()
private let olive = Color(red: 0.36, green: 0.42, blue: 0.20)

// Keep the legacy scene ID so restored windows from older builds can close.
// The current timer and pause control are rendered by WristPauseHUD in Unity.
struct DevelopmentPausePanel: View {
    @Environment(\.dismissWindow) private var dismissWindow

    var body: some View {
        Color.clear
            .frame(width: 1, height: 1)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
            .persistentSystemOverlays(.hidden)
            .onAppear { dismissWindow(id: "development-pause") }
    }
}

// Independent compact window: retain outgoing content until its dissolve completes.
struct DevelopmentGameMenuWindow: View {
    @State private var game = GameSnapshot()
    @State private var visible = false
    var body: some View {
        DevelopmentGameMenu(game: game)
            .frame(width: game.phase == 8 ? 940 : 520, height: game.phase == 8 ? 680 : 600)
            .opacity(visible ? 1 : 0)
            .allowsHitTesting(visible)
            .animation(.easeInOut(duration: 0.25), value: visible)
            .persistentSystemOverlays(visible ? .visible : .hidden)
            .onAppear { refresh() }
            .modifier(DevelopmentLaunchRecovery(windowID: "development-game-menu"))
            .onReceive(gameClock) { _ in refresh() }
    }
    private func refresh() {
        let next = GameSnapshot()
        if [6, 8].contains(next.phase) { game = next; visible = true }
        else if next.phase != 0 { visible = false } // Title cleanup closes this window after its acknowledgment.
    }
}

struct DevelopmentGameCueWindow: View {
    @State private var game = GameSnapshot()
    @Environment(\.dismissWindow) private var dismissWindow
    var body: some View {
        Group {
            if [2, 7, 9].contains(game.phase) {
                DevelopmentGameMenu(game: game, cuesOnly: true)
                    .frame(width: 520, height: 180)
                    .glassBackgroundEffect()
            } else {
                Color.clear.frame(width: 1, height: 1)
            }
        }
            .allowsHitTesting(false)
            .persistentSystemOverlays(.hidden)
            .modifier(DevelopmentLaunchRecovery(windowID: "development-cue"))
            .onReceive(gameClock) { _ in
                game = GameSnapshot()
                if ![2, 7, 9].contains(game.phase) { dismissWindow(id: "development-cue") }
            }
    }
}

fileprivate struct DevelopmentGameMenu: View {
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.openWindow) private var openWindow
    fileprivate let game: GameSnapshot
    var cuesOnly = false
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var pending = false
    @ObservedObject private var titleReturn = DevelopmentTitleReturn.shared
    @ObservedObject private var movement = GameMovementCapture.shared
    @AppStorage("DYNO.Personalized.amplification") private var amplification = true
    @AppStorage("DYNO.Personalized.status") private var personalizedStatus = ""
#if DYNO_DEVELOPMENT_LAUNCHER
    @AppStorage("DYNO.Personalized.syntheticExample") private var syntheticExample = false
    @AppStorage("DYNO.Development.disableAmplification") private var disableAmplification = false
#endif
    private var amplificationDisabledByTitle: Bool {
#if DYNO_DEVELOPMENT_LAUNCHER
        disableAmplification
#else
        false
#endif
    }
    @AppStorage("DYNO.Development.measuredGame") private var measuredGame = false
    @AppStorage("DYNO.Development.bundledMeasurement") private var bundledMeasurement = false
    private var personalized: Bool { !measuredGame && Bundle.main.object(forInfoDictionaryKey: "PersonalizedCourseExperiment") as? Bool == true }
    @AppStorage("DYNO.playerFootplateVisible") private var playerFootplateVisible = true
    @AppStorage("DYNO.Development.musicVolume") private var music = 0.7
    @AppStorage("DYNO.Development.effectsVolume") private var effects = 0.8
#if DEBUG
    @AppStorage("DYNO.Development.hideGrass") private var hideGrass = true
    @AppStorage("DYNO.Development.hideTrees") private var hideTrees = true
#endif
    var body: some View {
        ZStack {
        Group {
            if game.phase == 1 {
                EmptyView()
            } else if game.phase == 2 || game.phase == 9 {
                VStack(spacing: 12) {
                    if game.phase == 2 { Text(DynoLanguage.localized("시작까지")).font(.system(size: 36, weight: .semibold)) }
                    Text(game.phase == 9 ? DynoLanguage.localized("시작!") : "\(game.countdown)")
                        .font(.system(size: 60, weight: .semibold))
                        .contentTransition(.opacity)
                        .animation(.easeInOut(duration: 0.18), value: game.countdown)
                }.accessibilityElement(children: .combine)
            } else if game.phase == 7 {
                Text(game.ending).font(.system(size: 54, weight: .semibold))
            } else if game.phase == 6 && !cuesOnly {
                ScrollView {
                VStack(spacing: 12) {
                    Text(DynoLanguage.localized("일시정지")).font(.title.bold()).padding(.bottom, 20)
                    action(DynoLanguage.localized("이어하기"), "play.fill", 3)
                    action(DynoLanguage.localized("체크포인트부터"), "flag", 14)
#if DYNO_DEVELOPMENT_LAUNCHER
                    if UserDefaults.standard.bool(forKey: "DYNO.Development.canSkipTutorial") {
                        action(DynoLanguage.localized("튜토리얼 건너뛰기"), "forward.end.fill", 17)
                    }
#endif
                    action(DynoLanguage.localized("처음부터"), "arrow.trianglehead.counterclockwise", 6)
                    action(DynoLanguage.localized("그만하기"), "stop.fill", 5)
                    Divider().padding(.vertical, 16)
                    if personalized {
#if DYNO_DEVELOPMENT_LAUNCHER
                        if syntheticExample { Text(DynoLanguage.localized("더미 데이터 테스트 중")).font(.caption).foregroundStyle(.orange) }
#endif
                        if !amplificationDisabledByTitle {
                            Toggle(DynoLanguage.localized("움직임 증폭"), isOn: $amplification)
                            Text(DynoLanguage.status(personalizedStatus)).font(.caption).foregroundStyle(.secondary)
                        }
                        Text(DynoLanguage.localized("보라색 A·B는 도전 홀드입니다. L·R은 권장 손이며, B를 잡으면 다음 구간으로 진행합니다.")).font(.caption).foregroundStyle(.secondary)
                    }
                    volume(DynoLanguage.localized("배경음"), value: $music)
                    volume(DynoLanguage.localized("효과음"), value: $effects)
                    Toggle(DynoLanguage.localized("플레이어 발판 표시"), isOn: $playerFootplateVisible)
                        .padding(.top, 12)
#if DEBUG
                    DisclosureGroup(DynoLanguage.localized("환경 성능 비교")) {
                        Toggle(DynoLanguage.localized("잔디 끄기"), isOn: $hideGrass)
                        Toggle(DynoLanguage.localized("나무 끄기"), isOn: $hideTrees)
                        Text(DynoLanguage.localized("플레이 중 각 조합을 비교하세요. Unity Development Build에서는 Xcode 콘솔의 [ForestPerf] 로그로 측정할 수 있습니다."))
                            .font(.caption).foregroundStyle(.secondary)
                    }
#endif

#if targetEnvironment(simulator)
                    DisclosureGroup(DynoLanguage.localized("개발용 종료 UI 확인")) {
                        Button(DynoLanguage.localized("완등 성공 표시 (모의)")) { send(7) }
                        Button(DynoLanguage.localized("시간 종료 표시 (모의)")) { send(8) }
                    }.font(.footnote).padding(.top, 8)
#endif
                }.padding(28)
                }.frame(width: 520, height: 600)
                    .glassBackgroundEffect()
            } else if game.phase == 8 && !cuesOnly {
                GameResultsView(
                    summary: GameResultSummary(completed: game.completed, total: game.total,
                        remainingSeconds: game.remaining, didFinish: game.reason == 3, durationSeconds: game.duration),
                    sourceDescription: (game.simulated ? DynoLanguage.localized("모의 입력/종료") : "") + (measuredGame ? (bundledMeasurement ? DynoLanguage.localized("내장 측정 테스트 자료") : "") : ((game.simulated ? " · " : "") + (game.duration == 300 ? DynoLanguage.localized("개인화 부유섬 테스트") : DynoLanguage.localized("내장 양손 개인화 코스")))),
                    initialPoints: measuredGame ? GameResultMovement.initial : [], gamePoints: movement.points,
                    recordedHand: movement.recordingHand) {
                    VStack(spacing: 8) {
                        HStack(spacing: 16) {
                            action(DynoLanguage.localized("다시하기"), "arrow.trianglehead.counterclockwise", 6)
                                .disabled(titleReturn.errorMessage != nil)
                            Button {
                                AppAudio.shared.playButton()
                                Task {
                                    let recovery = DevelopmentSessionRecovery.shared
                                    guard recovery.beginTransition() else { return }
                                    defer { recovery.endTransition() }
                                    await titleReturn.perform {
                                        GameMovementCapture.shared.stop()
                                        recovery.gameEnded()
                                        for id in ["development-cue", "development-pause", "development-game-menu"] { dismissWindow(id: id) }
                                        await dismissSpace()
                                        openWindow(id: "rehab-settings", value: "rehab-settings")
                                    }
                                    if titleReturn.errorMessage != nil { await recovery.recoverToTitle() }
                                }
                            } label: {
                                Label(DynoLanguage.localized("타이틀로"), systemImage: "house.fill").font(.system(size: 19, weight: .bold))
                                    .frame(maxWidth: .infinity).padding(.vertical, 14)
                            }.buttonStyle(.bordered).buttonBorderShape(.capsule).disabled(pending || titleReturn.isPending)
                        }
                        if titleReturn.isPending { ProgressView(DynoLanguage.localized("종료 확인 중…")) }
                        if let message = titleReturn.errorMessage {
                            Text(message).font(.footnote).foregroundStyle(.secondary)
                        }
                    }
                }
            }
        }
        .id(game.phase)
        .transition(.opacity)
        }
        .foregroundStyle(.white)
        .animation(.easeInOut(duration: reduceMotion ? 0.12 : 0.25), value: game.phase)
        .onChange(of: game.phase) { _, _ in pending = false }
        .onReceive(gameClock) { _ in
            // The hidden menu retains its last frame for the outgoing fade.
            if GameSnapshot().phase != game.phase { pending = false }
        }
    }
    private func send(_ value: Int) { guard !pending && !titleReturn.isPending else { return }; pending = true; playedGameCommand(value) }
    private func action(_ title: String, _ symbol: String, _ command: Int) -> some View {
        Button { send(command) } label: {
            Label(title, systemImage: symbol).font(.system(size: 19, weight: .bold))
                .frame(maxWidth: .infinity).padding(.vertical, 14)
        }.buttonStyle(.bordered).buttonBorderShape(.capsule).disabled(pending || titleReturn.isPending)
    }
    private func volume(_ title: String, value: Binding<Double>) -> some View {
        HStack(spacing: 20) {
            Text(title).font(.headline).frame(width: 60, alignment: .leading)
            Slider(value: value, in: 0...1).tint(.white).accessibilityLabel(title)
        }
    }
}
