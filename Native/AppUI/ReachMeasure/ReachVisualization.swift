import Foundation
import simd

enum ReachGuidanceCopy {
    static var displayOpening: String { DynoLanguage.localized(opening) }
    static var displayPreparation: String { DynoLanguage.localized(preparation) }
    static var displayNextPosition: String { DynoLanguage.localized(nextPosition) }
    static var displayReturnReminder: String { DynoLanguage.localized(returnReminder) }

    static func displayMovement(_ route: ReachRoute) -> String {
        DynoLanguage.localized(movement(route))
    }


    static let opening = "몸을 고정한 채 고개를 돌려 눈으로 공을 따라가 주세요."
    static let completion = "측정을 마쳤습니다. 현재 마비측 팔의 가동범위를 확인해 주세요."
    static let nextPosition = "다음 공을 눈으로 따라가 주세요."

    static let preparation = "편안하게 뻗을 수 있는 만큼 공을 향해 손을 뻗고, 그 자리에서 1초간 유지해 주세요"
    static let returnReminder = "처음 손을 뻗었던 위치로 천천히 돌아와 주세요"

    static func movement(_ route: ReachRoute) -> String {
        switch route {
        case .horizontalSweep: return "공을 따라 손을 좌우로 움직여 주세요."
        case .frontalArc: return "공을 따라 무지개를 그리듯 손을 움직여 주세요."
        case .sagittalArc: return "공을 따라 손을 위아래로 움직여 주세요."
        default: return "공을 따라 손을 움직여 주세요."
        }
    }
}

struct ReachDisplayPoint: Codable, Equatable {
    var x: Float; var y: Float; var z: Float
    init(_ p: SIMD3<Float>) { x=p.x; y=p.y; z=p.z }
}
struct UnityDisplayFrame: Encodable {
    var presentationID: Int64 = 0 // Display handoff only; never a measurement input.
    var hasTarget=false, hasPalm=false, hasStart=false
    var showStartMarker=false
    var target: ReachDisplayPoint?; var palm: ReachDisplayPoint?; var start: ReachDisplayPoint?
    var radius: Float=0
    var trail: [ReachDisplayPoint]=[]; var guides: [ReachDisplayPoint]=[]
    var hasGuidanceBall=false; var guidanceBall: ReachDisplayPoint?; var guidanceProgress=0.0; var guidanceState="waiting"
    var spatialProgress: ReachSpatialProgressSnapshot?
    var route=0; var demo=false
    var showTrail=false; var trailSegments: [Int]=[]; var trailKey=""
}
// Display-only state. Never referenced by the session, detector, workspace or store.
@MainActor final class ReachVisualizationState {
    static let shared = ReachVisualizationState()
    static let maximumPoints=1024
    var spatialPlacement=ReachSpatialPlacement()
    fileprivate let spatialStream=UUID().uuidString
    private var spatialSequence=0
    private var key=""
    private var count = -1
    private var points: [ReachDisplayPoint]=[]
    private var segments: [Int]=[]
    func frame(session: ReachSession, includeSpatialProgress: Bool = true) -> UnityDisplayFrame {
        let measuring=session.spaceIsOpen && session.phase == .measuring
        let preparing: Set<ReachSession.Phase> = [.positioning,.checking,.spaceChecking,.calibrating,.movementPreview]
        var result=UnityDisplayFrame()
        spatialSequence += 1
        result.spatialProgress=spatialSnapshot(session:session,enabled:includeSpatialProgress,sequence:spatialSequence,generatedAt:Date().timeIntervalSince1970)
        result.hasPalm=session.spaceIsOpen && (preparing.contains(session.phase) || (session.usesBallGuidance && measuring)) && session.palmWorld != nil && !session.isUserPaused
        result.palm=session.palmWorld.map(ReachDisplayPoint.init)
        result.hasStart=[.movementPreview,.measuring].contains(session.phase) && session.movementStartWorld != nil
        result.start=session.movementStartWorld.map(ReachDisplayPoint.init)
        result.hasGuidanceBall=session.spatialPresentationAllowed && session.usesBallGuidance && session.ballConfiguration.isValid && session.spaceIsOpen && !session.waitingForBothHands && ([.calibrating,.movementPreview,.measuring].contains(session.phase) || (session.spatialGuidanceRequested && [.checking,.spaceChecking].contains(session.phase)))
        result.showStartMarker = session.usesHeadFixedROM && result.hasStart && result.hasGuidanceBall && includeSpatialProgress
        result.guidanceBall=result.hasGuidanceBall ? ReachDisplayPoint(session.ballPosition) : nil
        result.guidanceProgress=session.displayedBallGuidance.progress; result.guidanceState=session.displayedBallGuidance.state.rawValue
        result.radius=session.usesHeadFixedROM ? ReachSession.startMarkerRadius : session.movementReturnRadius; result.route=session.routeIndex; result.demo=session.isDemo
        guard measuring else { key=""; count = -1; points=[]; segments=[]; return result }
        let observations=session.rawObservations
        let currentKey="\(session.hand.rawValue)/\(session.currentRoute.rawValue)/\(observations.first?.frameID ?? "")"
        result.trailKey=currentKey
        if key != currentKey || count != observations.count {
            let trace=Self.trajectory(observations, hand:session.hand, route:session.currentRoute, events:session.recordedEvents, world:session.worldPosition)
            points=trace.0; segments=trace.1; key=currentKey; count=observations.count
        }
        result.showTrail=true; result.trail=points; result.trailSegments=segments
        return result
    }
    static func trajectory(_ raw: [ReachRawObservation], hand: AffectedHand, route: ReachRoute,
                           events: [SessionEvent] = [], world: (SIMD3<Float>)->SIMD3<Float>) -> ([ReachDisplayPoint],[Int]) {
        let total = raw.reduce(0) { $0 + ($1.hand == hand && $1.route == route && $1.isPalmPathPoint ? 1 : 0) }
        let limit=min(total,maximumPoints)
        guard limit>0 else { return ([],[]) }
        var points: [ReachDisplayPoint]=[], segments: [Int]=[]
        points.reserveCapacity(limit); segments.reserveCapacity(limit)
        var index = 0
        ReachPalmPath.forEachPoint(in: raw, hand: hand, route: route, events: events) { _, position, stroke in
            let nextIndex = limit == 1 ? 0 : points.count * (total - 1) / (limit - 1)
            if points.count < limit && index == nextIndex {
                points.append(ReachDisplayPoint(world(position)))
                segments.append(stroke)
            }
            index += 1
        }
        return (points,segments)
    }
}

