import SwiftUI
import UnityFramework
import QuartzCore

struct ContentView: View {
    // The Unity host waits for its display acknowledgement; standalone QA owns its own window.
    var waitsForUnityPresentation = false
    var onReturnToTitle: (() -> Void)? = nil
    @Environment(ReachSession.self) private var session
    @Environment(ReachMeasurementCoordinator.self) private var measurement
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.openImmersiveSpace) private var openSpace
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    @State private var review = ReachPathReview.shared
    @Environment(\.scenePhase) private var scenePhase
    @State private var introductionSecondsRemaining = 5
    @State private var openingGame = false
    @State private var gameLaunchProgress: String?
    @State private var gameLaunchError: String?
    private let recognizedColor = Color(red: 244/255, green: 1, blue: 217/255)
    @State private var showsTrackingDetails = false

    // Capture both hands before showing the affected-side selection.
    private var showsOnboarding: Bool {
        session.phase == .welcome || session.phase == .setup ||
        (measurement.protocolStage != .affected && session.active)
    }

    private var showsAffectedIntroduction: Bool {
        measurement.protocolStage == .affected && session.active && session.routeIndex == 0 &&
        (!session.spatialGuidanceRequested || (waitsForUnityPresentation && !session.mainWindowHidden))
    }

    private var showsAffectedResult: Bool {
        session.phase == .completed && measurement.record?.measurementProtocol == .affectedThreePlaneV1 &&
            (session.report?.completed == true || measurement.result?.workflowStatus == "completed")
    }

    var body: some View {
        Group {
            if showsAffectedResult {
                results
            } else if showsOnboarding {
                Group {
                    if measurement.protocolStage == .choosingAffectedSide {
                        affectedSideSelection
                    } else if measurement.protocolStage != .affected && session.active {
                        bothHandsRecognition
                    } else {
                        setup
                    }
                }
                .frame(width: 830, height: 720)
            } else if showsAffectedIntroduction {
                affectedIntroduction.frame(width: 820, height: 720)
            } else if session.active {
                movementWindow(size: CGSize(width: 500, height: 250))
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
        .glassBackgroundEffect()
        .opacity(session.active && (waitsForUnityPresentation ? session.mainWindowHidden : session.spatialGuidanceRequested) ? 0 : 1)
        .task(id: measurement.entryRequestID) {
            #if DEBUG
            // Explicit opt-in for repeatable simulator QA; never enabled by default.
            if ProcessInfo.processInfo.arguments.contains("--demo"), session.phase == .welcome {
                try? await Task.sleep(for: .milliseconds(700))
                await start(demo: true)
            }
            #endif
            if session.phase == .welcome || session.phase == .setup {
                await start(demo: false)
            }
        }
    }

    private var measurementWindow: some View {
        GeometryReader { geometry in
            ScrollView {
                if showsMovementMedia {
                    movementWindow(size: geometry.size)
                } else {
                    VStack(spacing: 24) {
                        if session.isDemo {
                            Text(dynoText("시뮬레이션 · 실제 환자 측정이 아닙니다", "Simulation · No live measurement")).font(.caption).foregroundStyle(ReachTheme.amber)
                        }
                        switch session.phase {
                        case .welcome, .setup: setup
                        case .completed:
                            if measurement.record?.measurementProtocol == .unaffectedForwardKinematicsV1 { unaffectedSummary } else { results }
                        case .failed: failure
                        default: liveControls(mediaHeight: min(330, max(190, geometry.size.height * 0.43)))
                        }
                    }
                    .padding(.horizontal, 30).padding(.top, 32).padding(.bottom, 20)
                    .frame(maxWidth: 820).frame(maxWidth: .infinity)
                }
            }
        }
    }

    private var bothHandsRecognition: some View {
        VStack(spacing: 0) {
            if measurement.protocolStage == .recognitionComplete {
                Spacer()
                Image(systemName: "checkmark.circle.fill").font(.system(size: 29))
                Text(dynoText("인식 완료", "Hands detected")).font(.system(size: 34, weight: .bold)).padding(.top, 20)
                Spacer()
            } else {
                Text(dynoText("앉아서 양팔을 앞으로 뻗어주세요.", "Sit down and reach both arms forward."))
                    .font(.system(size: 34, weight: .bold))
                    .multilineTextAlignment(.center).frame(height: 96)
                HStack(spacing: 96) {
                    recognitionHand(.left, asset: "ReachRecognizeLeft")
                    recognitionHand(.right, asset: "ReachRecognizeRight")
                }.padding(.top, 100)
                Spacer(minLength: 0)
            }
        }
        .padding(.horizontal, 30).padding(.top, 40).padding(.bottom, 30)
        .accessibilityIdentifier("reach.both-hands")
        .task(id: measurement.protocolStage) {
            guard measurement.protocolStage == .recognitionComplete else { return }
            try? await Task.sleep(for: .milliseconds(650))
            guard !Task.isCancelled, measurement.protocolStage == .recognitionComplete else { return }
            if let id = measurement.forwardReach?.id, !ReachRecognitionSound.shared.playOnce(id: id) {
                try? await Task.sleep(for: .milliseconds(150))
                if !Task.isCancelled && measurement.protocolStage == .recognitionComplete {
                    ReachRecognitionSound.shared.playOnce(id: id)
                }
            }
        }
    }

    private func recognitionHand(_ hand: AffectedHand, asset: String) -> some View {
        Image(measurement.protocolStage == .recognitionComplete || measurement.handIsValid(hand) ? asset + "Active" : asset).resizable().scaledToFit().frame(width: 250, height: 290)
            .scaleEffect(x: hand == .right ? -1 : 1, y: 1)
            .accessibilityLabel("\(hand.title), \(measurement.handIsValid(hand) ? dynoText("인식 완료", "Detected") : dynoText("인식 대기", "Waiting for hand"))")
            .accessibilityIdentifier("reach.hand-" + hand.rawValue)
    }

    private var affectedSideSelection: some View {
        VStack(spacing: 0) {
            Text(dynoText("마비측을 선택해주세요.", "Select your affected side."))
                .font(.system(size: 28, weight: .bold))
                .multilineTextAlignment(.center).frame(height: 82)
            Spacer(minLength: 0)
            HStack(spacing: 30) {
                ForEach(AffectedHand.allCases) { hand in
                    Button {
                        measurement.selectedAffectedHand = hand
                    } label: {
                        VStack(spacing: 35.762) {
                            VStack(spacing: 0) {
                                HStack {
                                    Spacer()
                                    Image(systemName: "checkmark.circle.fill")
                                        .font(.system(size: 29)).foregroundStyle(recognizedColor)
                                        .opacity(measurement.selectedAffectedHand == hand ? 1 : 0)
                                }.frame(height: 29)
                                Text(hand == .left ? dynoText("왼손", "Left hand") : dynoText("오른손", "Right hand"))
                                    .font(.system(size: 24, weight: .bold))
                                    .foregroundStyle(measurement.selectedAffectedHand == hand ? recognizedColor : .white.opacity(0.7)).frame(height: 29)
                            }
                            Image(measurement.selectedAffectedHand == hand ? "ReachSelectHandActive" : "ReachSelectHand").resizable().scaledToFit()
                                .frame(width: 190.080, height: 221.363)
                                .offset(x: 6.77, y: -0.33)
                                .frame(width: 238.411, height: 272.989)
                                .scaleEffect(x: hand == .right ? -1 : 1, y: 1)
                                .accessibilityHidden(true)
                        }
                        .padding(20)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                    }
                    .buttonStyle(.bordered)
                    .buttonBorderShape(.roundedRectangle(radius: 28))
                    .frame(width: 360, height: 410)
                    .overlay {
                        if measurement.selectedAffectedHand == hand {
                            RoundedRectangle(cornerRadius: 28)
                                .strokeBorder(recognizedColor, lineWidth: 2)
                                .background(recognizedColor.opacity(0.1), in: .rect(cornerRadius: 28))
                                .allowsHitTesting(false)
                                .accessibilityHidden(true)
                        }
                    }
                    .accessibilityLabel(hand == .left ? dynoText("왼손", "Left hand") : dynoText("오른손", "Right hand"))
                    .accessibilityIdentifier("reach.select-" + hand.rawValue)
                    .accessibilityAddTraits(measurement.selectedAffectedHand == hand ? [.isSelected] : [])
                }
            }
            Spacer(minLength: 0)
            if let error = session.errorMessage {
                Text(error).font(.callout).foregroundStyle(ReachTheme.amber)
            }
            if case .failed = measurement.storageState { storageStatus }
            Button { measurement.confirmAffectedSelection() } label: {
                Text(dynoText("확인", "OK")).font(.system(size: 24, weight: .bold))
                    .frame(maxWidth: .infinity).frame(height: 72)
                    .foregroundStyle(measurement.selectedAffectedHand == nil ? .white.opacity(0.35) : ReachTheme.ink)
                    .background(.white.opacity(measurement.selectedAffectedHand == nil ? 0.04 : 0.12), in: .capsule)
                    .contentShape(.capsule)
            }
                .buttonStyle(.plain).hoverEffect()
                .disabled(measurement.selectedAffectedHand == nil || session.isOpening || measurement.hasUnsavedData)
                .accessibilityIdentifier("reach.confirm-side")
        }
        .padding(40)
        .accessibilityIdentifier("reach.affected-side")
    }

    private var setup: some View {
        VStack(spacing: 24) {
            Text(dynoText("마비측 팔을 앞으로 뻗어주세요.", "Reach your affected arm forward.")).font(.system(size:28,weight:.bold))
            if measurement.hasUnsavedData {
                if measurement.canRetrySave {
                    Text(measurement.storageMessage).font(.callout)
                    Button(dynoText("저장 후 다시 시작", "Save and Restart")) {
                        Task {
                            if case .success = await measurement.retrySave() { await start(demo: session.isDemo) }
                        }
                    }
                } else {
                    ProgressView(dynoText("이전 측정 기록을 저장하고 있어요", "Saving your previous measurement"))
                }
            } else if let error = session.errorMessage {
                Text(error).font(.callout)
                Button(dynoText("다시 시도", "Try Again")) { Task { await start(demo: session.isDemo) } }
            } else {
                ProgressView(session.isOpening ? dynoText("측정 공간을 준비하고 있어요", "Preparing the measurement space") : dynoText("손 인식을 준비하고 있어요", "Preparing hand tracking"))
            }
        }.frame(maxWidth:.infinity,maxHeight:.infinity)
    }

    private var needsHandRecovery: Bool {
        !session.isUserPaused && session.showHandRecovery &&
        [.checking, .calibrating, .spaceChecking, .movementPreview, .measuring].contains(session.phase)
    }
    private var actionTitle: String {
        if session.isUserPaused { return dynoText("잠시 쉬어도 괜찮아요", "It’s okay to take a break") }
        if needsHandRecovery { return dynoText("손을 다시 확인하고 있어요", "Checking your hand again") }
        switch session.phase {
        case .positioning: return dynoText("편하게 앉아 정면을 봐주세요.", "Sit comfortably and face forward.")
        case .checking: return dynoText("\(session.hand.title)을 측정하겠습니다.\n손을 몸 앞에 보여주세요.", "We’ll measure your \(session.hand.title.lowercased()). Show it in front of you.")
        case .spaceChecking: return dynoText("팔을 움직일 공간을 확인해요.", "Checking space for your arm to move.")
        case .calibrating: return dynoText("동작을 확인하고 출발점을 정해주세요.", "Review the movement and choose a starting point.")
        case .movementPreview: return session.preparationNeedsReturn ? dynoText("파란 출발 영역으로 돌아와주세요.", "Return to the blue start area.") : dynoText("\(session.preparationRemaining)초 후 측정을 시작해요.", "Starting in \(session.preparationRemaining) sec.")
        default: return session.currentRoute.title
        }
    }
    private var actionInstruction: String {
        if session.isUserPaused { return dynoText("‘계속하기’를 누르면 같은 동작을 이어갑니다.", "Tap Continue to resume this movement.") }
        if needsHandRecovery { return dynoText("손목을 가린 소매나 반대 손을 치워주세요. 다시 인식된 위치부터 기록합니다.", "Move your sleeve or other hand away from your wrist. Recording resumes when tracking returns.") }
        switch session.phase {
        case .positioning: return dynoText("앞을 본 상태에서 ‘여기서 시작’을 눌러 기준을 고정해요.", "Face forward and tap Start Here to set your position.")
        case .checking: return dynoText("손가락은 편하게 두고 손목이 보이도록 해주세요.", "Relax your fingers and keep your wrist visible.")
        case .spaceChecking: return dynoText("주변을 천천히 둘러보고 책상과 팔이 지날 공간을 확인해주세요.", "Look around slowly and check that your arm has room to move.")
        case .movementPreview: return session.preparationNeedsReturn ? dynoText("지금 위치가 더 편하면 출발점을 다시 정할 수 있어요.", "You can reset the start point if this position feels better.") : dynoText("손을 완전히 고정할 필요는 없어요. 준비가 더 필요하면 쉬어도 됩니다.", "You can move your hand a little. Take a break if you need one.")
        default:
            switch session.currentRoute {
            case .horizontalSweep: return dynoText("몸 앞에서 좌우로 크게 움직인 뒤, 같은 길로 출발 영역에 돌아와주세요.", "Sweep across the front of your body, then return along the same path.")
            case .frontalArc: return dynoText("위로 가능한 만큼 큰 호를 그린 뒤, 같은 길로 돌아와주세요.", "Trace a wide arc overhead as far as feels comfortable, then return the same way.")
            default: return dynoText("편한 낮은 위치에서 팔을 앞으로 올린 뒤 같은 출발 영역으로 내려주세요.", "Lift your arm forward from a comfortable low position, then lower it to the start area.")
            }
        }
    }

    private var showsMovementMedia: Bool {
        [.calibrating, .movementPreview, .measuring].contains(session.phase)
    }
    private var movementInstruction: String {
        if session.usesHeadFixedROM {
            return session.phase == .measuring
                ? ReachGuidanceCopy.displayMovement(session.currentRoute)
                : ReachGuidanceCopy.displayPreparation
        }
        if session.usesBallGuidance {
            return session.phase == .measuring ? dynoText("공을 눈으로 따라가세요.", "Follow the ball with your eyes.") : (session.routeIndex > 0 ? dynoText("한 번 더 공을 향해 팔을 뻗어주세요", "Reach toward the ball once more") : dynoText("공을 향해 팔을 뻗어주세요", "Reach toward the ball"))
        }
        switch session.currentRoute {
        case .horizontalSweep: return dynoText("팔을 몸 앞에서 좌우로 크게 움직인 뒤,\n같은 길로 출발 영역에 돌아와주세요.", "Sweep across your body, then return to the start area along the same path.")
        case .frontalArc: return dynoText("팔을 위로 가능한 만큼 큰 호로 움직인 뒤,\n같은 길로 출발 영역에 돌아와주세요.", "Trace a wide arc upward as far as feels comfortable, then return the same way.")
        default: return dynoText("편한 낮은 위치에서 팔을 앞으로 올린 뒤,\n같은 출발 영역으로 내려주세요.", "Lift your arm forward, then lower it to the same start area.")
        }
    }
    // Figma 690:1477. This replaces the detailed sensor/environment screen,
    // while the underlying checks continue unchanged. Media readiness is deferred.
    private var affectedIntroduction: some View {
        VStack(spacing: 0) {
            Text(measurement.affectedHand == .left ? dynoText("공을 따라 움직이며\n왼팔의 움직임 범위를 측정할 차례입니다.", "Follow the ball to measure how far your left arm can reach.") : dynoText("공을 따라 움직이며\n오른팔의 움직임 범위를 측정할 차례입니다.", "Follow the ball to measure how far your right arm can reach."))
                .font(.system(size: 28, weight: .bold))
                .multilineTextAlignment(.center)
                .lineLimit(3)
                .minimumScaleFactor(0.8)
                .frame(maxWidth: .infinity)
                .frame(minHeight: 84)
                .accessibilityAddTraits(.isHeader)
            VStack(spacing: 50) {
                Image("ReachIntroductionBall").resizable().scaledToFit()
                    .frame(width: 70, height: 70)
                Image("ReachIntroductionHand").resizable().scaledToFit()
                    .frame(width: 173, height: 202)
                    .scaleEffect(x: measurement.affectedHand == .right ? -1 : 1, y: 1)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .accessibilityIdentifier("reach.introduction-illustration")
            Text(introductionSecondsRemaining > 0 ? dynoText("\(introductionSecondsRemaining)초 후 안내를 시작해요", "Guidance starts in \(introductionSecondsRemaining) sec") : dynoText("측정 준비 상태를 확인하고 있어요", "Checking if you’re ready"))
                .font(.system(size: 20, weight: .semibold))
                .frame(maxWidth: .infinity).frame(height: 72)
                .accessibilityIdentifier("reach.measurement-countdown")
        }
        .padding(.horizontal, 30).padding(.top, 40).padding(.bottom, 30)
        .accessibilityIdentifier("reach.affected-introduction")
        .task(id: measurement.record?.attemptID) {
            var countdown = ReachIntroductionCountdown()
            introductionSecondsRemaining = countdown.secondsRemaining
            while !Task.isCancelled && showsAffectedIntroduction {
                do { try await Task.sleep(for: .milliseconds(100)) } catch { return }
                guard !Task.isCancelled, showsAffectedIntroduction else { return }
                let start = countdown.advance(seconds: 0.1,
                    active: scenePhase == .active && session.spaceIsOpen && !session.isUserPaused,
                    ready: session.canRequestSpatialGuidance)
                introductionSecondsRemaining = countdown.secondsRemaining
                if start { session.requestSpatialGuidance(); return }
            }
        }
    }

    private var displayedMovementInstruction: String {
        if session.isUserPaused { return dynoText("일시정지", "Paused") }
        if session.isObservingBallStart || (session.usesHeadFixedROM && [.checking, .spaceChecking].contains(session.phase)) {
            return session.routeIndex == 0 ? ReachGuidanceCopy.displayOpening : ReachGuidanceCopy.displayNextPosition
        }
        if session.isShowingDemonstration { return dynoText("공을 눈으로 따라가세요.", "Follow the ball with your eyes.") }
        if session.showsStartRecognitionCheck || session.showsMovementCompletionCheck { return "✓" }
        if session.isAnnouncingMovement { return session.pendingMovementTrackingHint ?? ReachGuidanceCopy.displayMovement(session.currentRoute) }
        if session.isGuidingReturn { return session.showsReturnReminder ? ReachGuidanceCopy.displayReturnReminder : ReachGuidanceCopy.displayMovement(session.currentRoute) }
        if session.phase == .calibrating, let hint = session.visiblePreparationHint { return hint }
        if needsHandRecovery { return dynoText("환측 손을 다시 보여주세요", "Show your affected hand again") }
        return movementInstruction
    }
    private func movementWindow(size: CGSize) -> some View {
        ZStack(alignment: .top) {
            let checked = session.showsStartRecognitionCheck || session.showsMovementCompletionCheck
            let fill = checked ? 1 : session.phase == .measuring ? session.progressForSpatialBackdrop : 0
            if fill > 0 {
                let front = CGFloat(fill) * 1.28 - 0.14
                Color("ReachGuideLime").opacity(0.30)
                    .mask {
                        if fill >= 1 { Color.white }
                        else {
                            LinearGradient(colors: [.white, .clear],
                                           startPoint: UnitPoint(x: 0.5, y: 1 - front + 0.14),
                                           endPoint: UnitPoint(x: 0.5, y: 1 - front - 0.14))
                        }
                    }
                    .accessibilityHidden(true)
            }
            HStack(spacing: 0) {
                Text("\(session.routeIndex + 1)").foregroundStyle(Color("ReachGuideLime"))
                Text("/3").foregroundStyle(ReachTheme.muted)
            }.font(.system(size: 17, weight: .semibold)).padding(.horizontal, 16).padding(.vertical, 6)
                .background(.white.opacity(0.16), in: .capsule).padding(20)
                .accessibilityIdentifier("reach.ball-progress")
            Group {
                if checked {
                    Image(systemName: "checkmark.circle.fill")
                        .font(.system(size: 52, weight: .semibold)).foregroundStyle(.white)
                        .accessibilityLabel(dynoText("인식 완료", "Hands detected"))
                } else {
                    Text(displayedMovementInstruction)
                        .font(.system(size: 24, weight: .semibold)).multilineTextAlignment(.center)
                }
            }
            .frame(width: 500, height: 250).accessibilityIdentifier("reach.movement-heading")
        }
        .frame(width: 500, height: 250).clipShape(.rect(cornerRadius: 36))
    }
    private var trackingDetails: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(dynoText("인식 상태 자세히", "Tracking Details")).font(.headline)
            Text(session.trackingDetail)
            Text(dynoText("머리–손 \(Int(session.currentDistance * 100)) cm · 기록 \(session.samples.count)개", "Head to hand: \(Int(session.currentDistance * 100)) cm · \(session.samples.count) samples"))
            Text(dynoText("창 아래 막대로 안내창을 옮길 수 있어요. 자리를 옮겼다면 다시 측정해주세요.", "Drag the bar below the window to move it. Measure again if you change seats."))
        }.font(.callout).foregroundStyle(ReachTheme.muted).padding(24).frame(width: 380)
    }

    private func liveControls(mediaHeight: CGFloat) -> some View {
        VStack(spacing: 22) {
            ReachWindowProgress(hand: session.hand, routeIndex: session.routeIndex)
            ReachWindowHeading(title: actionTitle, subtitle: actionInstruction)
            if session.phase == .checking || session.phase == .positioning {
                Image("ReachPalmCheck").resizable().scaledToFit().frame(height: min(210, mediaHeight))
                    .accessibilityLabel(dynoText("편하게 손을 보여주세요", "Show your hand in a comfortable position"))
            }
            if session.phase == .spaceChecking { EnvironmentFeedback().environment(session) }
            stateIndicator
            DisclosureGroup(dynoText("인식 상태 자세히", "Tracking Details"), isExpanded: $showsTrackingDetails) { trackingDetails }
                .onChange(of: showsTrackingDetails) { _, expanded in ReachDeviceDiagnostics.event("tracking-details expanded=\(expanded)") }
        }
    }
    private var stateIndicator: some View {
        VStack(spacing: 10) {
            if session.phase == .checking {
                ProgressView(value: session.checkProgress).tint(ReachTheme.ink).frame(maxWidth: 260)
            }
            HStack(spacing: 10) {
                if session.isUserPaused { Image(systemName: "pause.circle.fill") }
                else if needsHandRecovery { Image(systemName: "hand.raised") }
                else if session.phase == .measuring { ProgressView().controlSize(.small) }
                Text(session.isUserPaused ? dynoText("휴식 중 · 기록 멈춤", "On a break · Recording paused") : (needsHandRecovery ? dynoText("손 확인 중 · 현재 동작 유지", "Checking your hand · Hold this position") : (session.phase == .measuring ? dynoText("측정 중", "Measuring") : dynoText("준비 중", "Getting ready"))))
                    .font(.system(size: 22, weight: .bold))
            }.foregroundStyle(session.isUserPaused || needsHandRecovery ? ReachTheme.amber : ReachTheme.ink)
        }.frame(maxWidth: .infinity).accessibilityIdentifier("reach.state")
    }

    private var storageStatus: some View {
        VStack(spacing: 8) {
            if measurement.storageState == .saving { ProgressView(measurement.protocolStage == .recognitionComplete ? dynoText("건측 공간 추정·저장 중…", "Estimating and saving unaffected-side reach…") : dynoText("파일 저장 중…", "Saving…")).font(.callout) }
            if case .failed = measurement.storageState {
                Text(dynoText("파일을 저장하지 못했어요. 측정 데이터는 유지하고 있습니다.", "We couldn’t save the file. Your measurement data is still here."))
                    .font(.callout).foregroundStyle(ReachTheme.amber).multilineTextAlignment(.center)
                DisclosureGroup(dynoText("오류 자세히", "Error Details")) { Text(measurement.storageMessage).font(.caption) }
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            } else if !measurement.storageMessage.isEmpty {
                Text(measurement.storageMessage).font(.callout).multilineTextAlignment(.center)
                    .foregroundStyle(ReachTheme.muted)
            }
            if measurement.canRetrySave {
                Button(dynoText("저장 다시 시도", "Try Saving Again")) { Task { _ = await measurement.retrySave() } }.buttonStyle(ReachPrimaryButton())
            }
        }.accessibilityIdentifier("reach.storage")
    }
    private var footer: some View {
        VStack(spacing: showsMovementMedia ? 8 : 12) {
            if showsMovementMedia {
                if case .failed = measurement.storageState { storageStatus }
                else { storageStatus.font(.caption).controlSize(.mini).frame(height: 18).lineLimit(1) }
            } else { storageStatus }
            switch session.phase {
            case .welcome, .setup:
                EmptyView()
            case .completed:
                HStack {
                    Button(dynoText("측정 다시하기", "Measure Again")) { measurement.reset() }
                    if let onReturnToTitle, measurement.result?.workflowStatus != "completed" {
                        Button(dynoText("타이틀로 돌아가기", "Back to Title")) {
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
                Button(dynoText("설정으로 돌아가기", "Back to Setup")) { measurement.reset() }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
            default:
                EmptyView()
            }
        }.padding(.horizontal, 20).padding(.top, showsMovementMedia ? 8 : 14).padding(.bottom, showsMovementMedia ? 12 : 24)
            .frame(maxWidth: .infinity)
            .background(ReachTheme.paper).background(.regularMaterial)
    }
    private var unaffectedSummary: some View {
        VStack(spacing:22) {
            ReachWindowHeading(title:dynoText("건측 리치 기록", "Unaffected-Side Reach"),subtitle:dynoText("인식 시점의 측정값과 모델 기반 추정을 구분해 저장해요.", "Observed measurements and model estimates are saved separately."))
            if let pose = measurement.record?.forwardReach {
                Text(dynoText("\(pose.hand.title) · 머리 기준 전방 거리 \(Int(pose.forwardDistance*100)) cm", "\(pose.hand.title) · \(Int(pose.forwardDistance*100)) cm in front of your head"))
                Text(dynoText("이 거리는 실제 팔 길이가 아니며, 팔꿈치의 완전한 신전은 확인하지 않았어요.", "This is a reach distance. Full elbow extension wasn’t checked.")).font(.callout).foregroundStyle(ReachTheme.muted)
            } else { Text(dynoText("유효한 양손 인식 자세를 기록하기 전에 종료됐어요.", "Measurement ended before both hands could be tracked in a valid pose.")) }
            if let model = measurement.unaffectedResult?.modeledReach {
                Text(dynoText("모델 기반 추정 · \(model.points.count)개 자세 샘플", "Model estimate · \(model.points.count) pose samples"))
                Text(dynoText("추정 어깨 위치·분절 비율·관절 범위에 의존하며, 실제 측정 공간이나 임상 검증 결과가 아닙니다.", "This estimate uses shoulder position, arm proportions and joint ranges. It hasn’t been clinically validated.")).font(.callout).foregroundStyle(ReachTheme.muted)
            }
            Text(dynoText("환측 측정은 진행하지 않았어요. 새 측정에서는 양손을 다시 인식합니다.", "The affected side wasn’t measured. Both hands will be checked in a new measurement.")).font(.callout)
        }.multilineTextAlignment(.center)
    }
    @ViewBuilder private var results: some View {
        if let raw = measurement.record, measurement.savedRecordCommitVerified,
           let result = measurement.result, result.workflowStatus == "completed", raw.requiredArmsCompleted {
            let hasGame = DYNOAppCapabilities.supportsMeasuredGame && !raw.isSynthetic
            let actionState = resultActionState(hasGame: hasGame)
            ReachMeasuredResultView(record: raw, result: result,
                                    buttonTitle: hasGame ? dynoText("게임 시작하기", "Start Game") : dynoText("측정 마치기", "Finish Measurement"),
                                    actionState: actionState,
                                    launchError: gameLaunchError,
                                    onRetrySave: measurement.canRetrySave ? {
                                        Task { _ = await measurement.retrySave() }
                                    } : nil) {
                guard actionState.canContinue else { return }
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
                    ReachGuidanceVoice.shared.resultPresented(attemptID: result.attemptID)
                }
            }
            .id(result.attemptID)
        } else if measurement.isViewingSavedRecord {
            Text(dynoText("이 기록에는 저장이 확인된 최종 결과가 없어요.", "This record has no confirmed final result.")).font(.headline)
        } else if case .failed = measurement.storageState {
            VStack {
                Text(dynoText("결과를 저장하지 못했어요.", "The result couldn’t be saved.")).font(.headline)
                Button(dynoText("저장 다시 시도", "Try Saving Again")) { Task { _ = await measurement.retrySave() } }
            }
        } else if measurement.hasUnsavedData {
            ProgressView(dynoText("측정 기록을 저장하고 있어요", "Saving your measurement"))
        } else {
            Text(dynoText("완료된 측정 결과가 없어요.", "No completed measurement is available.")).font(.headline)
        }
    }
    private func resultActionState(hasGame: Bool) -> ReachResultActionState {
        if openingGame { return .loading(gameLaunchProgress ?? dynoText("클라이밍 환경을 준비하고 있어요.", "Preparing the climb")) }
        switch measurement.storageState {
        case .saving:
            return .loading(measurement.storageMessage.isEmpty ? dynoText("측정 결과를 저장하고 있어요.", "Saving your measurement.") : measurement.storageMessage)
        case .failed:
            return .blocked(dynoText("측정 결과 저장이 완료되지 않았어요. 저장을 마친 뒤 게임을 시작할 수 있어요.", "Save the measurement before starting the game."))
        case .idle, .saved:
            break
        }
        if measurement.hasUnsavedData {
            return .loading(dynoText("측정 결과를 저장하고 있어요.", "Saving your measurement."))
        }
        guard hasGame else { return .ready }
        if session.isOpening { return .loading(dynoText("측정 공간 상태를 확인하고 있어요.", "Checking the measurement space.")) }
        if session.spaceIsOpen && !review.inOriginalSpace {
            return .loading(dynoText("측정 공간을 정리하고 있어요.", "Closing the measurement space."))
        }
        return .ready
    }
    private var failure: some View {
        ReachWindowHeading(title: dynoText("측정을 진행할 수 없어요", "Measurement can’t continue"), subtitle: session.errorMessage ?? dynoText("손 추적 상태를 확인해주세요.", "Check that your hand is visible."))
    }
    private func start(demo: Bool) async {
        guard !session.isOpening else { return }
        // A recreated window must not restart an active measurement, but a fresh
        // entry may need to close the previous immersive space before opening again.
        guard session.phase == .welcome || session.phase == .setup else { return }
        session.isOpening = true
        defer { session.isOpening = false }
        if session.spaceIsOpen {
            await dismissSpace()
            session.spaceClosed()
        }
        if measurement.hasUnsavedData {
            if case .failure = await measurement.flush() {
                session.errorMessage = dynoText("이전 측정 기록을 저장한 뒤 다시 시작해주세요.", "Save the previous measurement before restarting.")
                return
            }
        }
        guard !Task.isCancelled else { return }
        ReachDeviceDiagnostics.event("start tapped demo=\(demo)")
        session.usesBallGuidance = true
        session.usesHandPlacementPreparation = true
        session.observesBallStartBeforePlacement = true
        session.startHoldBeforeFixingSeconds = ReachSession.guidedHoldSeconds
        session.usesHeadFixedROM = true
        session.checkFeedbackSeconds = 0.9
        session.usesSpatialCheckFeedback = true
        measurement.bothHandsRecognitionHoldSeconds = ReachMeasurementCoordinator.recognitionHoldSeconds
        session.demonstratesEachMovement = false
        session.usesBodyReferencedGuidance = true
        measurement.beginBilateralRecognitionThenSelection(demo:demo)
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
                session.phase = .setup; session.errorMessage = dynoText("이전 게임을 정리하고 있어요. 잠시 후 다시 시작해 주세요.", "The previous game is closing. Try again in a moment.")
                return
            }
            session.spaceIsOpen = true
            session.mainWindowHidden = false
        case .userCancelled:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = dynoText("공간 열기를 취소했어요. 다시 시작할 수 있어요.", "Opening was canceled. You can start again.")
        case .error:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = dynoText("측정 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시작해주세요.", "Close any other immersive app, then open the measurement space again.")
        @unknown default:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup
            session.errorMessage = dynoText("측정 공간을 열지 못했어요. 다시 시도해주세요.", "The measurement space couldn’t open. Try again.")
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
