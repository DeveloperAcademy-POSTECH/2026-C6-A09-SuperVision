import SwiftUI
import UnityFramework
import QuartzCore

struct ContentView: View {
    @Environment(ReachSession.self) private var session
    @Environment(ReachMeasurementCoordinator.self) private var measurement
    @Environment(\.openImmersiveSpace) private var openSpace
    @State private var chosenHand: AffectedHand?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: [.calibrating, .movementPreview, .measuring].contains(session.phase) ? 12 : 22) {
                HStack {
                    Text("C6  /  REACH MEASURE").font(.caption.weight(.semibold)).tracking(2)
                    Spacer()
                    Text(session.isDemo ? "시뮬레이션 · 실제 측정 아님" : "초기 도달 범위 측정")
                        .font(.caption).foregroundStyle(session.isDemo ? ReachTheme.amber : ReachTheme.muted)
                }
                .foregroundStyle(ReachTheme.muted)
                switch session.phase {
                    case .welcome: welcome
                    case .setup: setup
                    case .completed: results
                    case .failed: failure
                    default: liveControls
                }
            }
            .padding(32).frame(maxWidth: 880, alignment: .leading)
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            if session.phase == .setup {
                HStack {
                    Spacer()
                    Button(session.isOpening ? "준비 중…" : "계속") { Task { await start(demo: false) } }
                        .buttonStyle(ReachPrimaryButton())
                        .disabled(chosenHand == nil || session.isOpening)
                }
                .padding(.horizontal, 32).padding(.vertical, 20)
                .background(ReachTheme.paper.opacity(0.98))
            }
        }
        .background(ReachTheme.paper.opacity(0.94))
        .foregroundStyle(ReachTheme.ink)
        .glassBackgroundEffect()
        .task {
            #if DEBUG
            // Explicit opt-in for repeatable simulator QA; never enabled by default.
            if ProcessInfo.processInfo.arguments.contains("--demo"), session.phase == .welcome {
                chosenHand = .right
                try? await Task.sleep(for: .milliseconds(700))
                await start(demo: true)
            }
            #endif
        }

    }

    private var welcome: some View {
        Group {
            Text("내 손이 닿는 범위 찾기").font(.system(size: 30, weight: .bold))
            Text("앉아서 왼팔부터 오른팔까지, 각각 세 가지 동작을 해보세요.").font(.title3).foregroundStyle(ReachTheme.muted)
            ReachCard {
                VStack(alignment: .leading, spacing: 24) {
                    step("01", "주변을 비우고 앉기")
                    step("02", "그림을 보고 손 움직이기")
                    step("03", "측정한 범위 확인하기")
                }.padding(.vertical, 12)
            }
            Button("시작하기") { session.phase = .setup }.buttonStyle(ReachPrimaryButton())
            DisclosureGroup("저장된 측정 결과") {
                Button("목록 새로고침") { Task { await measurement.refreshSaved() } }
                ForEach(measurement.savedAttempts,id: \.absoluteString) { url in
                    Button(url.lastPathComponent) { Task { await measurement.load(url) } }
                }
                storageStatus
            }.task { await measurement.refreshSaved() }
        }
    }
    private func step(_ number: String, _ text: String) -> some View {
        HStack(spacing: 18) {
            Text(number).foregroundStyle(ReachTheme.accent).monospacedDigit()
            Text(text)
        }.font(.system(size: 23, weight: .semibold))
    }

    private var setup: some View {
        Group {
            storageStatus
            Text("어느 쪽 팔이 환측인가요?").font(.system(size: 30, weight: .bold))
            HStack(spacing: 16) {
                ForEach(AffectedHand.allCases) { hand in
                    Button {
                        chosenHand = hand; measurement.affectedSide = hand == .left ? .left : .right
                    } label: {
                        Label(hand.title, systemImage: chosenHand == hand ? "checkmark.circle.fill" : "hand.raised")
                            .font(.title2.bold()).padding(.vertical, 18).frame(maxWidth: .infinity)
                    }
                    .tint(chosenHand == hand ? ReachTheme.accent : .gray)
                    .buttonStyle(.borderedProminent)
                }
            }
            ReachCard {
                VStack(alignment: .leading, spacing: 18) {
                    Label("팔이 지날 공간을 비워주세요", systemImage: "chair")
                    Label("손목이 가려지지 않게 해주세요", systemImage: "hand.raised")
                    Label("손가락은 편한 모양으로 두세요", systemImage: "hand.wave")
                }.font(.title3)
            }
            Text("버튼은 측정하지 않는 손으로 눌러주세요").font(.callout).foregroundStyle(ReachTheme.muted)
            VStack(alignment: .leading, spacing: 6) {
                Text("동반자 안내").font(.headline)
                Text("자세가 흐트러지면 바로잡아주세요. 팔을 대신 움직이지 않아요. 작은 물건과 팔 전체의 간섭은 직접 확인해주세요. 버튼은 측정하지 않는 손으로 눌러도 돼요.")
                    .font(.callout).foregroundStyle(ReachTheme.muted).padding(.top, 8)
            }
            #if DEBUG
            DisclosureGroup("개발 도구") {
                Text("가상 손으로 자동 진행·왕복 안내·결과 화면을 확인해요. 실제 손 인식과 측정 정확도는 기기에서 확인해야 해요.")
                    .font(.caption).foregroundStyle(ReachTheme.muted)
                Button("시뮬레이터 데모") { Task { await start(demo: true) } }
                    .disabled(chosenHand == nil || session.isOpening)
            }
            #endif
            if let error = session.errorMessage { Text(error).foregroundStyle(ReachTheme.amber) }
        }
    }

    private func start(demo: Bool, recovering: Bool = false) async {
        guard !session.isOpening, !session.spaceIsOpen else { return }
        if recovering {
            do { try measurement.prepareRecovery() }
            catch { measurement.storageMessage = "복구 준비 실패: \(error.localizedDescription)"; return }
        } else {
            measurement.affectedSide = chosenHand == .right ? .right : .left
            measurement.begin(demo:demo)
        }
        session.isOpening = true
        ReachMeasurementImmersion.setMeasuring(true)
        defer { session.isOpening = false }
        switch await openMeasurementSpace() {
        case .opened:
            session.spaceIsOpen = true
            session.mainWindowHidden = false
        case .userCancelled:
            if recovering { ReachMeasurementImmersion.setMeasuring(false); measurement.recoveryOpeningFailed("공간 열기를 취소했어요. 복구를 다시 시도할 수 있어요."); return }
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = "공간 열기를 취소했어요. 다시 시작할 수 있어요."
        case .error:
            if recovering { ReachMeasurementImmersion.setMeasuring(false); measurement.recoveryOpeningFailed("측정 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 복구를 다시 시도해주세요."); return }
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = "측정 공간을 열지 못했어요. 다른 몰입형 앱을 닫고 다시 시작해주세요."
        @unknown default: ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup
        }
    }

    // Unity owns the immersive compositor. Reuse it when already running; never open a
    // competing RealityKit/ARKit space alongside Unity's XR session.
    private func openMeasurementSpace() async -> OpenImmersiveSpaceAction.Result {
        let (data, received) = ReachUnityTransport.readSensors()
        if CACurrentMediaTime() - received < 0.25,
           let frame = try? JSONDecoder().decode(UnitySensorFrame.self, from: data), frame.immersiveReady {
            return .opened
        }
        return await openSpace(id: "CompositorSpace")
    }

    private var needsHandRecovery: Bool {
        !session.isUserPaused && session.showHandRecovery &&
        [.checking, .calibrating, .spaceChecking, .movementPreview, .measuring].contains(session.phase)
    }
    private var actionTitle: String {
        if session.isUserPaused { return "잠시 쉬어도 괜찮아요" }
        switch session.phase {
        case .positioning: return "정면을 봐주세요"
        case .calibrating: return "영상을 보고 출발점을 정해요"
        case .checking: return "손을 몸 앞에 보여주세요"
        case .spaceChecking: return "주변을 천천히 둘러보세요"
        case .movementPreview: return session.preparationNeedsReturn ? "출발 위치를 확인해요" : "\(session.preparationRemaining)초 후 시작해요"
        default: return session.currentRoute.title
        }
    }
    private var actionInstruction: String {
        if session.isUserPaused { return "준비되면 ‘계속하기’를 눌러주세요." }
        switch session.phase {
        case .positioning: return "편하게 앉아 앞을 본 뒤 시작하세요."
        case .calibrating: return session.subtitle
        case .checking: return "손목이 가려지지 않게 해주세요."
        case .spaceChecking: return "책상과 팔이 지날 공간을 확인해요."
        case .movementPreview: return session.preparationNeedsReturn ? "파란 영역으로 돌아오면 준비가 이어져요. 지금 위치가 편하면 출발점을 다시 정해주세요." : "파란 영역에서 준비해요. 손을 완전히 고정할 필요는 없어요."
        default:
            switch session.currentRoute {
            case .horizontalSweep: return "몸 앞을 지나 반대쪽으로 쓸고, 같은 길로 돌아오세요."
            case .frontalArc: return "위로 큰 호를 그린 뒤, 같은 길로 돌아오세요."
            default: return "높은 곳에서 앞쪽 아래로 내리고, 다시 올려 돌아오세요."
            }
        }
    }
    private var storageStatus: some View {
        VStack(alignment: .leading, spacing: 8) {
            if measurement.storageState == .saving { ProgressView("파일 저장 중…").font(.caption) }
            Text(measurement.storageMessage).font(.caption)
            if measurement.canRetrySave {
                Button("저장 다시 시도") { Task { _ = await measurement.retrySave() } }
            }
        }
    }
    private var liveControls: some View {
        Group {
            storageStatus
            if measurement.requiresReferenceRegistration {
                Text("복구 기준 확인: 이전과 같은 자리·자세·머리 방향으로 돌아온 뒤 기준을 고정해주세요. 자동 위치 복원은 지원하지 않아요. 맞출 수 없다면 처음부터 다시 측정해주세요.")
                    .font(.callout).foregroundStyle(ReachTheme.amber)
            }
            HStack {
                Text("\(session.hand.title) 측정 · 환측 \(measurement.affectedSide == .left ? "왼팔":"오른팔")").font(.headline)
                Spacer()
                if [.calibrating, .movementPreview, .measuring].contains(session.phase) {
                    Text("\(session.routeIndex + 1) / 3 동작").monospacedDigit()
                }
            }.foregroundStyle(ReachTheme.muted)
            Text(actionTitle).font(.system(size: 30, weight: .bold))
            Text(actionInstruction).font(.title3).foregroundStyle(ReachTheme.muted)
            ReachCard {
                VStack(alignment: .leading,spacing: 10) {
                HStack(spacing: 12) {
                    Image(systemName: session.isUserPaused ? "pause.circle.fill" : (needsHandRecovery ? "hand.raised" : "circle.fill"))
                        .foregroundStyle(session.isUserPaused || needsHandRecovery ? ReachTheme.amber : ReachTheme.accent)
                    Text(session.isUserPaused ? "기록 멈춤" : (needsHandRecovery ? "손 확인 중" : (session.phase == .measuring ? "측정 중" : "준비 중")))
                        .font(.headline)
                    Spacer()
                    Text("초록 공 = 내 손").font(.callout).foregroundStyle(ReachTheme.muted)
                }
                VStack(alignment: .leading,spacing: 4) {
                    Text(session.phase == .checking || session.phase == .spaceChecking ? "\(session.hand.title)을 몸 앞에 보여주세요" : "손 추적 대기 중 · 현재 동작은 유지돼요")
                    Text(session.phase == .checking || session.phase == .spaceChecking ? "손목을 가린 소매나 반대 손을 치워주세요." : "다시 인식된 위치부터 기록해요.").foregroundStyle(ReachTheme.muted)
                }
                .font(.callout).frame(maxWidth: .infinity,minHeight: 44,alignment: .leading)
                .opacity(needsHandRecovery ? 1 : 0)
                .accessibilityHidden(!needsHandRecovery)
                if session.phase == .checking {
                    ProgressView(value: session.checkProgress).tint(ReachTheme.accent)
                    Text("손 위치를 2초간 확인해요").font(.caption).foregroundStyle(ReachTheme.muted)
                }
                }
            }
            if session.phase == .spaceChecking { EnvironmentFeedback().environment(session) }
            if session.phase == .calibrating {
                MovementInstructionVideo(route: session.currentRoute, hand: session.hand, paused: session.isUserPaused)
                    .id("\(session.hand.rawValue)-\(session.currentRoute.rawValue)")
                Text("영상은 동작의 예시예요. 영상 속 높이나 속도에 맞출 필요 없이, 가능한 범위에서 움직이세요.")
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            }
            if session.phase == .movementPreview {
                MovementSketch(route: session.currentRoute, hand: session.hand, animated: false, compact: true)
            }
            if session.phase == .measuring {
                Text(session.movementReturnInstruction).font(.callout).foregroundStyle(ReachTheme.muted)
                MovementSketch(route: session.currentRoute, hand: session.hand, animated: false, compact: true)
            }
            if !session.environmentWarning.isEmpty && session.phase == .measuring {
                Label(session.environmentHasObservation ? "손 주변 물건을 확인해주세요" : "주변 공간 인식을 다시 확인해주세요", systemImage: "exclamationmark.triangle")
                    .foregroundStyle(ReachTheme.amber)
            }
            HStack(spacing: 16) {
                if session.phase == .calibrating || session.phase == .movementPreview {
                    Button(session.phase == .calibrating ? "이 위치에서 준비" : "지금 위치로 출발점 다시 정하기") { session.confirmMovementStart() }
                        .buttonStyle(ReachPrimaryButton()).disabled(!session.canConfirmMovementStart)
                }
                if session.phase == .positioning {
                    Button(measurement.requiresReferenceRegistration ? "이전 자세 확인 · 기준 다시 고정" : "여기서 시작") { session.confirmSeatReference() }
                        .buttonStyle(ReachPrimaryButton()).disabled(!session.canConfirmSeat)
                } else if session.phase == .spaceChecking {
                    Button("자리를 옮겼어요 · 다시 시작") { session.recalibrateSeat() }
                }
                if [.calibrating, .movementPreview, .measuring].contains(session.phase) {
                    Button(session.isUserPaused ? "계속하기" : "잠시 쉬기") { session.toggleUserPause() }
                }
                Button("종료", role: .destructive) { session.finish(completed: false) }
            }
            if session.phase == .measuring {
                HStack {
                    Text("돌아오기 어렵다면").font(.caption).foregroundStyle(ReachTheme.muted)
                    Button("이 동작 마치기") { session.requestDirectionComplete() }.disabled(session.isUserPaused)
                }
            }
            DisclosureGroup("인식 상태 자세히") {
                VStack(alignment: .leading, spacing: 8) {
                    Text(session.trackingDetail)
                    Text("머리–손 \(Int(session.currentDistance * 100)) cm · 기록 \(session.samples.count)개")
                    Text("창 아래 막대로 안내창을 옮길 수 있어요. 자리를 옮겼다면 다시 측정해주세요.")
                }.font(.caption).foregroundStyle(ReachTheme.muted).padding(.top, 8)
            }
        }
    }

    private var results: some View {
        Group {
            Picker("결과 팔",selection:Bindable(measurement).selectedResultHand) {
                Text("왼팔").tag(AffectedHand.left); Text("오른팔").tag(AffectedHand.right)
            }.pickerStyle(.segmented)
            Text(measurement.record?.workflowStatus == "completed" ? "양팔 측정 완료":"측정 중단 또는 일부 데이터")
            storageStatus
            if measurement.canResumeSaved {
                Button("완료한 동작부터 이어서 측정") { Task { await start(demo: measurement.record?.isSynthetic ?? false, recovering: true) } }
                    .disabled(session.isOpening || measurement.hasUnsavedData)
                Text("진행 중이던 동작은 다시 측정합니다. 이전 기준 자세를 재현할 수 없다면 처음부터 측정해주세요.").font(.caption)
            }
            if let workspace = measurement.result?.arm(measurement.selectedResultHand)?.workspace {
                Text(workspace.status == "empty" ? "기록된 손 위치가 없어요." : "측정한 손 위치와 궤적을 보관했어요.").font(.caption)
                Text("관측하지 않은 공간은 미측정이며, 도달 불가능하다는 뜻은 아니에요.").font(.caption)
            }
            if let report = measurement.selectedReport {
                Text(report.completed ? "측정 결과" : "측정이 종료됐어요")
                    .font(.system(size: 30, weight: .bold))
                Text(report.isDemo ? "시뮬레이션 결과 · 실제 환자 데이터가 아닙니다" : "손이 지나간 위치를 확인해보세요.")
                    .font(.title3).foregroundStyle(report.isDemo ? ReachTheme.amber : ReachTheme.muted)
                ReachRegionView(report: report)
                if report.samples.isEmpty {
                    Text("손 위치를 기록하지 못했어요. 다시 측정해주세요.").foregroundStyle(ReachTheme.amber)
                }
                DisclosureGroup("상세 기록") {
                    VStack(alignment: .leading, spacing: 20) {
                        ReachCloud(samples: report.samples).frame(height: 280)
                        ReachResultDetails(report: report)
                        TrackingGapSummary(gaps: report.trackingGaps ?? [])
                    }.padding(.top, 12)
                }
                Button("처음으로") { measurement.reset() }.disabled(measurement.hasUnsavedData)
                    .buttonStyle(ReachPrimaryButton())
                Text("자리를 옮기면 다시 측정해주세요.")
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            } else {
                Text("이 팔의 완료 보고서가 없어요. 저장된 원본 관측은 유지됩니다.")
                Button("처음으로") { measurement.reset() }.disabled(measurement.hasUnsavedData)
            }
        }
    }
    private var failure: some View {
        Group {
            Text("측정을 진행할 수 없어요").font(.largeTitle.bold())
            Text(session.errorMessage ?? "손 추적 상태를 확인해주세요.").foregroundStyle(ReachTheme.amber)
            storageStatus
            Button("설정으로 돌아가기") { session.phase = .setup }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
        }
    }
}


#Preview { let session = ReachSession(); ContentView().environment(session).environment(ReachMeasurementCoordinator(session:session)) }
