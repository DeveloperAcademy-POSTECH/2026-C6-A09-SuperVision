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
import ARKit

// A single development entry point. Measurement implementation remains owned by ReachMeasure.
struct DevelopmentTitleView: View {
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @Environment(\.openImmersiveSpace) private var openSpace
    @AppStorage("DYNO.Development.gripMode") private var gripMode = 0
    @AppStorage("DYNO.Development.recoveryMessage") private var recoveryMessage = ""
    @ObservedObject private var recovery = DevelopmentSessionRecovery.shared
    @State private var longReach = false
    @State private var phase = 0
    @State private var gameSessionPresent = false
    @State private var pending = false
    @State private var opening = false
    @State private var showSplash = true
    @State private var launchError: String?
    private let clock = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()

    private var hiddenForGame: Bool { gameSessionPresent && !recovery.suspended }

    var body: some View {
        Group {
            if hiddenForGame {
                Color.clear.frame(width: 540, height: 380)
            } else if recovery.suspended {
                retainedGamePanel
            } else if showSplash {
                DynoSplashView()
                    .transition(.opacity)
            } else {
                VStack(spacing: 20) {
                    Text("DYNO").font(.largeTitle.bold())
                    switch phase {
                    case 0:
                        Text("편안히 정면을 보고 리치를 선택하세요.")
                        HStack(spacing: 16) {
                            reachButton("짧은 리치", value: false)
                            reachButton("긴 리치", value: true)
                        }
                        .disabled(opening)
                        Button("게임 시작") { Task { await startGame() } }
                            .buttonStyle(.borderedProminent).disabled(pending || opening)
                        if let launchError { Text(launchError).foregroundStyle(.red).font(.footnote) }
                        if !recoveryMessage.isEmpty {
                            Text(recoveryMessage).font(.footnote).foregroundStyle(.secondary)
                        }
                    default:
                        Text("코스 준비에 실패했어요").foregroundStyle(.red)
                        Text(UserDefaults.standard.string(forKey: "DYNO.Personalized.status") ?? "편안히 앉아 정면을 바라본 뒤 다시 시작해 주세요.").font(.footnote)
                        Button("타이틀로") { AppAudio.shared.playButton(); Task { await returnToTitle() } }.disabled(pending)
                    }
                }
                .padding(30)
                .frame(width: 540, height: 380)
                .glassBackgroundEffect()
            }
        }
        .allowsHitTesting(!hiddenForGame)
        .persistentSystemOverlays(hiddenForGame ? .hidden : .visible)
        .modifier(DevelopmentLaunchRecovery(isTitle: true))
        .task {
            try? await Task.sleep(for: .milliseconds(1400))
            guard !Task.isCancelled else { return }
            withAnimation(.easeOut(duration: 0.35)) { showSplash = false }
        }
        .onReceive(clock) { _ in
            guard !opening else { return }
            let defaults = UserDefaults.standard
            let published = defaults.double(forKey: "DYNO.Development.updatedAt")
            let current = defaults.integer(forKey: "DYNO.Development.phase")
            gameSessionPresent = !defaults.bool(forKey: "DYNO.Development.nativeRecovery") && DevelopmentSessionPolicy.isGame(current)
            let spaceConnected = UIApplication.shared.connectedScenes.contains {
                $0.session.role.rawValue == "CPSceneSessionRoleImmersiveSpaceApplication" &&
                ($0.activationState == .foregroundActive || $0.activationState == .foregroundInactive)
            }
            phase = !defaults.bool(forKey: "DYNO.Development.nativeRecovery") && Date().timeIntervalSince1970 - published < 1 && (current == 0 || current == 4 || spaceConnected) ? current : 0
            pending = defaults.object(forKey: "DYNO.Development.command") != nil
        }
    }
    private func reachButton(_ title: String, value: Bool) -> some View {
        Button {
            longReach = value
        } label: {
            Label(title, systemImage: longReach == value ? "checkmark.circle.fill" : "circle")
                .frame(minWidth: 140, minHeight: 48)
                .contentShape(Rectangle())
        }
        .buttonStyle(.bordered)
        .accessibilityAddTraits(longReach == value ? .isSelected : [])
    }

