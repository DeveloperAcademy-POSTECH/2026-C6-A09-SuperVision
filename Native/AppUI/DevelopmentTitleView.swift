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
    @AppStorage("DYNO.Personalized.syntheticExample") private var syntheticExample = false
    @AppStorage("DYNO.Personalized.difficulty") private var difficulty = 0
    @AppStorage("DYNO.Personalized.fixture") private var fixture = 0
    @AppStorage("DYNO.Personalized.seed") private var coursePattern = 7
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
                VStack(spacing: personalized ? 14 : 20) {
                    Text(phase == 3 ? "DYNO · DEBUG" : "DYNO").font(.largeTitle.bold())
                    switch phase {
                    case 0:
                        Text(personalized ? "생성 코스 · 개인화 실험" : "개발용 시작 화면").foregroundStyle(.secondary)
                        Button("측정하러 가기") { AppAudio.shared.playButton(); measuring = true }.buttonStyle(.borderedProminent).disabled(opening)
                        Picker("개발용 잡기 방식", selection: $gripMode) {
                            Text("터치로 잡기").tag(0)
                            Text("주먹으로 잡기").tag(1)
                        }.pickerStyle(.segmented).disabled(pending || opening)
                        if personalized {
                            VStack(spacing: 12) {
                            VStack(alignment: .leading, spacing: 6) {
                                Text("코스 패턴").font(.caption).foregroundStyle(.secondary)
                                Picker("코스 패턴", selection: $coursePattern) {
                                    Text("1").tag(1); Text("2").tag(7); Text("3").tag(42)
                                    Text("4").tag(73); Text("5").tag(97)
                                }.pickerStyle(.segmented).disabled(opening || pending)
                            }
                            Picker("난이도", selection: $difficulty) {
                                Text("하 · 기본 산").tag(0)
                                Text("상 · 두 배 길이").tag(1)
                            }.pickerStyle(.segmented).disabled(opening || pending)
                            Toggle("더미 데이터로 테스트", isOn: $syntheticExample).disabled(opening || pending)
                            if syntheticExample {
                                Picker("테스트 범위", selection: $fixture) {
                                    Text("넓음").tag(0); Text("좁음").tag(1)
                                    Text("비대칭").tag(2); Text("자료 부족").tag(3)
                                }.disabled(opening || pending)
                            }
                            }
                        }
                        Button(opening ? "게임 공간 준비 중…" : (personalized ? "이 코스로 시작" : "바로 게임하러 가기")) { AppAudio.shared.playButton(); Task { await startGame() } }.disabled(pending || opening)
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        Text(personalized ? (syntheticExample ? "선택한 더미로 생성합니다. 실제 측정이 아닙니다. 시작 눈높이 40cm 아래를 고정 기준으로 사용합니다." : "기존 양손 측정 자료를 사용합니다. 현재 환측 한쪽만 측정한 자료는 연결할 수 없습니다.") : "바로 게임은 합성 측정 결과와 임시 코스를 사용합니다.")
                            .font(.footnote).foregroundStyle(.orange)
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
                        Text(personalized ? UserDefaults.standard.string(forKey: "DYNO.Personalized.status") ?? "양손 측정 자료를 재확인해 주세요." : "편안히 앉아 정면을 바라본 뒤 다시 시작해 주세요.").font(.footnote)
                        Button("타이틀로") { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                    }
                }
                .padding(30)
                .frame(width: personalized ? 600 : 540, height: personalized ? 620 : 380)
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