// Read-only completion slots. Each slot is empty until its actual movement completes.
struct ReachSpatialProgressSnapshot: Encodable {
    var visible: Bool
    var stream: String
    var sequence: Int
    var generatedAt: Double
    var attempt: String
    var state: String
    var instruction: String
    var status: String
    var tracking: String
    var stage: Int
    var bars: [Float]
    var completed: [Bool]
    var instructionAnchor: ReachDisplayPoint
    var anchor: ReachDisplayPoint
    var right: ReachDisplayPoint
    var up: ReachDisplayPoint
    var forward: ReachDisplayPoint
    var panelRevision: Int64 = 0
    var motionProgress: Float = 0
    var narration: String = ""
    var remindsReturn = false
    var feedbackID: String = ""
    var feedbackKind: String = ""
}
extension ReachVisualizationState {
    func spatialSnapshot(session s: ReachSession, enabled: Bool, sequence: Int, generatedAt: Double) -> ReachSpatialProgressSnapshot {
        let done = ReachRoute.allCases.map { route in s.routeObservations.contains { $0.route == route && [.automaticRoundTrip,.userConfirmed].contains($0.endReason) } }
        let completed = done.allSatisfy { $0 }
        let visible = enabled && s.spatialPresentationAllowed && s.usesBallGuidance && s.spaceIsOpen && !s.waitingForBothHands && s.frameID != nil &&
            ([.calibrating,.movementPreview,.measuring,.posturePaused,.completed].contains(s.phase) || (s.spatialGuidanceRequested && [.checking,.spaceChecking].contains(s.phase)))
        let lost = s.palmWorld == nil || s.showHandRecovery
        var state = "preparing", instruction = DynoLanguage.localized("공을 향해 팔을 뻗어주세요"), status = DynoLanguage.localized("현재 동작을 준비하고 있어요"), tracking = lost ? "lost":"normal"
        if s.routeIndex > 0 { status = DynoLanguage.localized("이전 동작 완료 · 다음 동작을 준비하세요") }
        if s.showsMovementCompletionCheck { state="movementCompleted";instruction="✓";status=DynoLanguage.localized("동작 측정 완료");tracking="unknown" }
        else if completed { state="completed";instruction=DynoLanguage.localized("세 동작 측정이 완료됐어요");status=DynoLanguage.localized("측정 결과를 저장하고 있어요");tracking="unknown" }
        else if s.phase == .completed { state="interrupted";instruction=DynoLanguage.localized("측정을 종료했어요");status=DynoLanguage.localized("완료한 동작만 표시해요");tracking="unknown" }
        else if s.isUserPaused || s.phase == .posturePaused { state="paused";instruction=DynoLanguage.localized("잠시 쉬는 중이에요");status=DynoLanguage.localized("2D 창에서 측정을 이어갈 수 있어요");tracking="paused" }
        else if s.isObservingBallStart || (s.usesHeadFixedROM && [.checking, .spaceChecking].contains(s.phase)) {
            if s.usesHeadFixedROM && s.routeIndex > 0 {
                state = "approaching"
                instruction = ReachGuidanceCopy.displayNextPosition
            } else {
                state = "observingStart"
                instruction = s.usesHeadFixedROM ? ReachGuidanceCopy.displayOpening : DynoLanguage.localized("공을 눈으로 따라가세요.")
            }
            if !s.canConfirmSeat { instruction = DynoLanguage.localized("공간 추적을 위해 고개를 들고 주변을 천천히 둘러봐 주세요.") }
            status = DynoLanguage.localized("공의 시작 위치를 확인해주세요")
            tracking = "unknown"
        }
        else if s.isShowingDemonstration { state="demonstrating";instruction=DynoLanguage.localized("공을 눈으로 따라가세요.");status=DynoLanguage.localized("시범 이동 · 측정 기록 제외");tracking="unknown" }
        else if s.showsStartRecognitionCheck { state="startRecognized";instruction="✓";status=DynoLanguage.localized("손 인식·출발점 준비 완료") }
        else if s.isAnnouncingMovement {
            state="movementInstruction";instruction=s.pendingMovementTrackingHint ?? ReachGuidanceCopy.displayMovement(s.currentRoute);status=DynoLanguage.localized("안내 음성 후 공이 출발해요")
        }
        else if s.isGuidingReturn {
            state="returning";instruction=s.showsReturnReminder ? ReachGuidanceCopy.displayReturnReminder : ReachGuidanceCopy.displayMovement(s.currentRoute);status=DynoLanguage.localized("손의 복귀를 확인하고 있어요")
        }
        else if lost && (s.phase == .measuring || s.movementStartWorld != nil) { state="trackingLost";instruction=DynoLanguage.localized("환측 손을 다시 보여주세요");status=DynoLanguage.localized("손 추적 누락 · 같은 동작에서 대기 중이에요") }
        else if s.phase == .measuring {
            state="measuring";instruction=s.usesHeadFixedROM ? ReachGuidanceCopy.displayMovement(s.currentRoute) : DynoLanguage.localized("공을 따라 손을 움직이세요.");status=DynoLanguage.localized("손 추적 정상 · 실제 손의 움직임을 관측해요")
            if s.ballGuidance.state == .finished { status=DynoLanguage.localized("공 안내 완료 · 가능한 범위에서 움직인 뒤 출발 영역으로 돌아오세요") }
        } else if s.canStartFirstMovement { status=DynoLanguage.localized("준비 완료 · 2D 창에서 측정 시작을 눌러주세요") }
        else if s.phase == .movementPreview { status=s.preparationNeedsReturn ? DynoLanguage.localized("출발 영역에서 준비해주세요"):DynoLanguage.localized("준비 중 · 조건이 충족되면 시작해요") }
        if state == "preparing" {
            if s.usesHeadFixedROM { instruction=s.visiblePreparationHint ?? ReachGuidanceCopy.displayPreparation }
            else if s.routeIndex > 0 { instruction=DynoLanguage.localized("한 번 더 공을 향해 팔을 뻗어주세요") }
        }
        let bars = done.map { Float($0 ? 1 : 0) }
        let start=s.ballConfiguration.position(route:s.currentRoute,hand:s.hand,progress:0)
        let position=s.worldPosition(spatialPlacement.anchor(start:start,configuration:s.ballConfiguration))
        let narration: String
        switch state {
        case "observingStart": narration = ReachGuidanceCopy.opening
        case "preparing": narration = ReachGuidanceCopy.preparation
        case "movementInstruction": narration = ReachGuidanceCopy.movement(s.currentRoute)
        case "returning" where s.showsReturnReminder: narration = ReachGuidanceCopy.returnReminder
        default: narration = ""
        }
        return .init(visible:visible,stream:spatialStream,sequence:sequence,generatedAt:generatedAt,attempt:s.frameID ?? "pending",state:state,
            instruction:instruction,status:status,tracking:tracking,stage:s.displayedRouteIndex,bars:bars,completed:done,instructionAnchor:.init(s.worldPosition(spatialPlacement.instructionPosition)),anchor:.init(position),
            right:.init(s.right),up:.init([0,1,0]),forward:.init(s.forward),motionProgress:s.usesHeadFixedROM ? Float(s.progressForSpatialBackdrop) : s.motionProgress,narration:s.usesHeadFixedROM ? narration : "",remindsReturn:s.showsReturnReminder,feedbackID:s.feedbackID,feedbackKind:s.feedbackKind)
    }
}

struct ReachSpatialPlacement {
    var instructionPosition=SIMD3<Float>(0,0,-0.85) // initial head front, fixed across movements
    var lift: Float=0.35
    var depth: Float=0.30
    var clearanceAbovePath: Float=0.14 // default half panel + ball radius + margin
    func anchor(start: SIMD3<Float>, configuration: ReachBallPathConfiguration) -> SIMD3<Float> {
        var point=start + SIMD3<Float>(0,lift,-depth)
        point.y=max(point.y,configuration.center.y+configuration.radius+clearanceAbovePath)
        return point
    }
}