    private var retainedGamePanel: some View {
        VStack(spacing: 20) {
            Text(recovery.suspendedPhase == 8 ? "게임 결과가 남아 있어요" : "게임이 일시정지되었어요").font(.title.bold())
            Text("진행한 코스와 남은 시간을 보관하고 있어요.").foregroundStyle(.secondary)
            if recovery.suspendedPhase != 8 {
                Text(String(format: "남은 시간 %d:%02d", recovery.retainedSeconds / 60, recovery.retainedSeconds % 60))
                    .monospacedDigit()
            }
            if recovery.resuming {
                ProgressView("게임 공간과 추적을 준비하고 있어요…")
            }
            Button(recovery.suspendedPhase == 8 ? "결과로 돌아가기" : "이어서 플레이") {
                AppAudio.shared.playButton()
                Task { await recovery.resumeRetained { await openSpace(id: "CompositorSpace") } }
            }.buttonStyle(.borderedProminent).disabled(recovery.resuming)
            Button("타이틀로 돌아가기") {
                AppAudio.shared.playButton()
                Task { await recovery.recoverToTitle() }
            }.disabled(recovery.resuming)
            if let error = recovery.resumeError { Text(error).font(.footnote).foregroundStyle(.secondary) }
        }.padding(30).frame(width: 540, height: 380).glassBackgroundEffect()
    }
    @MainActor private func startGame() async {
        guard !opening && !pending else { return }
        gripMode = 0
        opening = true; launchError = nil
        defer { opening = false }
        #if !targetEnvironment(simulator)
        let permission = await ARKitSession().requestAuthorization(for: [.handTracking])
        guard permission[.handTracking] == .allowed else {
            launchError = "손 추적을 허용해야 등반할 수 있어요. 설정의 개인정보 보호 및 보안에서 DYNO Floating Demo의 손 추적을 켜 주세요."
            return
        }
        #endif
        launchError = await openClimbingGame(result: nil, directCommand: longReach ? 15 : 12, openSpace: openSpace, dismissSpace: dismissSpace)
    }
    @MainActor private func returnToTitle() async {
        guard !opening else { return }
        let recovery = DevelopmentSessionRecovery.shared
        guard recovery.beginTransition() else { return }
        defer { recovery.endTransition() }
        opening = true
        await prepareDevelopmentReturnToTitle()
        await dismissSpace()
        ReachMeasurementImmersion.setMeasuring(false)
        UserDefaults.standard.removeObject(forKey: "DYNO.Development.command")
        phase = 0; pending = false; opening = false
        recovery.gameEnded()
    }

}

// Both title and measurement results enter the same mixed Unity game space.
@MainActor func openClimbingGame(result: ReachWorkspaceResult?, directCommand: Int = 1, openSpace: OpenImmersiveSpaceAction,
                                 dismissSpace: DismissImmersiveSpaceAction, didDismiss: (() -> Void)? = nil) async -> String? {
    let defaults = UserDefaults.standard
    let recovery = DevelopmentSessionRecovery.shared
    guard recovery.beginTransition() else { return "게임 공간 전환이 진행 중이에요. 잠시 후 다시 시도해 주세요." }
    defer { recovery.endTransition() }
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
               defaults.object(forKey: "DYNO.Development.recoveryCleanup") == nil,
               let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data), frame.immersiveReady, frame.headValid {
                ReachUnityTransport.configure(right: right, running: true)
                recovery.gameRequested()
                defaults.set(result != nil, forKey: "DYNO.Development.measuredGame")
                sentAt = Date()
                defaults.set(result == nil ? directCommand : (right ? 10 : 9), forKey: "DYNO.Development.command")
                // The title follows Unity phases directly. Keep measured results open until Unity accepts them.
                if result == nil { return nil }
            }
        }
        try? await Task.sleep(for: .milliseconds(50))
    }
    await prepareDevelopmentReturnToTitle()
    await dismissSpace()
    recovery.gameEnded()
    return "게임 공간을 준비하지 못했어요. 앉은 자리에서 정면을 보고 다시 시도해 주세요."
}
