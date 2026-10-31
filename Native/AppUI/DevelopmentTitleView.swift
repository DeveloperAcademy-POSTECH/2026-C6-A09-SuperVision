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
    @State private var measuring = false
    @State private var phase = 0
    @State private var countdown = 0
    @State private var pending = false
    @State private var opening = false
    @State private var launchError: String?
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()

    var body: some View {
        Group {
            if measuring {
                ReachUnityRootView(onReturnToTitle: { measuring = false })
            } else {
                VStack(spacing: 20) {
                    Text(phase == 3 ? "DYNO · DEBUG" : "DYNO").font(.largeTitle.bold())
                    switch phase {
                    case 0:
                        Text("개발용 시작 화면").foregroundStyle(.secondary)
                        Button("측정하러 가기") { measuring = true }.buttonStyle(.borderedProminent).disabled(opening)
                        Picker("개발용 잡기 방식", selection: $gripMode) {
                            Text("터치로 잡기").tag(0)
                            Text("주먹으로 잡기").tag(1)
                        }.pickerStyle(.segmented).disabled(pending || opening)
                        Button(opening ? "게임 공간 준비 중…" : "바로 게임하러 가기") { Task { await startGame() } }.disabled(pending || opening)
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        Text("바로 게임은 합성 측정 결과와 임시 코스를 사용합니다.")
                            .font(.footnote).foregroundStyle(.orange)
                    case 1:
                        ProgressView("코스 준비 중")
                    case 5:
                        ProgressView("게임 공간으로 전환 중")
                    case 2:
                        EmptyView()
                    case 6:
                        Text(phase == 7 ? "구간 완료" : "일시정지").font(.title.bold())
                        Button("계속하기") { send(3); dismissWindow(id: "rehab-settings") }.buttonStyle(.borderedProminent)
                        Button("타이틀로") { Task { await returnToTitle() } }.disabled(pending)
                    case 7:
                        Text("구간 완료").font(.title.bold())
                        Button("타이틀로") { Task { await returnToTitle() } }.disabled(pending)
                    case 3:
                        Text("모의 데이터 · 임시 코스").foregroundStyle(.orange)
                        Button("타이틀로") { Task { await returnToTitle() } }.disabled(pending)
                        Button("창 닫기") { dismissWindow(id: "rehab-settings") }
                    default:
                        Text("코스 준비에 실패했어요").foregroundStyle(.red)
                        Text("측정 결과 형식과 개발용 입력 연결을 확인해 주세요.").font(.footnote)
                        Button("타이틀로") { Task { await returnToTitle() } }.disabled(pending)
                    }
                }.padding(30).frame(width: 540, height: 380)
            }
        }
        .onChange(of: phase) { _, value in
            if value == 5 || value == 2 || value == 3 { dismissWindow(id: "rehab-settings") }
        }
        .onDisappear {
            if phase == 6 && !opening && !pending { send(3) }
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
        send(2)
        ReachUnityTransport.configure(right: true, running: false)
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
                   let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data), frame.immersiveReady {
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
        send(2)
        ReachUnityTransport.configure(right: true, running: false)
        await dismissSpace()
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.command")
        phase = 0; pending = false; opening = false
    }

    private func send(_ command: Int) {
        pending = true
        UserDefaults.standard.set(command, forKey: "DYNO.Development.command")
    }
}

// The same small system window expands into the pause menu.
struct DevelopmentPausePanel: View {
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.openWindow) private var openWindow
    @State private var phase = 3
    @State private var returning = false
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()

    var body: some View {
        Group {
            if phase == 6 || phase == 7 {
                VStack(spacing: 20) {
                    Text(phase == 7 ? "구간 완료" : "일시정지").font(.title.bold())
                    if phase != 7 { Button("계속하기") { send(3) }.buttonStyle(.borderedProminent) }
                    Button("타이틀로") {
                        returning = true
                        send(2)
                        Task { await dismissSpace(); openWindow(id: "rehab-settings") }
                    }
                }.padding(30).frame(width: 360, height: 240).glassBackgroundEffect()
            } else {
                Button { send(4) } label: {
                    Image(systemName: "pause.fill")
                        .font(.system(size: 28, weight: .semibold))
                        .frame(width: 72, height: 72)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("일시정지")
                .frame(width: 96, height: 96)
                .glassBackgroundEffect()
            }
        }
        // Keep both the button and its menu in the same lower-right area.
        .frame(width: 720, height: 480, alignment: .bottomTrailing)
        .onReceive(clock) { _ in phase = UserDefaults.standard.integer(forKey: "DYNO.Development.phase") }
        .onAppear { UserDefaults.standard.set(true, forKey: "DYNO.Development.panelVisible") }
        .onDisappear {
            UserDefaults.standard.set(false, forKey: "DYNO.Development.panelVisible")
            if phase == 6 && !returning { send(3) }
        }
    }
    private func send(_ command: Int) {
        UserDefaults.standard.set(command, forKey: "DYNO.Development.command")
    }
}
