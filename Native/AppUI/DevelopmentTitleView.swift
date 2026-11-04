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
                        Text("개발용 시작 화면").foregroundStyle(.secondary)
                        Button("측정하러 가기") { AppAudio.shared.playButton(); measuring = true }.buttonStyle(.borderedProminent).disabled(opening)
                        Picker("개발용 잡기 방식", selection: $gripMode) {
                            Text("터치로 잡기").tag(0)
                            Text("주먹으로 잡기").tag(1)
                        }.pickerStyle(.segmented).disabled(pending || opening)
                        Button(opening ? "게임 공간 준비 중…" : "바로 게임하러 가기") { AppAudio.shared.playButton(); Task { await startGame() } }.disabled(pending || opening)
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        Text("바로 게임은 합성 측정 결과와 임시 코스를 사용합니다.")
                            .font(.footnote).foregroundStyle(.orange)
                    case 1:
                        ProgressView("정면을 보고 잠시 기다려 주세요")
                    case 5:
                        ProgressView("게임 공간으로 전환 중")
                    case 2, 6, 7, 8, 9:
                        EmptyView()
                    case 3:
                        Text(UserDefaults.standard.bool(forKey: "DYNO.Development.measuredGame") ? "마비측 측정 결과 사용" : "모의 데이터 · 임시 코스").foregroundStyle(.orange)
                        Button("타이틀로") { Task { await returnToTitle() } }.disabled(pending)
                        Button("창 닫기") { dismissWindow(id: "rehab-settings") }
                    default:
                        Text("코스 준비에 실패했어요").foregroundStyle(.red)
                        Text("편안히 앉아 정면을 바라본 뒤 다시 시작해 주세요.").font(.footnote)
                        Button("타이틀로") { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                    }
                }
                .padding(30)
                .frame(width: 540, height: 380)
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
        launchError = await openClimbingGame(result: nil, openSpace: openSpace, dismissSpace: dismissSpace)
    }
    @MainActor private func returnToTitle() async {
        guard !opening else { return }
        opening = true
        await prepareDevelopmentReturnToTitle()
        await dismissSpace()
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.command")
        phase = 0; pending = false; opening = false
    }

}

// Both title and measurement results enter the same Unity course in full immersion.
@MainActor func openClimbingGame(result: ReachWorkspaceResult?, openSpace: OpenImmersiveSpaceAction,
                                 dismissSpace: DismissImmersiveSpaceAction, didDismiss: (() -> Void)? = nil) async -> String? {
    let defaults = UserDefaults.standard
    let right = result?.affectedSide != .left
    if let result {
        guard result.workflowStatus == "completed", !result.isSynthetic,
              result.measurementProtocol == .affectedThreePlaneV1, let frame = result.frame,
              let arm = result.arm(right ? .right : .left), arm.workflowStatus == "completed",
              arm.workspace?.frameID == frame.id else { return "완료된 마비측 측정 결과를 확인할 수 없어요." }
        do {
            try MeasuredClimbInput.select(hand: right ? "right" : "left", frameID: frame.id, boundary: arm.boundaryModel)
        } catch { return "측정 결과를 게임으로 전달하지 못했어요." }
    }

    await prepareDevelopmentReturnToTitle()
    await dismissSpace()
    didDismiss?()
    ReachMeasurementImmersion.setMeasuring(false)
    switch await openSpace(id: "CompositorSpace") {
    case .opened: break
    case .userCancelled: return "게임 공간 열기를 취소했어요. 다시 시작할 수 있어요."
    default: return "게임 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시도해 주세요."
    }
    let openedAt = CACurrentMediaTime()
    var sentAt: Date?
    while !Task.isCancelled && CACurrentMediaTime() < openedAt + (sentAt == nil ? 8 : 32) {
        if let sentAt {
            if defaults.double(forKey: "DYNO.Development.updatedAt") >= sentAt.timeIntervalSince1970 {
                let phase = defaults.integer(forKey: "DYNO.Development.phase")
                if [2, 3, 5, 9].contains(phase) { return nil }
                if phase == 4 { break }
            }
        } else {
            let (data, received) = ReachUnityTransport.readSensors()
            if received > openedAt && CACurrentMediaTime() - openedAt > 0.2 && CACurrentMediaTime() - received < 0.25,
               let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data), frame.immersiveReady, frame.headValid {
                ReachUnityTransport.configure(right: right, running: true)
                defaults.set(result != nil, forKey: "DYNO.Development.measuredGame")
                sentAt = Date()
                defaults.set(result == nil ? 1 : (right ? 10 : 9), forKey: "DYNO.Development.command")
            }
        }
        try? await Task.sleep(for: .milliseconds(50))
    }
    await prepareDevelopmentReturnToTitle()
    await dismissSpace()
    return "게임 공간을 준비하지 못했어요. 앉은 자리에서 정면을 보고 다시 시도해 주세요."
}
