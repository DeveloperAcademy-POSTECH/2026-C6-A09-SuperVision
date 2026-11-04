import Foundation
import simd

enum ReachGuidanceCopy {
    static let opening = "몸을 고정한 채 고개를 돌려 눈으로 공을 따라가 주세요."
    static let returning = "시작점으로 돌아와 주세요."
    static let completion = "측정이 완료되었습니다. 마비측 팔의 현재 가동 범위입니다. ‘다음’ 버튼을 눌러 튜토리얼을 시작해 주세요."

    static func prepare(_ route: ReachRoute) -> String {
        switch route {
        case .frontalArc: return "다시 한 번 공을 향해 팔을 뻗고 2초 동안 유지해 주세요."
        case .sagittalArc: return "마지막으로 아래쪽 공을 향해 손을 뻗어 주세요."
        default: return "공을 향해 팔을 뻗고 2초 동안 유지해 주세요."
        }
    }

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
        result.radius=session.movementReturnRadius; result.route=session.routeIndex; result.demo=session.isDemo
        guard measuring else { key=""; count = -1; points=[]; segments=[]; return result }
        let observations=session.rawObservations
        let currentKey="\(session.hand.rawValue)/\(session.currentRoute.rawValue)/\(observations.first?.frameID ?? "")"
        result.trailKey=currentKey
        if key != currentKey || count != observations.count {
            let trace=Self.trajectory(observations, hand:session.hand, route:session.currentRoute, world:session.worldPosition)
            points=trace.0; segments=trace.1; key=currentKey; count=observations.count
        }
        result.showTrail=true; result.trail=points; result.trailSegments=segments
        return result
    }
    static func trajectory(_ raw: [ReachRawObservation], hand: AffectedHand, route: ReachRoute,
                           world: (SIMD3<Float>)->SIMD3<Float>) -> ([ReachDisplayPoint],[Int]) {
        func valid(_ sample: ReachRawObservation) -> Bool {
            sample.hand == hand && sample.route == route && sample.phase == "measuring" &&
            sample.inclusion == "observed" && sample.position?.vector.allFinite == true
        }
        let total=raw.reduce(0) { $0 + (valid($1) ? 1 : 0) }
        let limit=min(total,maximumPoints)
        guard limit>0 else { return ([],[]) }
        var points: [ReachDisplayPoint]=[], segments: [Int]=[]
        points.reserveCapacity(limit);segments.reserveCapacity(limit)
        var previous: ReachRawObservation?;var stroke=0, index=0, selected=0
        for sample in raw where sample.hand == hand && sample.route == route {
            guard valid(sample), let p=sample.position else { previous=nil;stroke+=1;continue }
            if let last=previous, last.segmentID != sample.segmentID || last.frameID != sample.frameID ||
                sample.sequence != last.sequence+1 || sample.time-last.time > 0.15 { stroke+=1 }
            let target=limit==1 ? 0 : selected*(total-1)/(limit-1)
            if selected<limit && index==target {
                points.append(ReachDisplayPoint(world(p.vector)));segments.append(stroke);selected+=1
            }
            index+=1;previous=sample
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
    var motionProgress: Float = 0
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
        var state = "preparing", instruction = "공을 향해 팔을 뻗어주세요", status = "현재 동작을 준비하고 있어요", tracking = lost ? "lost":"normal"
        if s.routeIndex > 0 { status = "이전 동작 완료 · 다음 동작을 준비하세요" }
        if s.showsMovementCompletionCheck { state="movementCompleted";instruction="✓";status="동작 측정 완료";tracking="unknown" }
        else if completed { state="completed";instruction="세 동작 측정이 완료됐어요";status="측정 결과를 저장하고 있어요";tracking="unknown" }
        else if s.phase == .completed { state="interrupted";instruction="측정을 종료했어요";status="완료한 동작만 표시해요";tracking="unknown" }
        else if s.isUserPaused || s.phase == .posturePaused { state="paused";instruction="잠시 쉬는 중이에요";status="2D 창에서 측정을 이어갈 수 있어요";tracking="paused" }
        else if s.isObservingBallStart || (s.usesHeadFixedROM && [.checking, .spaceChecking].contains(s.phase)) {
            if s.usesHeadFixedROM && s.routeIndex > 0 {
                state = "preparing"
                instruction = ReachGuidanceCopy.prepare(s.currentRoute)
            } else {
                state = "observingStart"
                instruction = s.usesHeadFixedROM ? ReachGuidanceCopy.opening : "공을 눈으로 따라가세요."
            }
            status = "공의 시작 위치를 확인해주세요"
            tracking = "unknown"
        }
        else if s.isShowingDemonstration { state="demonstrating";instruction="공을 눈으로 따라가세요.";status="시범 이동 · 측정 기록 제외";tracking="unknown" }
        else if s.showsStartRecognitionCheck { state="startRecognized";instruction="✓";status="손 인식·출발점 준비 완료" }
        else if s.isAnnouncingMovement {
            state="movementInstruction"; instruction=ReachGuidanceCopy.movement(s.currentRoute); status="안내가 끝나면 공이 움직여요"
        }
        else if s.isGuidingReturn {
            state="returning";instruction=ReachGuidanceCopy.returning;status="출발점에서 실제 손의 복귀를 확인하고 있어요"
        }
        else if lost && (s.phase == .measuring || s.movementStartWorld != nil) { state="trackingLost";instruction="환측 손을 다시 보여주세요";status="손 추적 누락 · 같은 동작에서 대기 중이에요" }
        else if s.phase == .measuring {
            state="measuring";instruction=s.usesHeadFixedROM ? ReachGuidanceCopy.movement(s.currentRoute) : "공을 따라 손을 움직이세요.";status="손 추적 정상 · 실제 손의 움직임을 관측해요"
            if s.ballGuidance.state == .finished { status="공 안내 완료 · 가능한 범위에서 움직인 뒤 출발 영역으로 돌아오세요" }
        } else if s.canStartFirstMovement { status="준비 완료 · 2D 창에서 측정 시작을 눌러주세요" }
        else if s.phase == .movementPreview { status=s.preparationNeedsReturn ? "출발 영역에서 준비해주세요":"준비 중 · 조건이 충족되면 시작해요" }
        if state == "preparing" {
            if s.usesHeadFixedROM { instruction=ReachGuidanceCopy.prepare(s.currentRoute) }
            else if s.routeIndex > 0 { instruction="한 번 더 공을 향해 팔을 뻗어주세요" }
        }
        let bars = done.map { Float($0 ? 1 : 0) }
        let start=s.ballConfiguration.position(route:s.currentRoute,hand:s.hand,progress:0)
        let position=s.worldPosition(spatialPlacement.anchor(start:start,configuration:s.ballConfiguration))
        return .init(visible:visible,stream:spatialStream,sequence:sequence,generatedAt:generatedAt,attempt:s.frameID ?? "pending",state:state,
            instruction:instruction,status:status,tracking:tracking,stage:s.displayedRouteIndex,bars:bars,completed:done,instructionAnchor:.init(s.worldPosition(spatialPlacement.instructionPosition)),anchor:.init(position),
            right:.init(s.right),up:.init([0,1,0]),forward:.init(s.forward),motionProgress:s.usesHeadFixedROM ? Float(s.progressForSpatialBackdrop) : s.motionProgress,feedbackID:s.feedbackID,feedbackKind:s.feedbackKind)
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
