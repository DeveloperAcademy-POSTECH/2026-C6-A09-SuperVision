import SwiftUI
import UnityFramework
import QuartzCore

struct ContentView: View {
    @Environment(ReachSession.self) private var session
    @Environment(ReachMeasurementCoordinator.self) private var measurement
    @Environment(\.openImmersiveSpace) private var openSpace
    @State private var chosenHand: AffectedHand?
    @State private var showsDiagnostics = false
    @State private var showsTrackingDetails = false

    var body: some View {
        GeometryReader { geometry in
            ScrollView {
                if showsMovementMedia {
                    movementWindow(size: geometry.size)
                } else {
                    VStack(spacing: 24) {
                        if session.isDemo {
                            Text("시뮬레이션 · 실제 환자 측정이 아닙니다").font(.caption).foregroundStyle(ReachTheme.amber)
                        }
                        if measurement.protocolStage != .affected && session.active {
                            bothHandsRecognition
                        } else { switch session.phase {
                        case .welcome: welcome(height: min(340, geometry.size.height * 0.48))
                        case .setup: setup
                        case .completed:
                            if measurement.record?.measurementProtocol == .unaffectedForwardKinematicsV1 { unaffectedSummary } else { results }
                        case .failed: failure
                        default: liveControls(mediaHeight: min(330, max(190, geometry.size.height * 0.43)))
                        } }
                    }
                    .padding(.horizontal, 30).padding(.top, 32).padding(.bottom, 20)
                    .frame(maxWidth: 820).frame(maxWidth: .infinity)
                }
            }
            .accessibilityIdentifier("reach.window")
        }
        .safeAreaInset(edge: .bottom, spacing: 0) { footer }
        .foregroundStyle(ReachTheme.ink)
        .preferredColorScheme(.dark)
        .background(ReachTheme.paper)
        .glassBackgroundEffect(in: .rect(cornerRadius: 46))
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

    private func welcome(height: CGFloat) -> some View {
        VStack(spacing: 28) {
            ReachWindowHeading(title: "팔을 움직일 수 있는 범위를 확인해요.\n시작하기 전 바른 자세로 앉아주세요.", subtitle: "양손을 확인한 뒤 건측과 환측을 순서대로 측정합니다.")
            Image("ReachWelcome").resizable().scaledToFit().frame(height: height)
                .clipShape(.rect(cornerRadius: 12)).accessibilityLabel("의자에 바르게 앉은 동작 안내 인물")
            DisclosureGroup("저장된 측정 결과") {
                VStack(alignment: .leading, spacing: 12) {
                    Button("목록 새로고침") { Task { await measurement.refreshSaved() } }
                    ForEach(measurement.savedAttempts, id: \.folder.absoluteString) { entry in
                        Button("\(entry.label) · \(entry.folder.lastPathComponent)") { Task { await measurement.load(entry.folder) } }
                    }
                }.font(.callout).frame(maxWidth: .infinity, alignment: .leading)
            }.task { await measurement.refreshSaved() }
        }
    }

    private var bothHandsRecognition: some View {
        VStack(spacing: 0) {
            if measurement.protocolStage == .recognitionComplete {
                Spacer()
                Image(systemName:"checkmark.circle.fill").font(.system(size:40))
                Text("인식 완료").font(.system(size:28,weight:.bold)).padding(.top,20)
                Text("건측 리치를 기록하고 모델 기반 추정 공간을 준비하고 있어요.").font(.callout).padding(.top,12)
                Spacer()
            } else {
            Text("앉아서 양 팔을 앞으로 뻗어주세요.")
                .font(.system(size:28,weight:.bold)).multilineTextAlignment(.center).frame(height:82)
            Spacer(minLength:40)
            HStack(spacing:112) {
                recognitionHand(.left, asset:"ReachRecognizeLeft")
                recognitionHand(.right, asset:"ReachRecognizeRight")
            }
            Spacer(minLength:40)
            Text(measurement.recognitionHint).font(.callout).foregroundStyle(ReachTheme.muted)
            Text("편안한 범위에서 최대한 앞으로 뻗어주세요. 팔꿈치의 완전한 신전 여부는 확인하지 않아요.").font(.caption).foregroundStyle(ReachTheme.muted)
            }
        }.frame(minHeight:500).accessibilityIdentifier("reach.both-hands")
    }
    private func recognitionHand(_ hand: AffectedHand, asset: String) -> some View {
        VStack(spacing:14) {
            Image(asset).resizable().scaledToFit().frame(width:209,height:243)
                .scaleEffect(x: hand == .right ? -1 : 1, y:1)
                .opacity(measurement.handIsValid(hand) ? 1 : 0.45)
            Text("\(hand.title) · \(hand == measurement.affectedHand ? "환측" : "건측")")
            Label(measurement.handIsValid(hand) ? "인식 완료" : "손을 확인하고 있어요", systemImage:measurement.handIsValid(hand) ? "checkmark.circle.fill" : "circle")
                .foregroundStyle(measurement.handIsValid(hand) ? ReachTheme.accent : ReachTheme.muted)
        }.font(.callout).accessibilityIdentifier("reach.hand-"+hand.rawValue)
    }
    private var setup: some View {
        VStack(spacing: 26) {
            ReachWindowHeading(title: "어느 쪽 팔이 환측인가요?", subtitle: "반대쪽 건측을 먼저 측정한 뒤, 선택한 환측의 세 동작을 측정합니다.")
            HStack(spacing: 20) {
                ForEach(AffectedHand.allCases) { hand in
                    Button {
                        chosenHand = hand
                        measurement.affectedSide = hand == .left ? .left : .right
                    } label: {
                        Label(hand == .left ? "왼팔" : "오른팔", systemImage: chosenHand == hand ? "checkmark.circle.fill" : "circle")
                            .frame(maxWidth: .infinity)
                    }
                    .buttonStyle(ReachPrimaryButton())
                    .overlay(Capsule().strokeBorder(chosenHand == hand ? ReachTheme.accent : .clear, lineWidth: 2))
                    .accessibilityAddTraits(chosenHand == hand ? [.isSelected] : [])
                }
            }
            ReachCard {
                VStack(alignment: .leading, spacing: 18) {
                    Label("편하게 앉아 팔이 지날 공간을 비워주세요.", systemImage: "chair")
                    Label("손목이 가려지지 않게 해주세요.", systemImage: "hand.raised")
                    Label("손가락은 편한 모양으로 두어도 괜찮아요.", systemImage: "hand.wave")
                }.font(.system(size: 18))
            }
            Text("버튼은 측정하지 않는 손이나 동반자가 눌러도 됩니다.").font(.callout).foregroundStyle(ReachTheme.muted)
            DisclosureGroup("동반자 안내") {
                Text("자세가 흐트러지면 바로잡아주세요. 팔을 대신 움직이지 않아요. 작은 물건과 팔 전체의 간섭은 직접 확인해주세요.")
                    .font(.callout).foregroundStyle(ReachTheme.muted)
            }
            #if DEBUG
            DisclosureGroup("개발 도구") {
                Button("시뮬레이터 데모") { Task { await start(demo: true) } }
                    .disabled(chosenHand == nil || session.isOpening)
                Text("합성 입력입니다. 실제 손 추적은 Vision Pro에서 확인해야 합니다.").font(.caption)
            }
            #endif
            if let error = session.errorMessage { Text(error).font(.callout).foregroundStyle(ReachTheme.amber) }
        }
    }

    private var needsHandRecovery: Bool {
        !session.isUserPaused && session.showHandRecovery &&
        [.checking, .calibrating, .spaceChecking, .movementPreview, .measuring].contains(session.phase)
    }
    private var actionTitle: String {
        if session.isUserPaused { return "잠시 쉬어도 괜찮아요" }
        if needsHandRecovery { return "손을 다시 확인하고 있어요" }
        switch session.phase {
        case .positioning: return "편하게 앉아 정면을 봐주세요."
        case .checking: return "\(session.hand.title)을 측정하겠습니다.\n손을 몸 앞에 보여주세요."
        case .spaceChecking: return "팔을 움직일 공간을 확인해요."
        case .calibrating: return "동작을 확인하고 출발점을 정해주세요."
        case .movementPreview: return session.preparationNeedsReturn ? "파란 출발 영역으로 돌아와주세요." : "\(session.preparationRemaining)초 후 측정을 시작해요."
        default: return session.currentRoute.title
        }
    }
    private var actionInstruction: String {
        if session.isUserPaused { return "‘계속하기’를 누르면 같은 동작을 이어갑니다." }
        if needsHandRecovery { return "손목을 가린 소매나 반대 손을 치워주세요. 다시 인식된 위치부터 기록합니다." }
        switch session.phase {
        case .positioning: return "앞을 본 상태에서 ‘여기서 시작’을 눌러 기준을 고정해요."
        case .checking: return "손가락은 편하게 두고 손목이 보이도록 해주세요."
        case .spaceChecking: return "주변을 천천히 둘러보고 책상과 팔이 지날 공간을 확인해주세요."
        case .movementPreview: return session.preparationNeedsReturn ? "지금 위치가 더 편하면 출발점을 다시 정할 수 있어요." : "손을 완전히 고정할 필요는 없어요. 준비가 더 필요하면 쉬어도 됩니다."
        default:
            switch session.currentRoute {
            case .horizontalSweep: return "몸 앞에서 좌우로 크게 움직인 뒤, 같은 길로 출발 영역에 돌아와주세요."
            case .frontalArc: return "위로 가능한 만큼 큰 호를 그린 뒤, 같은 길로 돌아와주세요."
            default: return "편한 낮은 위치에서 팔을 앞으로 올린 뒤 같은 출발 영역으로 내려주세요."
            }
        }
    }

    private var showsMovementMedia: Bool {
        [.calibrating, .movementPreview, .measuring].contains(session.phase)
    }
    private var movementInstruction: String {
        if session.usesBallGuidance {
            return session.phase == .measuring ? "공을 따라 손을 움직이세요" : "공을 향해 팔을 뻗어주세요"
        }
        switch session.currentRoute {
        case .horizontalSweep: return "팔을 몸 앞에서 좌우로 크게 움직인 뒤,\n같은 길로 출발 영역에 돌아와주세요."
        case .frontalArc: return "팔을 위로 가능한 만큼 큰 호로 움직인 뒤,\n같은 길로 출발 영역에 돌아와주세요."
        default: return "편한 낮은 위치에서 팔을 앞으로 올린 뒤,\n같은 출발 영역으로 내려주세요."
        }
    }
    private var movementStatusHint: String {
        if session.isUserPaused { return "‘계속하기’를 누르면 같은 동작을 이어갑니다." }
        if needsHandRecovery { return "손목을 보이게 해주세요. 인식되면 같은 동작을 이어갑니다." }
        if session.phase == .calibrating { return "영상 안내 후 손을 편한 출발 위치에 두면 자동으로 준비해요." }
        if session.phase == .movementPreview {
            if session.canStartFirstMovement { return "준비됐어요. ‘측정 시작’을 눌러주세요." }
            return session.preparationNeedsReturn ? "파란 출발 영역으로 돌아와주세요. 필요하면 출발점을 다시 정할 수 있어요." : "\(session.preparationRemaining)초 후 시작 · 지금 출발 영역에서 준비해주세요."
        }
        if !session.environmentWarning.isEmpty {
            return session.environmentHasObservation ? "손 주변 물건을 확인해주세요." : "주변 면 인식을 기다리고 있어요."
        }
        if session.usesBallGuidance && session.ballGuidance.state == .finished { return "공 안내가 끝났어요. 가능한 범위에서 움직인 뒤 출발 영역으로 돌아오세요." }
        return session.movementReturnInstruction
    }
    private func movementWindow(size: CGSize) -> some View {
        let layout = ReachMovementLayout(available: size)
        let instruction = session.instructionID
        return VStack(spacing: ReachMovementLayout.spacing) {
            if session.usesBallGuidance {
                ZStack(alignment:.topLeading) {
                    Image("ReachBallGlow").resizable().frame(width:500,height:91).blur(radius:30)
                        .frame(width:500,height:250,alignment:.bottom).accessibilityHidden(true)
                    HStack(spacing:0) {
                        Text("\(session.routeIndex+1)").foregroundStyle(Color("ReachGuideLime"))
                        Text("/3").foregroundStyle(ReachTheme.muted)
                    }.font(.system(size:17,weight:.semibold)).padding(.horizontal,16).padding(.vertical,6)
                        .background(.white.opacity(0.16),in:.capsule).padding(20)
                        .accessibilityIdentifier("reach.ball-progress")
                    Text(movementInstruction).font(.system(size:24,weight:.semibold))
                        .multilineTextAlignment(.center).frame(width:500,height:250)
                        .accessibilityIdentifier("reach.movement-heading")
                }.frame(width:500,height:250).clipShape(.rect(cornerRadius:36)).glassBackgroundEffect(in:.rect(cornerRadius:36))
            } else {
                HStack {
                    Text("환측 측정").font(.caption)
                    ReachWindowProgress(hand: session.hand, routeIndex: session.routeIndex)
                }.frame(height:ReachMovementLayout.progressHeight)
                Text(movementInstruction).font(.system(size:26,weight:.bold)).lineSpacing(3)
                    .multilineTextAlignment(.center).frame(maxWidth:.infinity)
                    .frame(height:ReachMovementLayout.headingHeight).accessibilityIdentifier("reach.movement-heading")
            }
            MovementInstructionVideo(route: session.currentRoute, hand: session.hand,
                paused: session.isUserPaused, showsStillFrame: ![.calibrating, .movementPreview].contains(session.phase),
                mediaHeight: layout.mediaHeight, compact: true,
                allowsReplay: [.calibrating, .movementPreview].contains(session.phase), instructionEvent: { event in
                    session.handleInstructionPlayback(event, id:instruction)
                })
                .frame(width: layout.mediaWidth)
                .id(instruction)
            VStack(spacing: 4) {
                stateIndicator
                Text(movementStatusHint).font(.caption).foregroundStyle(ReachTheme.muted)
                    .multilineTextAlignment(.center).lineLimit(2)
            }.frame(height: ReachMovementLayout.statusHeight)
                .accessibilityIdentifier("reach.movement-status")
        }
        .padding(.horizontal, ReachMovementLayout.inset)
        .padding(.vertical, ReachMovementLayout.inset)
        .frame(maxWidth: .infinity)
    }
    private var trackingDetails: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("인식 상태 자세히").font(.headline)
            Text(session.trackingDetail)
            Text("머리–손 \(Int(session.currentDistance * 100)) cm · 기록 \(session.samples.count)개")
            Text("창 아래 막대로 안내창을 옮길 수 있어요. 자리를 옮겼다면 다시 측정해주세요.")
        }.font(.callout).foregroundStyle(ReachTheme.muted).padding(24).frame(width: 380)
    }

    private func liveControls(mediaHeight: CGFloat) -> some View {
        VStack(spacing: 22) {
            ReachWindowProgress(hand: session.hand, routeIndex: session.routeIndex)
            ReachWindowHeading(title: actionTitle, subtitle: actionInstruction)
            if session.phase == .checking || session.phase == .positioning {
                Image("ReachPalmCheck").resizable().scaledToFit().frame(height: min(210, mediaHeight))
                    .accessibilityLabel("편하게 손을 보여주세요")
            }
            if session.phase == .spaceChecking { EnvironmentFeedback().environment(session) }
            stateIndicator
            DisclosureGroup("인식 상태 자세히", isExpanded: $showsTrackingDetails) { trackingDetails }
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
                Text(session.isUserPaused ? "휴식 중 · 기록 멈춤" : (needsHandRecovery ? "손 확인 중 · 현재 동작 유지" : (session.phase == .measuring ? "측정 중" : "준비 중")))
                    .font(.system(size: 22, weight: .bold))
            }.foregroundStyle(session.isUserPaused || needsHandRecovery ? ReachTheme.amber : ReachTheme.ink)
        }.frame(maxWidth: .infinity).accessibilityIdentifier("reach.state")
    }

    private var storageStatus: some View {
        VStack(spacing: 8) {
            if measurement.storageState == .saving { ProgressView(measurement.protocolStage == .recognitionComplete ? "건측 공간 추정·저장 중…" : "파일 저장 중…").font(.callout) }
            if case .failed = measurement.storageState {
                Text("파일을 저장하지 못했어요. 측정 데이터는 유지하고 있습니다.")
                    .font(.callout).foregroundStyle(ReachTheme.amber).multilineTextAlignment(.center)
                DisclosureGroup("오류 자세히") { Text(measurement.storageMessage).font(.caption) }
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            } else if !measurement.storageMessage.isEmpty {
                Text(measurement.storageMessage).font(.callout).multilineTextAlignment(.center)
                    .foregroundStyle(ReachTheme.muted)
            }
            if measurement.canRetrySave {
                Button("저장 다시 시도") { Task { _ = await measurement.retrySave() } }.buttonStyle(ReachPrimaryButton())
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
            case .welcome:
                Button("측정 시작하기") { session.phase = .setup }.buttonStyle(ReachPrimaryButton())
            case .setup:
                Button(session.isOpening ? "준비 중…" : "계속") { Task { await start(demo: false) } }
                    .buttonStyle(ReachPrimaryButton()).disabled(chosenHand == nil || session.isOpening || measurement.hasUnsavedData)
            case .completed:
                Button("측정 다시하기") { measurement.reset() }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
            case .failed:
                Button("설정으로 돌아가기") { session.phase = .setup }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
            default:
                if showsMovementMedia { movementActions }
                else {
                    ViewThatFits(in: .horizontal) {
                        HStack(spacing: 14) { measurementButtons }
                        VStack(spacing: 12) { measurementButtons }
                    }
                }
            }
        }.padding(.horizontal, 20).padding(.top, showsMovementMedia ? 8 : 14).padding(.bottom, showsMovementMedia ? 12 : 24)
            .frame(maxWidth: .infinity)
            .background(ReachTheme.paper).background(.regularMaterial)
    }
    private var movementActions: some View {
        HStack(spacing: 12) {
            if session.usesBallGuidance && session.routeIndex == 0 && session.phase != .measuring {
                Button("측정 시작") { session.startFirstMovement() }.buttonStyle(ReachPrimaryButton())
                    .disabled(!session.canStartFirstMovement).accessibilityIdentifier("reach.measurement-start")
            }
            Button { session.toggleUserPause() } label: {
                Label(session.isUserPaused ? "계속하기" : "잠시 쉬기", systemImage: session.isUserPaused ? "play.fill" : "pause.fill")
            }.buttonStyle(ReachAuxiliaryButton()).accessibilityIdentifier("reach.pause")
            Menu {
                if session.phase == .calibrating || session.phase == .movementPreview {
                    Button(session.phase == .calibrating ? "수동으로 준비" : "출발점 다시 정하기") { session.confirmMovementStart() }.disabled(!session.canConfirmMovementStart)
                }
                Button("인식 상태 자세히", systemImage: "info.circle") { showsDiagnostics = true }
                if session.phase == .measuring {
                    Button("돌아오기 어렵다면 · 이 동작 마치기") { session.requestDirectionComplete() }.disabled(session.isUserPaused)
                }
                Button("종료", role: .destructive) { ReachDeviceDiagnostics.event("finish tapped phase=\(session.phase)"); session.finish(completed: false) }
            } label: { Label("더 보기", systemImage: "ellipsis") }
                .buttonStyle(ReachAuxiliaryButton())
                .popover(isPresented: $showsDiagnostics) { trackingDetails }
        }.frame(maxWidth: .infinity).accessibilityIdentifier("reach.movement-actions")
    }
    @ViewBuilder private var measurementButtons: some View {
        if measurement.protocolStage != .affected {
            Button("다시 인식하기") { session.recalibrateSeat() }.buttonStyle(ReachPrimaryButton()).disabled(measurement.hasUnsavedData)
        }
        if session.phase == .positioning && measurement.protocolStage == .affected {
            Button("여기서 시작") {
                ReachDeviceDiagnostics.event("seat tapped enabled=\(session.canConfirmSeat) phase=\(session.phase)")
                session.confirmSeatReference()
                ReachDeviceDiagnostics.event("seat handled phase=\(session.phase)")
            }.buttonStyle(ReachPrimaryButton()).disabled(!session.canConfirmSeat)
        }
        if session.phase == .calibrating || session.phase == .movementPreview {
            Button(session.phase == .calibrating ? "이 위치에서 준비" : "출발점 다시 정하기") { session.confirmMovementStart() }
                .buttonStyle(ReachPrimaryButton()).disabled(!session.canConfirmMovementStart)
        }
        if session.phase == .spaceChecking {
            Button("자리를 옮겼어요 · 다시 시작") { session.recalibrateSeat() }.buttonStyle(ReachPrimaryButton())
        }
        if [.calibrating, .movementPreview, .measuring].contains(session.phase) {
            Button(session.isUserPaused ? "계속하기" : "잠시 쉬기") { session.toggleUserPause() }.buttonStyle(ReachPrimaryButton())
        }
        Button("종료", role: .destructive) { ReachDeviceDiagnostics.event("finish tapped phase=\(session.phase)"); session.finish(completed: false) }.buttonStyle(ReachPrimaryButton())
    }

    private var unaffectedSummary: some View {
        VStack(spacing:22) {
            ReachWindowHeading(title:"건측 리치 기록",subtitle:"인식 시점의 측정값과 모델 기반 추정을 구분해 저장해요.")
            if let pose = measurement.record?.forwardReach {
                Text("\(pose.hand.title) · 머리 기준 전방 거리 \(Int(pose.forwardDistance*100)) cm")
                Text("이 거리는 실제 팔 길이가 아니며, 팔꿈치의 완전한 신전은 확인하지 않았어요.").font(.callout).foregroundStyle(ReachTheme.muted)
            } else { Text("유효한 양손 인식 자세를 기록하기 전에 종료됐어요.") }
            if let model = measurement.unaffectedResult?.modeledReach {
                Text("모델 기반 추정 · \(model.points.count)개 자세 샘플")
                Text("추정 어깨 위치·분절 비율·관절 범위에 의존하며, 실제 측정 공간이나 임상 검증 결과가 아닙니다.").font(.callout).foregroundStyle(ReachTheme.muted)
            }
            Text("환측 측정은 진행하지 않았어요. 새 측정에서는 양손을 다시 인식합니다.").font(.callout)
        }.multilineTextAlignment(.center)
    }
    private var results: some View {
        VStack(spacing: 22) {
            Text("현재 나의 가동 범위").font(.system(size: 29, weight: .bold))
            Text(!measurement.savedRecordCommitVerified ? "저장 완료 확인 불가 · 기록 조회" : (measurement.record?.workflowStatus == "completed" ? (measurement.record?.measurementProtocol == .affectedThreePlaneV1 ? "환측 측정 완료" : "양팔 측정 완료") : "측정 중단 또는 일부 데이터"))
                .font(.callout).foregroundStyle(ReachTheme.muted)
            Picker("결과 팔", selection: Bindable(measurement).selectedResultHand) {
                ForEach(measurement.record?.arms.filter { $0.report != nil }.map(\.hand) ?? [], id: \.self) { hand in
                    Text(hand.title).tag(hand)
                }
            }.pickerStyle(.segmented)
            if measurement.isViewingSavedRecord {
                Text("과거 기록 조회 · 새 측정은 처음부터 시작하며 이전 손 좌표와 합치지 않아요.").font(.caption)
            }
            if let report = measurement.selectedReport {
                if report.isDemo { Text("시뮬레이션 결과 · 실제 환자 데이터가 아닙니다").font(.caption).foregroundStyle(ReachTheme.amber) }
                ReachRegionView(report: report)
                Text("실제 관측과 추정을 구분해 확인해주세요. 미측정 영역은 도달 불가능하다는 뜻이 아닙니다.")
                    .font(.callout).foregroundStyle(ReachTheme.muted).multilineTextAlignment(.center)
                if report.samples.isEmpty { Text("손 위치를 기록하지 못했어요. 다시 측정해주세요.").foregroundStyle(ReachTheme.amber) }
                DisclosureGroup("상세 기록") {
                    VStack(alignment: .leading, spacing: 20) {
                        ReachCloud(samples: report.samples).frame(height: 280)
                        ReachResultDetails(report: report)
                        TrackingGapSummary(gaps: report.trackingGaps ?? [])
                    }.padding(.top, 12)
                }
            } else {
                Text("이 팔의 완료 보고서가 없어요. 저장된 원본 관측은 유지됩니다.").foregroundStyle(ReachTheme.muted)
            }
            if let pose = measurement.unaffectedRecord?.forwardReach {
                Text("건측 \(pose.hand.title)의 인식 시점 리치와 모델 기반 추정은 별도 attempt에 저장됐어요.").font(.caption)
            }
            Text("자리를 옮기면 새로 측정해주세요.").font(.caption).foregroundStyle(ReachTheme.muted)
        }
    }
    private var failure: some View {
        ReachWindowHeading(title: "측정을 진행할 수 없어요", subtitle: session.errorMessage ?? "손 추적 상태를 확인해주세요.")
    }
    private func start(demo: Bool) async {
        guard !session.isOpening, !session.spaceIsOpen, !measurement.hasUnsavedData else { return }
        measurement.affectedSide = chosenHand == .right ? .right : .left
        ReachDeviceDiagnostics.event("start tapped demo=\(demo)")
        session.usesBallGuidance = true
        measurement.beginWithUnaffected(demo:demo)
        session.isOpening = true
        ReachMeasurementImmersion.setMeasuring(true)
        defer { session.isOpening = false }
        switch await openMeasurementSpace() {
        case .opened:
            ReachDeviceDiagnostics.event("space opened")
            session.spaceIsOpen = true
            session.mainWindowHidden = false
        case .userCancelled:
            ReachMeasurementImmersion.setMeasuring(false); session.phase = .setup; session.errorMessage = "공간 열기를 취소했어요. 다시 시작할 수 있어요."
        case .error:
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

}

#Preview { let session = ReachSession(); ContentView().environment(session).environment(ReachMeasurementCoordinator(session:session)) }
