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
    var ending: String { reason == 3 ? "완등 성공!" : reason == 2 ? "시간 종료!" : "등반 종료" }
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
            Text(message)
                .font(.title3.bold())
                .multilineTextAlignment(.center)
            if let detail, !detail.isEmpty {
                Text(detail)
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
            }
        }
        .padding(32)
        .frame(width: 500, height: 270)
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
    ReachUnityTransport.configure(right: true, running: false)
    if defaults.integer(forKey: "DYNO.Development.command") == 2 {
        defaults.removeObject(forKey: "DYNO.Development.command")
    }
}

// Used when opening the next space failed before Unity received a start command.
// Sending the ordinary title command in that case races the measurement teardown
// and can leave the following attempt with tracking disabled.
@MainActor func cancelPendingDevelopmentGameStart() {
    let defaults = UserDefaults.standard
    if [1, 9, 10, 12, 13, 15].contains(defaults.integer(forKey: "DYNO.Development.command")) {
        defaults.removeObject(forKey: "DYNO.Development.command")
    }
    defaults.removeObject(forKey: "DYNO.Development.measuredGame")
    ReachUnityTransport.configure(right: true, running: false)
}
private let gameClock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()
private let olive = Color(red: 0.36, green: 0.42, blue: 0.20)

struct DevelopmentPausePanel: View {
    @Environment(\.openWindow) private var openWindow
    @State private var game = GameSnapshot()
    @State private var appeared = false
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    var body: some View {
        VStack(spacing: 6) {
            ZStack {
                Circle().stroke(.white.opacity(0.18), lineWidth: 3)
                Circle().trim(from: 0, to: min(1, max(0, game.remaining / game.duration)))
                    .stroke(.white, style: StrokeStyle(lineWidth: 3, lineCap: .round)).rotationEffect(.degrees(-90))
                    .animation(.linear(duration: 0.1), value: game.remaining)
                Text(game.time).font(.system(size: 22, weight: .semibold)).monospacedDigit()
                    .contentTransition(.opacity)
                    .animation(.easeInOut(duration: 0.12), value: game.time)
                if game.checkpointFlag {
                    Image(systemName: "flag.fill").font(.caption).offset(y: -24)
                        .accessibilityLabel("체크포인트 저장")
                        .transition(.opacity)
                }
                if game.resting {
                    Image(systemName: "pause.fill").font(.caption).offset(y: 24)
                        .transition(.opacity.combined(with: .scale))
                }
            }.animation(.easeOut(duration: 0.18), value: game.checkpointFlag)
                .scaleEffect(game.resting && !reduceMotion ? 1.08 : 1)
                .animation(.easeInOut(duration: 0.25), value: game.resting)
                .frame(width: 116, height: 116).padding(36)
                .glassBackgroundEffect()
            Button {
                if DevelopmentPausePolicy.canPause(game.phase) { playedGameCommand(4) }
                else if !UserDefaults.standard.bool(forKey: "DYNO.Development.menuPresent") {
                    AppAudio.shared.playButton()
                    openWindow(id: "development-game-menu", value: "development-game-menu")
                }
            } label: {
                Label("일시정지", systemImage: "pause.fill").frame(maxWidth: .infinity).padding(.vertical, 10)
            }.buttonStyle(.plain).glassBackgroundEffect(in: .capsule)
                .disabled(!DevelopmentPausePolicy.canInteract(game.phase))
        }.foregroundStyle(.white).frame(width: 188)
            .opacity(DevelopmentPausePolicy.isVisible(game.phase, environmentReady: game.environmentReady) ? 1 : 0)
            .allowsHitTesting(DevelopmentPausePolicy.isVisible(game.phase, environmentReady: game.environmentReady))
            .animation(.easeInOut(duration: reduceMotion ? 0.12 : 0.25),
                       value: DevelopmentPausePolicy.isVisible(game.phase, environmentReady: game.environmentReady))
            .opacity(appeared ? 1 : 0)
            .onAppear { withAnimation(.easeInOut(duration: 0.25)) { appeared = true } }
            .persistentSystemOverlays(.visible)
            .modifier(DevelopmentLaunchRecovery(windowID: "development-pause"))
            .onReceive(gameClock) { _ in game = GameSnapshot() }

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
            if [2, 9, 7].contains(game.phase) {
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
                if game.phase == 1 { dismissWindow(id: "development-cue") }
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
    @AppStorage("DYNO.Development.musicVolume") private var music = 0.7
    @AppStorage("DYNO.Development.effectsVolume") private var effects = 0.8
    @AppStorage("DYNO.Development.cliffOpacity") private var cliffOpacity = 0.0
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
                    if game.phase == 2 { Text("시작까지").font(.system(size: 36, weight: .semibold)) }
                    Text(game.phase == 9 ? "시작!" : "\(game.countdown)")
                        .font(.system(size: 60, weight: .semibold))
                        .contentTransition(.opacity)
                        .animation(.easeInOut(duration: 0.18), value: game.countdown)
                }.accessibilityElement(children: .combine)
            } else if game.phase == 7 {
                Text(game.ending).font(.system(size: 54, weight: .semibold))
            } else if game.phase == 6 && !cuesOnly {
                ScrollView {
                VStack(spacing: 12) {
                    Text("일시정지").font(.title.bold()).padding(.bottom, 20)
                    action("이어하기", "play.fill", 3)
                    action("그만하기", "stop.fill", 5)
                    if game.ropePhase > 0 { action("체크포인트부터", "flag", 14) }
                    action("처음부터", "arrow.trianglehead.counterclockwise", 6)
                    Divider().padding(.vertical, 16)
                    if personalized {
#if DYNO_DEVELOPMENT_LAUNCHER
                        if syntheticExample { Text("더미 데이터 테스트 중").font(.caption).foregroundStyle(.orange) }
#endif
                        if !amplificationDisabledByTitle {
                            Toggle("움직임 증폭", isOn: $amplification)
                            Text(personalizedStatus).font(.caption).foregroundStyle(.secondary)
                        }
                        Text("보라색 A·B는 도전 홀드입니다. L·R은 권장 손이며, B를 잡으면 다음 구간으로 진행합니다.").font(.caption).foregroundStyle(.secondary)
                    }
                    volume("배경음", value: $music)
                    volume("효과음", value: $effects)
#if DEBUG
                    DisclosureGroup("환경 성능 비교") {
                        Toggle("잔디 끄기", isOn: $hideGrass)
                        Toggle("나무 끄기", isOn: $hideTrees)
                        Text("플레이 중 각 조합을 비교하세요. Unity Development Build에서는 Xcode 콘솔의 [ForestPerf] 로그로 측정할 수 있습니다.")
                            .font(.caption).foregroundStyle(.secondary)
                    }
#endif
                    VStack(spacing: 5) {
                        HStack {
                            Text("절벽 표시").font(.headline)
                            Slider(value: $cliffOpacity, in: 0...1, step: 0.05).tint(.white).accessibilityLabel("절벽 표시량")
                            Text("\(Int((cliffOpacity * 100).rounded()))%").monospacedDigit().frame(width: 48)
                        }
                        Text("0% 윤곽선 · 50% 반투명 · 100% 전체").font(.caption).foregroundStyle(.secondary)
                    }

#if targetEnvironment(simulator)
                    DisclosureGroup("개발용 종료 UI 확인") {
                        Button("완등 성공 표시 (모의)") { send(7) }
                        Button("시간 종료 표시 (모의)") { send(8) }
                    }.font(.footnote).padding(.top, 8)
#endif
                }.padding(28)
                }.frame(width: 520, height: 600)
                    .glassBackgroundEffect()
            } else if game.phase == 8 && !cuesOnly {
                GameResultsView(
                    summary: GameResultSummary(completed: game.completed, total: game.total,
                        remainingSeconds: game.remaining, didFinish: game.reason == 3, durationSeconds: game.duration),
                    sourceDescription: (game.simulated ? "모의 입력/종료" : "") + (measuredGame ? (bundledMeasurement ? "내장 측정 테스트 자료" : "") : ((game.simulated ? " · " : "") + (game.duration == 300 ? "개인화 부유섬 테스트" : "내장 양손 개인화 코스"))),
                    initialPoints: measuredGame ? GameResultMovement.initial : [], gamePoints: GameMovementCapture.shared.points) {
                    VStack(spacing: 8) {
                        HStack(spacing: 16) {
                            action("다시하기", "arrow.trianglehead.counterclockwise", 6)
                                .disabled(titleReturn.errorMessage != nil)
                            Button {
                                AppAudio.shared.playButton()
                                Task {
                                    let recovery = DevelopmentSessionRecovery.shared
                                    guard recovery.beginTransition() else { return }
                                    defer { recovery.endTransition() }
                                    await titleReturn.perform {
                                        recovery.gameEnded()
                                        for id in ["development-cue", "development-pause", "development-game-menu"] { dismissWindow(id: id) }
                                        await dismissSpace()
                                        openWindow(id: "rehab-settings", value: "rehab-settings")
                                    }
                                    if titleReturn.errorMessage != nil { await recovery.recoverToTitle() }
                                }
                            } label: {
                                Label("타이틀로", systemImage: "house.fill").font(.system(size: 19, weight: .bold))
                                    .frame(maxWidth: .infinity).padding(.vertical, 14)
                            }.buttonStyle(.bordered).buttonBorderShape(.capsule).disabled(pending || titleReturn.isPending)
                        }
                        if titleReturn.isPending { ProgressView("종료 확인 중…") }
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
