//
//  DevelopmentTitleView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/30/26.
//

import SwiftUI
import Combine
import QuartzCore
import UnityFramework
import UIKit

// A single development entry point. Measurement implementation remains owned by ReachMeasure.
struct DevelopmentTitleView: View {
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.openImmersiveSpace) private var openSpace
    @Environment(\.dismissWindow) private var dismissWindow
    @AppStorage("DYNO.Development.gripMode") private var gripMode = 0
    @AppStorage("DYNO.Personalized.chestDrop") private var chestDrop = 0.4
    @AppStorage("DYNO.Personalized.syntheticExample") private var syntheticExample = false
    @State private var referenceConfirmed = false
    private var personalized: Bool { Bundle.main.object(forInfoDictionaryKey: "PersonalizedCourseExperiment") as? Bool == true }
    @State private var measuring = false
    @State private var phase = 0
    @State private var countdown = 0
    @State private var pending = false
    @State private var opening = false
    @State private var showSplash = true
    @State private var launchError: String?
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()

    var body: some View {
        Group {
            if showSplash {
                DynoSplashView()
                    .transition(.opacity)
            } else if measuring {
                ReachUnityRootView(onReturnToTitle: { measuring = false })
            } else {
                VStack(spacing: 20) {
                    Text(phase == 3 ? "DYNO · DEBUG" : "DYNO").font(.largeTitle.bold())
                    switch phase {
                    case 0:
                        Text(personalized ? "개인화 A/B 실험" : "개발용 시작 화면").foregroundStyle(.secondary)
                        Button("측정하러 가기") { AppAudio.shared.playButton(); measuring = true }.buttonStyle(.borderedProminent).disabled(opening)
                        Picker("개발용 잡기 방식", selection: $gripMode) {
                            Text("터치로 잡기").tag(0)
                            Text("주먹으로 잡기").tag(1)
                        }.pickerStyle(.segmented).disabled(pending || opening)
                        if personalized { Toggle("더미 데이터로 테스트", isOn: $syntheticExample).disabled(opening || pending) }
                        Button(opening ? "게임 공간 준비 중…" : "바로 게임하러 가기") { AppAudio.shared.playButton(); Task { await startGame() } }.disabled(pending || opening)
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        Text(personalized ? (syntheticExample ? "예제 범위로 홀드를 배치합니다. 실제 측정 결과가 아닙니다." : "저장된 양손 측정으로 코스를 만듭니다. 자료가 부족하면 재확인합니다.") : "바로 게임은 합성 측정 결과와 임시 코스를 사용합니다.")
                            .font(.footnote).foregroundStyle(.orange)
                    case 10:
                        Text("명치 높이 맞추기").font(.title2)
                        Text("정면을 보고 앉은 자세를 유지하며, 앞쪽의 파란 선을 명치 높이에 맞춰 주세요.").font(.callout)
                        Slider(value: $chestDrop, in: 0.15...0.65, step: 0.01).accessibilityLabel("명치 기준선 높이")
                        Text("눈 아래 \(Int((chestDrop * 100).rounded()))cm").monospacedDigit()
                        Toggle(syntheticExample ? "편안히 앉아 정면을 보고 있습니다" : "측정할 때와 같은 앉은 자세와 정면 방향입니다", isOn: $referenceConfirmed)
                        Button("이 높이로 시작") { send(9) }.disabled(!referenceConfirmed || pending)
                        Button("취소") { Task { await returnToTitle() } }
                    case 1:
                        ProgressView("정면을 보고 잠시 기다려 주세요")
                    case 5:
                        ProgressView("게임 공간으로 전환 중")
                    case 2, 6, 7, 8, 9:
                        EmptyView()
                    case 3:
                        Text("모의 데이터 · 임시 코스").foregroundStyle(.orange)
                        Button("타이틀로") { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                        Button("창 닫기") { AppAudio.shared.playButton(); dismissWindow(id: "rehab-settings") }
                    default:
                        Text("코스 준비에 실패했어요").foregroundStyle(.red)
                        Text(personalized ? UserDefaults.standard.string(forKey: "DYNO.Personalized.status") ?? "양손 측정과 기준 높이를 재확인해 주세요." : "편안히 앉아 정면을 바라본 뒤 다시 시작해 주세요.").font(.footnote)
                        Button("타이틀로") { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                    }
                }
                .padding(30)
                .frame(width: 540, height: phase == 10 ? 470 : 380)
                .glassBackgroundEffect()
            }
        }
        .modifier(DevelopmentLaunchRecovery(isTitle: true))
        .task {
            try? await Task.sleep(for: .milliseconds(1400))
            guard !Task.isCancelled else { return }
            withAnimation(.easeOut(duration: 0.35)) { showSplash = false }
        }
        .onChange(of: phase) { _, value in
            if value == 10 { referenceConfirmed = false }
            if value == 5 || value == 2 || value == 3 { dismissWindow(id: "rehab-settings") }
        }
        .onDisappear {
            // Window transitions do not resume a paused game.
        }
        .onReceive(clock) { _ in
            guard !opening else { return }
            let defaults = UserDefaults.standard
            let published = defaults.double(forKey: "DYNO.Development.updatedAt")
            let current = defaults.integer(forKey: "DYNO.Development.phase")
            let spaceConnected = UIApplication.shared.connectedScenes.contains {
                $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" && $0.activationState != .unattached
            }
            phase = Date().timeIntervalSince1970 - published < 1 && (current == 0 || current == 4 || spaceConnected) ? current : 0
            countdown = defaults.integer(forKey: "DYNO.Development.countdown")
            pending = defaults.object(forKey: "DYNO.Development.command") != nil
        }
    }
    @MainActor private func startGame() async {
        guard !opening && !pending else { return }
        opening = true; launchError = nil
        defer { opening = false }
        // A ready sensor packet does not prove that the requested full space is visible.
        // Always perform a deliberate space transition, including after measurement or re-entry.
        await prepareDevelopmentReturnToTitle()
        await dismissSpace()
        ReachMeasurementImmersion.setMeasuring(false)
        switch await openSpace(id: "CompositorSpace") {
        case .opened:
            let openedAt = CACurrentMediaTime()
            let deadline = openedAt + 8
            while CACurrentMediaTime() < deadline {
                if Task.isCancelled { await dismissSpace(); return }
                let (data, received) = ReachUnityTransport.readSensors()
                if received > openedAt && CACurrentMediaTime() - openedAt > 0.2 && CACurrentMediaTime() - received < 0.25,
                   let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data), frame.immersiveReady, frame.headValid {
                    ReachUnityTransport.configure(right: true, running: true)
                    send(1); return
                }
                try? await Task.sleep(for: .milliseconds(50))
            }
            launchError = "게임 공간 준비가 늦어지고 있어요. 다시 시도해 주세요."
            await dismissSpace()
        case .userCancelled: launchError = "공간 열기를 취소했어요. 다시 시도할 수 있어요."
        case .error: launchError = "게임 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시도해 주세요."
        @unknown default: launchError = "게임 공간 상태를 확인하지 못했어요."
        }
    }
    @MainActor private func returnToTitle() async {
        guard !opening else { return }
        opening = true
        await prepareDevelopmentReturnToTitle()
        await dismissSpace()
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.command")
        phase = 0; pending = false; opening = false
    }

    private func send(_ command: Int) {
        pending = true
        UserDefaults.standard.set(command, forKey: "DYNO.Development.command")
    }
}
