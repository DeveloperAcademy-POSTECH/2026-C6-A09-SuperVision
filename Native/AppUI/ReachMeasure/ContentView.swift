import SwiftUI
import UnityFramework
import QuartzCore

struct ContentView: View {
    var onReturnToTitle: (() -> Void)? = nil
    var onRetryGame: (() -> Void)? = nil
    @Environment(ReachSession.self) private var session
    @Environment(ReachMeasurementCoordinator.self) private var measurement
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.openImmersiveSpace) private var openSpace
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @State private var review = ReachPathReview.shared
    @Environment(\.scenePhase) private var scenePhase
    @State private var startedEntryID: UUID?
    @State private var purposeCountdownEntryID: UUID?
    @State private var purposeCountdown = ReachIntroductionCountdown()
    @State private var openingGame = false
    @State private var gameLaunchProgress: String?
    @State private var gameLaunchError: String?

    private var showsMeasurementPurpose: Bool {
        (session.phase == .welcome || session.phase == .setup) && startedEntryID != measurement.entryRequestID
    }

    private var showsBilateralCheck: Bool {
        measurement.protocolStage == .recognitionComplete && measurement.bilateralReachCaptured
    }

    private var showsOnboarding: Bool {
        session.phase == .welcome || session.phase == .setup ||
        (measurement.protocolStage != .affected && session.active)
    }

    private var showsSpatialGuidance: Bool {
        session.active && session.spatialGuidanceRequested
    }

    private var showsAffectedResult: Bool {
        guard session.phase == .completed, let record = measurement.record,
              record.measurementProtocol?.isMeasuredGameProtocol == true else { return false }
        if record.measurementProtocol == .bilateralContinuousV1 { return record.requiredArmsCompleted }
        return session.report?.completed == true || measurement.result?.workflowStatus == "completed"
    }

    private var hidesCompletedMeasurement: Bool {
        guard measurement.isCompletingLiveBilateralMeasurement, measurement.automaticGameLaunchError == nil else { return false }
        if case .failed = measurement.storageState { return false }
        return true
    }

    var body: some View {
        Group {
            if hidesCompletedMeasurement {
                EmptyView()
            } else if showsAffectedResult {
                results
            } else if showsOnboarding {
                Group {
                    if showsMeasurementPurpose {
                        measurementPurpose
                            .frame(width: 750, height: 660)
                            .id(measurement.entryRequestID)
                    } else if measurement.protocolStage != .affected && session.active {
                        bothHandsRecognition.frame(width: 750, height: 660)
                    } else {
                        setup.frame(width: 750, height: 660)
                    }
                }
            } else if showsSpatialGuidance {
                Color.clear.frame(width: 750, height: 660)
            } else if session.active {
                movementWindow
                    .frame(width: 500, height: 250)
            } else {
                measurementWindow
            }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if !showsOnboarding && !session.active && !showsAffectedResult { footer }
        }
        .accessibilityIdentifier("reach.window")
        .foregroundStyle(ReachTheme.ink)
        .preferredColorScheme(.dark)
        .background(Color.clear)
        .glassBackgroundEffect(displayMode: hidesCompletedMeasurement ? .never : .always)
        .opacity(showsSpatialGuidance ? 0 : 1)
        .allowsHitTesting(!showsSpatialGuidance)
        .accessibilityHidden(showsSpatialGuidance)
        .task(id: measurement.entryRequestID) {
            #if DEBUG
            // Explicit opt-in for repeatable simulator QA; never enabled by default.
            if ProcessInfo.processInfo.arguments.contains("--demo"), session.phase == .welcome {
                try? await Task.sleep(for: .milliseconds(700))
                guard !Task.isCancelled else { return }
                await start(demo: true)
            }
            #endif
        }
    }

    private var measurementWindow: some View {
        ScrollView {
            VStack(spacing: 24) {
                if session.isDemo {
                    Text(DynoLanguage.localized("시뮬레이션 · 실제 환자 측정이 아닙니다")).font(.caption).foregroundStyle(ReachTheme.amber)
                }
                switch session.phase {
                case .welcome, .setup: setup
                case .completed:
                    if measurement.record?.measurementProtocol == .unaffectedForwardKinematicsV1 { unaffectedSummary } else { results }
                case .failed: failure
                default: EmptyView()
                }
            }
            .padding(.horizontal, 30).padding(.top, 32).padding(.bottom, 20)
            .frame(maxWidth: 820).frame(maxWidth: .infinity)
        }
    }

    private var measurementPurpose: some View {
        VStack(spacing: 0) {
            Text(DynoLanguage.localized("홀드를 배치하기 위해\n팔을 뻗을 수 있는 범위를 측정하겠습니다."))
                .font(.system(size: 28, weight: .bold))
                .multilineTextAlignment(.center)
                .frame(height: 82)
                .accessibilityAddTraits(.isHeader)
            Spacer()
            Image("ReachMeasurementPurpose")
                .resizable().scaledToFit().frame(width: 400, height: 342.119)
                .accessibilityHidden(true)
            Spacer()
            HStack(spacing: 8) {
                ProgressView().accessibilityHidden(true)
                Text(DynoLanguage.formatted("%1$@초 뒤 측정 시작", String(purposeCountdown.secondsRemaining)))
            }
            .font(.body)
            .accessibilityIdentifier("reach.measurement-countdown")
        }
        .padding(.horizontal, 40).padding(.vertical, 36)
        .accessibilityIdentifier("reach.measurement-purpose")
        .task(id: scenePhase) {
            let entryID = measurement.entryRequestID
            if purposeCountdownEntryID != entryID {
                purposeCountdownEntryID = entryID
                purposeCountdown = ReachIntroductionCountdown()
            }
            guard scenePhase == .active else {
                ReachGuidanceVoice.shared.pauseWindowCue(.purpose)
                return
            }
            ReachGuidanceVoice.shared.playWindowCue(.purpose, id: entryID.uuidString)
            let clock = ContinuousClock()
            var previous = clock.now
            while !Task.isCancelled && showsMeasurementPurpose && measurement.entryRequestID == entryID {
                do { try await Task.sleep(for: .milliseconds(100)) } catch { return }
                guard !Task.isCancelled, showsMeasurementPurpose, measurement.entryRequestID == entryID else { return }
                let now = clock.now
                let duration = (now - previous).components
                previous = now
                let seconds = Double(duration.seconds) + Double(duration.attoseconds) / 1e18
                if purposeCountdown.advance(seconds: seconds, active: true, ready: true) {
                    // Changing the entry view cancels its countdown task.
                    Task { await start(demo: false) }
                    return
                }
            }
        }
        .onDisappear { ReachGuidanceVoice.shared.stopWindowCue(.purpose) }
    }

    private var bothHandsRecognition: some View {
        ZStack {
            if showsBilateralCheck {
                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 50))
                    .foregroundStyle(Color("ReachGuideLime"))
                    .accessibilityLabel(DynoLanguage.localized("양팔 인식 완료"))
                    .accessibilityIdentifier("reach.both-hands-complete")
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .task(id: scenePhase) {
                        guard scenePhase == .active, let id = measurement.record?.attemptID else { return }
                        let voice = ReachGuidanceVoice.shared
                        voice.playWindowCue(.bothHands, id: id)
                        while voice.isPlayingWindowCue(.bothHands) {
                            do { try await Task.sleep(for: .milliseconds(50)) } catch { return }
                        }
                        guard !Task.isCancelled, scenePhase == .active, showsBilateralCheck,
                              measurement.record?.attemptID == id else { return }
                        ReachRecognitionSound.shared.playOnce(id: id)
                        do { try await Task.sleep(for: .milliseconds(650)) } catch { return }
                        guard !Task.isCancelled, scenePhase == .active, showsBilateralCheck, measurement.record?.attemptID == id else { return }
                        measurement.startContinuousMeasurement()
                    }
            } else if measurement.protocolStage == .recognitionComplete {
                if case .failed = measurement.storageState {
                    storageStatus
                }
            } else {
                VStack(spacing: 0) {
                    Text(DynoLanguage.localized("양 팔을 앞으로 뻗어주세요."))
                        .font(.system(size: 24, weight: .bold))
                        .multilineTextAlignment(.center)
                        .frame(height: 82)
                        .accessibilityAddTraits(.isHeader)
                    Spacer()
                    recognitionHands
                    Spacer()
                }
                .padding(.horizontal, 40).padding(.vertical, 36)
            }
        }
        .accessibilityIdentifier("reach.both-hands")
        .task(id: scenePhase) {
            guard scenePhase == .active else {
                ReachGuidanceVoice.shared.pauseWindowCue(.bothHands)
                return
            }
            guard let id = measurement.record?.attemptID else { return }
            ReachGuidanceVoice.shared.playWindowCue(.bothHands, id: id)
        }
        .onDisappear { ReachGuidanceVoice.shared.stopWindowCue(.bothHands) }
    }

    private var recognitionHands: some View {
        let left = measurement.handIsValid(.left)
        let right = measurement.handIsValid(.right)
        return Image("ReachBilateralHandsWaiting")
            .resizable().scaledToFit().frame(width: 518.333, height: 282.982)
            .overlay {
                if left || right {
                    Image("ReachBilateralHandsActive").resizable().scaledToFit()
                        .mask(alignment: left ? .leading : .trailing) {
                            GeometryReader { geometry in
                                Rectangle()
                                    .frame(width: geometry.size.width * (left && right ? 1 : 0.5))
                                    .frame(maxWidth: .infinity, alignment: left ? .leading : .trailing)
                            }
                        }
                }
            }
            .accessibilityLabel(DynoLanguage.localized("양팔 인식 상태"))
            .accessibilityValue(DynoLanguage.formatted("왼손: %1$@, 오른손: %2$@",
                DynoLanguage.localized(left ? "인식됨" : "대기"), DynoLanguage.localized(right ? "인식됨" : "대기")))
    }

    private var setup: some View {
        VStack(spacing: 24) {
            Text(DynoLanguage.localized("양팔을 앞으로 뻗어주세요.")).font(.system(size:28,weight:.bold))
            if measurement.hasUnsavedData {
                if measurement.canRetrySave {
                    Text(measurement.storageMessage).font(.callout)
                    Button(DynoLanguage.localized("저장 후 다시 시작")) {
                        Task {
                            if case .success = await measurement.retrySave() { await start(demo: session.isDemo) }
                        }
                    }
                } else {
                    ProgressView(DynoLanguage.localized("이전 측정 기록을 저장하고 있어요"))
                }
            } else if let error = session.errorMessage {
                Text(error).font(.callout)
                Button(DynoLanguage.localized("다시 시도")) { Task { await start(demo: session.isDemo) } }
            } else {
                ProgressView(session.isOpening ? DynoLanguage.localized("측정 공간을 준비하고 있어요") : DynoLanguage.localized("손 인식을 준비하고 있어요"))
            }
        }.frame(maxWidth:.infinity,maxHeight:.infinity)
    }

    private var displayedMovementInstruction: String {
        if session.isUserPaused { return DynoLanguage.localized("일시정지") }
        if session.isAnnouncingSweepRetry { return ReachGuidanceCopy.sweepRetry }
        if session.showsMovementCompletionCheck || session.showsStartRecognitionCheck { return "✓" }
        if session.isAnnouncingMovement {
            return session.pendingMovementTrackingHint ?? ReachGuidanceCopy.moveWithinComfort
        }
        if session.isGuidingReturn && session.showsReturnReminder { return ReachGuidanceCopy.returnReminder }
        if session.phase == .calibrating, let hint = session.visiblePreparationHint { return hint }
        if session.showHandRecovery { return DynoLanguage.localized("측정하는 손을 다시 보여주세요") }
        if session.phase == .measuring { return session.isSweepGuideMoving ? ReachGuidanceCopy.moveWithinComfort : "" }
        return ReachGuidanceCopy.placeHand(session.hand)
    }

    private var movementWindow: some View {
        ZStack(alignment: .top) {
            let checked = session.showsMovementCompletionCheck || session.showsStartRecognitionCheck
            ReachPanelProgressFill(progress: session.progressForSpatialBackdrop)
            Text(session.hand.title)
                .font(.system(size: 17, weight: .semibold))
                .padding(.horizontal, 16).padding(.vertical, 6)
                .background(.black.opacity(0.25), in: .capsule)
                .frame(maxWidth: .infinity, alignment: .leading).padding(20)
                .accessibilityIdentifier("reach.measured-hand")
            Group {
                if checked {
                    Image(systemName: "checkmark.circle.fill")
                        .font(.system(size: 36)).foregroundStyle(.white).offset(y: 12)
                        .accessibilityLabel(session.showsMovementCompletionCheck ? DynoLanguage.localized("측정 완료") : DynoLanguage.localized("인식 완료"))
                } else if !displayedMovementInstruction.isEmpty {
                    Text(displayedMovementInstruction)
                        .font(.system(size: 24, weight: .semibold)).multilineTextAlignment(.center)
                }
            }
            .frame(width: 500, height: 250).accessibilityIdentifier("reach.movement-heading")
        }
        .frame(width: 500, height: 250).clipShape(.rect(cornerRadius: 36))
    }
    private var storageStatus: some View {
        VStack(spacing: 8) {
            if measurement.storageState == .saving { ProgressView(DynoLanguage.localized("파일 저장 중…")).font(.callout) }
            if case .failed = measurement.storageState {
                Text(DynoLanguage.localized("파일을 저장하지 못했어요. 측정 데이터는 유지하고 있습니다."))
                    .font(.callout).foregroundStyle(ReachTheme.amber).multilineTextAlignment(.center)
                DisclosureGroup(DynoLanguage.localized("오류 자세히")) { Text(measurement.storageMessage).font(.caption) }
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            } else if !measurement.storageMessage.isEmpty {
                Text(measurement.storageMessage).font(.callout).multilineTextAlignment(.center)
                    .foregroundStyle(ReachTheme.muted)
            }
            if measurement.canRetrySave {
                Button(DynoLanguage.localized("저장 다시 시도")) { Task { _ = await measurement.retrySave() } }.buttonStyle(ReachPrimaryButton())
            }
        }.accessibilityIdentifier("reach.storage")
    }
    private var footer: some View {
        VStack(spacing: 12) {
            storageStatus
            switch session.phase {
            case .welcome, .setup:
                EmptyView()
            case .completed:
                HStack {
                    Button(DynoLanguage.localized("측정 다시하기")) { measurement.reset() }
                    if let onReturnToTitle, measurement.result?.workflowStatus != "completed" {
                        Button(DynoLanguage.localized("타이틀로 돌아가기")) {
                            Task { @MainActor in
                                if session.spaceIsOpen {
                                    await dismissSpace()
                                    session.spaceClosed()
                                }
                                review.leaveSpace()
                                measurement.reset(prepareNewEntry: false)
                                onReturnToTitle()
                            }
                        }
                    }
                }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
            case .failed:
                Button(DynoLanguage.localized("설정으로 돌아가기")) { measurement.reset() }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
            default:
                EmptyView()
            }
        }.padding(.horizontal, 20).padding(.top, 14).padding(.bottom, 24)
            .frame(maxWidth: .infinity)
            .background(ReachTheme.paper).background(.regularMaterial)
    }
    private var unaffectedSummary: some View {
        VStack(spacing:22) {
            ReachWindowHeading(title:DynoLanguage.localized("건측 리치 기록"),subtitle:DynoLanguage.localized("인식 시점의 측정값과 모델 기반 추정을 구분해 저장해요."))
            if let pose = measurement.record?.forwardReach {
                Text(DynoLanguage.formatted("%1$@ · 머리 기준 전방 거리 %2$@ cm", pose.hand.title, String(Int(pose.forwardDistance * 100))))
                Text(DynoLanguage.localized("이 거리는 실제 팔 길이가 아니며, 팔꿈치의 완전한 신전은 확인하지 않았어요.")).font(.callout).foregroundStyle(ReachTheme.muted)
            } else { Text(DynoLanguage.localized("유효한 양손 인식 자세를 기록하기 전에 종료됐어요.")) }
            if let model = measurement.result?.modeledReach {
                Text(DynoLanguage.formatted("모델 기반 추정 · %1$@개 자세 샘플", String(model.points.count)))
                Text(DynoLanguage.localized("추정 어깨 위치·분절 비율·관절 범위에 의존하며, 실제 측정 공간이나 임상 검증 결과가 아닙니다.")).font(.callout).foregroundStyle(ReachTheme.muted)
            }
            Text(DynoLanguage.localized("환측 측정은 진행하지 않았어요. 새 측정에서는 양손을 다시 인식합니다.")).font(.callout)
        }.multilineTextAlignment(.center)
    }
    @ViewBuilder private var results: some View {
        if measurement.isCompletingLiveBilateralMeasurement, let error = measurement.automaticGameLaunchError {
            VStack(spacing: 16) {
                ReachWindowHeading(title: DynoLanguage.localized("게임을 시작하지 못했어요"), subtitle: error)
                if let onRetryGame {
                    Button(DynoLanguage.localized("게임 시작하기"), action: onRetryGame)
                        .buttonStyle(ReachPrimaryButton())
                }
                Button(DynoLanguage.localized("타이틀로 돌아가기")) {
                    measurement.reset()
                    onReturnToTitle?()
                }
                .buttonStyle(ReachPrimaryButton())
            }
            .padding(24)
        } else if measurement.isCompletingLiveBilateralMeasurement {
            storageStatus.padding(24)
        } else if let raw = measurement.record, measurement.savedRecordCommitVerified,
                  let result = measurement.result, result.workflowStatus == "completed", raw.requiredArmsCompleted {
            let hasGame = DYNOAppCapabilities.supportsMeasuredGame && !raw.isSynthetic
            let actionState = resultActionState(hasGame: hasGame)
            ReachMeasuredResultView(record: raw, result: result,
                                    buttonTitle: hasGame ? DynoLanguage.localized("게임 시작하기") : DynoLanguage.localized("측정 마치기"),
                                    actionState: actionState,
                                    launchError: gameLaunchError,
                                    onRetrySave: measurement.canRetrySave ? {
                                        Task { _ = await measurement.retrySave() }
                                    } : nil) {
                guard !openingGame, actionState.canContinue else { return }
                openingGame = true
                gameLaunchError = nil; gameLaunchProgress = nil
                Task { @MainActor in
                    defer { openingGame = false; gameLaunchProgress = nil }
                    if hasGame {
                        if let message = await openClimbingGame(result: result, openSpace: openSpace, dismissSpace: dismissSpace, didDismiss: {
                            review.leaveSpace()
                            session.spaceIsOpen = false
                        }, progress: { message in
                            gameLaunchProgress = message
                        }) {
                            gameLaunchError = message
                            return
                        }
                    } else if review.inOriginalSpace {
                        await dismissSpace()
                        review.leaveSpace()
                        session.spaceIsOpen = false
                    }
                    measurement.reset(prepareNewEntry: false)
                    ReachMeasurementWindowRoute.shared.resumesMeasurement = false
                    if !hasGame { dismissWindow(id: "rehab-settings") }
                }
            }
            .onAppear {
                if !measurement.isViewingSavedRecord {
                    ReachGuidanceVoice.shared.resultPresented(attemptID: result.attemptID, startsGame: false)
                }
            }
            .onDisappear { ReachGuidanceVoice.shared.stopResultCue() }
            .id(result.attemptID)
        } else if measurement.isViewingSavedRecord {
            Text(DynoLanguage.localized("이 기록에는 저장이 확인된 최종 결과가 없어요.")).font(.headline)
        } else if case .failed = measurement.storageState {
            VStack {
                Text(DynoLanguage.localized("결과를 저장하지 못했어요.")).font(.headline)
                Button(DynoLanguage.localized("저장 다시 시도")) { Task { _ = await measurement.retrySave() } }
            }
        } else if measurement.hasUnsavedData {
            ProgressView(DynoLanguage.localized("측정 기록을 저장하고 있어요"))
        } else {
            Text(DynoLanguage.localized("완료된 측정 결과가 없어요.")).font(.headline)
        }
    }
    private func resultActionState(hasGame: Bool) -> ReachResultActionState {
        if openingGame { return .loading(gameLaunchProgress ?? DynoLanguage.localized("클라이밍 환경을 준비하고 있어요.")) }
        switch measurement.storageState {
        case .saving:
            return .loading(measurement.storageMessage.isEmpty ? DynoLanguage.localized("측정 결과를 저장하고 있어요.") : measurement.storageMessage)
        case .failed:
            return .blocked(DynoLanguage.localized("측정 결과 저장이 완료되지 않았어요. 저장을 마친 뒤 게임을 시작할 수 있어요."))
        case .idle, .saved:
            break
        }
        if measurement.hasUnsavedData {
            return .loading(DynoLanguage.localized("측정 결과를 저장하고 있어요."))
        }
        guard hasGame else { return .ready }
        if session.isOpening { return .loading(DynoLanguage.localized("측정 공간 상태를 확인하고 있어요.")) }
        if session.spaceIsOpen && !review.inOriginalSpace {
            return .loading(DynoLanguage.localized("측정 공간을 정리하고 있어요."))
        }
        return .ready
    }
    private var failure: some View {
        ReachWindowHeading(title: DynoLanguage.localized("측정을 진행할 수 없어요"), subtitle: session.errorMessage ?? DynoLanguage.localized("손 추적 상태를 확인해주세요."))
    }
    private func start(demo: Bool) async {
        guard !session.isOpening else { return }
        // A recreated window must not restart an active measurement, but a fresh
        // entry may need to close the previous immersive space before opening again.
        guard session.phase == .welcome || session.phase == .setup else { return }
        startedEntryID = measurement.entryRequestID
        session.isOpening = true
        defer { session.isOpening = false }
        if session.spaceIsOpen {
            await dismissSpace()
            session.spaceClosed()
        }
        if measurement.hasUnsavedData {
            if case .failure = await measurement.flush() {
                session.errorMessage = DynoLanguage.localized("이전 측정 기록을 저장한 뒤 다시 시작해주세요.")
                return
            }
        }
        guard !Task.isCancelled else { return }
        ReachDeviceDiagnostics.event("start tapped demo=\(demo)")
        measurement.beginContinuousBilateralRecognition(demo: demo)
        measurement.needsRunnerRestart = true
        ReachMeasurementImmersion.setMeasuring(true)
        let recovery = DevelopmentSessionRecovery.shared
        if recovery.suspended { await recovery.recoverToTitle() }
        switch await openMeasurementSpace() {
        case .opened:
            ReachDeviceDiagnostics.event("space opened")
            // Unity finishes that cleanup on its first frames and stops hand tracking
            // as part of it. Tracking starts with the session, so open it afterwards.
            guard await recovery.waitForUnityCleanup() else {
                ReachDeviceDiagnostics.event("previous game cleanup timed out")
                ReachMeasurementImmersion.setMeasuring(false)
                await dismissSpace()
                session.phase = .setup; session.errorMessage = DynoLanguage.localized("이전 게임을 정리하고 있어요. 잠시 후 다시 시작해 주세요.")
                return
            }
            session.spaceIsOpen = true
            session.mainWindowHidden = false
        case .userCancelled:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = DynoLanguage.localized("공간 열기를 취소했어요. 다시 시작할 수 있어요.")
        case .error:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = DynoLanguage.localized("측정 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시작해주세요.")
        @unknown default:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup
            session.errorMessage = DynoLanguage.localized("측정 공간을 열지 못했어요. 다시 시도해주세요.")
        }
    }

    // Unity owns the immersive compositor. Reuse it when already running; never open a
    // competing RealityKit/ARKit space alongside Unity's XR session.
    private func openMeasurementSpace() async -> OpenImmersiveSpaceAction.Result {
        // A sensor packet cannot distinguish a running game from the measurement space.
        if DYNOAppCapabilities.supportsMeasuredGame {
            return await openSpace(id: "ReachMeasurementSpace")
        }
        let (data, received) = ReachUnityTransport.readSensors()
        if CACurrentMediaTime() - received < 0.25,
           let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data), frame.immersiveReady {
            return .opened
        }
        return await openSpace(id: "CompositorSpace")
    }

}

#Preview { let session = ReachSession(); ContentView().environment(session).environment(ReachMeasurementCoordinator(session:session)) }
