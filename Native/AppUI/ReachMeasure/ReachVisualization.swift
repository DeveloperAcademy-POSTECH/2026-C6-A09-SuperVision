import Foundation
import simd

enum ReachNarrationClip: String, Encodable {
    case purpose
    case bothHands = "both-hands"
    case leftHand = "left-hand"
    case rightHand = "right-hand"
    case movement
    case retry
    case returnToStart = "return-to-start"
    case completion
    case gameEntry = "game-entry"
}

enum ReachGuidanceCopy {
    static var completion: String { DynoLanguage.localized("측정을 마쳤습니다. 팔의 가동범위를 확인해 주세요.") }

    static var moveWithinComfort: String { DynoLanguage.localized("공을 따라 무리하지 않는 범위에서\n손을 움직여 주세요.") }
    static var sweepRetry: String { DynoLanguage.localized("정확한 측정을 위해\n한 번 더 진행하겠습니다.") }
    static func placeHand(_ hand: AffectedHand) -> String {
        DynoLanguage.localized(hand == .left ? "공을 향해 왼손을 뻗으세요." : "공을 향해 오른손을 뻗으세요.")
    }
    static var returnReminder: String { DynoLanguage.localized("처음 손을 뻗었던 위치로 천천히 돌아와 주세요") }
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
    var pathPreview: [ReachDisplayPoint]=[]
    var hasGuidanceBall=false; var guidanceBall: ReachDisplayPoint?; var guidanceProgress=0.0; var guidanceState="waiting"
    var spatialProgress: ReachSpatialProgressSnapshot?
    var route=0; var demo=false
    var showTrail=false; var trailSegments: [Int]=[]; var trailKey=""
}
// Display-only state. Never referenced by the session, detector, workspace or store.
@MainActor final class ReachVisualizationState {
    static let shared = ReachVisualizationState()
    static let maximumPoints=1024
    private static let guidePaths = {
        let segmentCount = 26
        return Dictionary(uniqueKeysWithValues: AffectedHand.allCases.map { hand in
            let positions = (0...segmentCount).map { index in
                ReachContinuousSweep.position(progress: Double(index) / Double(segmentCount), hand: hand)
            }
            return (hand, positions)
        })
    }()
    var spatialPlacement=ReachSpatialPlacement()
    fileprivate let spatialStream=UUID().uuidString
    private var spatialSequence=0
    private var key=""
    private var count = -1
    private var points: [ReachDisplayPoint]=[]
    private var segments: [Int]=[]
    func frame(session: ReachSession, includeSpatialProgress: Bool = true, previewFirstBall: Bool = false) -> UnityDisplayFrame {
        let measuring=session.spaceIsOpen && session.phase == .measuring
        let preparing: Set<ReachSession.Phase> = [.positioning,.checking,.calibrating,.movementPreview]
        let showsFirstBall = previewFirstBall && session.spaceIsOpen &&
            session.waitingForBothHands && session.frameID != nil
        var result=UnityDisplayFrame()
        spatialSequence += 1
        result.spatialProgress=spatialSnapshot(session:session,enabled:includeSpatialProgress && !showsFirstBall,sequence:spatialSequence,generatedAt:Date().timeIntervalSince1970)
        result.hasPalm=session.spaceIsOpen && (preparing.contains(session.phase) || measuring) && session.palmWorld != nil && !session.isUserPaused
        result.palm=session.palmWorld.map(ReachDisplayPoint.init)
        result.hasStart=[.movementPreview,.measuring].contains(session.phase) && session.movementStartWorld != nil
        result.start=session.movementStartWorld.map(ReachDisplayPoint.init)
        result.hasGuidanceBall = session.spatialGuidanceRequested && session.spaceIsOpen && !session.waitingForBothHands &&
            [.calibrating, .movementPreview, .measuring].contains(session.phase)
        result.showStartMarker = result.hasStart && result.hasGuidanceBall && includeSpatialProgress
        result.guidanceBall=result.hasGuidanceBall ? ReachDisplayPoint(session.ballPosition) : nil
        result.guidanceProgress=session.ballGuidance.progress; result.guidanceState=session.ballGuidance.state.rawValue
        // Present the stationary ball while the window plays the two-hand confirmation.
        if showsFirstBall {
            result.hasGuidanceBall = true
            result.guidanceBall = ReachDisplayPoint(session.worldPosition(ReachContinuousSweep.start))
        }
        result.radius=ReachSession.startMarkerRadius; result.demo=session.isDemo
        if result.hasGuidanceBall, result.spatialProgress?.visible == true,
           !session.isUserPaused, !session.isAnnouncingSweepRetry,
           !session.showsMovementCompletionCheck, session.ballGuidance.state != .finished {
            result.pathPreview = (Self.guidePaths[session.hand] ?? []).map { position in
                return ReachDisplayPoint(session.worldPosition(position))
            }
        }
        guard measuring else { key=""; count = -1; points=[]; segments=[]; return result }
        let observations=session.rawObservations
        let currentKey="\(session.hand.rawValue)/\(session.currentRoute.rawValue)/\(session.presentationAttemptID ?? "")"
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
    var hideInstructionPanel = false
    var motionProgress: Float = 0
    var handLabel = ""
    var narration: String = ""
    var narrationClip: ReachNarrationClip? = nil
    var remindsReturn = false
    var feedbackID: String = ""
    var feedbackKind: String = ""
    var continuousSweep = false

    var showsPanelCheck: Bool {
        state == "movementCompleted" || state == "completed" || state == "startRecognized"
    }
    var panelFill: Double {
        if continuousSweep && state == "startRecognized" { return 0 }
        if showsPanelCheck { return 1 }
        guard ["measuring", "returning", "trackingLost"].contains(state), motionProgress.isFinite else { return 0 }
        return Double(min(1, max(0, motionProgress)))
    }
}
extension ReachVisualizationState {
    func spatialSnapshot(session s: ReachSession, enabled: Bool, sequence: Int, generatedAt: Double) -> ReachSpatialProgressSnapshot {
        let armCompleted = s.routeObservations.contains {
            $0.route == .continuousSweep && [.automaticRoundTrip, .userConfirmed].contains($0.endReason)
        }
        // Keep the reserved slots in the Unity display packet.
        let done = [armCompleted, false, false]
        let completed = armCompleted && s.hand == .right
        let visible = enabled && s.spatialGuidanceRequested && s.spaceIsOpen && !s.waitingForBothHands &&
            s.frameID != nil && [.calibrating, .movementPreview, .measuring, .completed].contains(s.phase)
        let lost = s.palmWorld == nil || s.showHandRecovery
        let motionInstruction = s.isSweepGuideMoving ? ReachGuidanceCopy.moveWithinComfort : ""
        var state = "preparing"
        var instruction = s.visiblePreparationHint ?? ReachGuidanceCopy.placeHand(s.hand)
        var status = s.hand == .right ? DynoLanguage.localized("왼팔 측정 완료 · 오른팔을 준비하세요") : DynoLanguage.localized("현재 동작을 준비하고 있어요")
        var tracking = lost ? "lost" : "normal"
        if s.showsMovementCompletionCheck { state="movementCompleted";instruction="✓";status=DynoLanguage.localized("동작 측정 완료");tracking="unknown" }
        else if completed { state="completed";instruction=DynoLanguage.localized("양팔 측정이 완료됐어요");status=DynoLanguage.localized("측정 결과를 저장하고 있어요");tracking="unknown" }
        else if s.report?.completed == true {
            state="movementCompleted";instruction="✓";status=DynoLanguage.localized("왼팔 측정 완료");tracking="unknown"
        }
        else if s.phase == .completed { state="interrupted";instruction=DynoLanguage.localized("측정을 종료했어요");status=DynoLanguage.localized("완료한 동작만 표시해요");tracking="unknown" }
        else if s.isUserPaused { state="paused";instruction=DynoLanguage.localized("잠시 쉬는 중이에요");status=DynoLanguage.localized("2D 창에서 측정을 이어갈 수 있어요");tracking="paused" }
        else if s.isAnnouncingSweepRetry { state="sweepRetry";instruction=ReachGuidanceCopy.sweepRetry;status=DynoLanguage.localized("현재 팔을 다시 측정해요");tracking="unknown" }
        else if s.showsStartRecognitionCheck { state="startRecognized";instruction="✓";status=DynoLanguage.localized("손 인식·출발점 준비 완료") }
        else if s.isAnnouncingMovement {
            state="movementInstruction"
            instruction=s.pendingMovementTrackingHint ?? ReachGuidanceCopy.moveWithinComfort
            status=DynoLanguage.localized("안내 음성 후 공이 출발해요")
        }
        else if s.isGuidingReturn {
            state="returning";instruction=s.showsReturnReminder ? ReachGuidanceCopy.returnReminder : motionInstruction;status=DynoLanguage.localized("손의 복귀를 확인하고 있어요")
        }
        else if lost && (s.phase == .measuring || s.movementStartWorld != nil) {
            state="trackingLost"
            instruction=DynoLanguage.localized(s.hand == .left ? "왼손을 다시 보여주세요" : "오른손을 다시 보여주세요")
            status=DynoLanguage.localized("손 추적 누락 · 같은 동작에서 대기 중이에요")
        }
        else if s.phase == .measuring {
            state="measuring";instruction=motionInstruction;status=DynoLanguage.localized("손 추적 정상 · 실제 손의 움직임을 관측해요")
            if s.ballGuidance.state == .finished { status=DynoLanguage.localized("공 안내 완료 · 가능한 범위에서 움직인 뒤 출발 영역으로 돌아오세요") }
        }
        let bars = done.map { Float($0 ? 1 : 0) }
        let position = s.worldPosition(spatialPlacement.anchor(start: ReachContinuousSweep.start))
        let narration: String
        let narrationClip: ReachNarrationClip?
        switch state {
        case "sweepRetry":
            narration = ReachGuidanceCopy.sweepRetry
            narrationClip = .retry
        case "preparing":
            narration = ReachGuidanceCopy.placeHand(s.hand)
            narrationClip = s.hand == .left ? .leftHand : .rightHand
        case "movementInstruction":
            narration = ReachGuidanceCopy.moveWithinComfort
            narrationClip = .movement
        case "returning" where s.showsReturnReminder:
            narration = ReachGuidanceCopy.returnReminder
            narrationClip = .returnToStart
        default:
            narration = ""
            narrationClip = nil
        }
        return .init(visible:visible,stream:spatialStream,sequence:sequence,generatedAt:generatedAt,attempt:s.presentationAttemptID ?? "pending",state:state,
            instruction:instruction,status:status,tracking:tracking,stage:0,bars:bars,completed:done,instructionAnchor:.init(s.worldPosition(spatialPlacement.instructionPosition)),anchor:.init(position),
            right:.init(s.right),up:.init([0,1,0]),forward:.init(s.forward),
            hideInstructionPanel: s.hand == .right && (s.showsMovementCompletionCheck || completed),
            motionProgress:Float(s.progressForSpatialBackdrop),
            handLabel:s.hand.title,narration:narration,narrationClip:narrationClip,
            remindsReturn:s.showsReturnReminder,feedbackID:s.feedbackID,feedbackKind:s.feedbackKind,continuousSweep:true)
    }
}

struct ReachSpatialPlacement {
    var instructionPosition=SIMD3<Float>(0,0,-0.85) // initial head front, fixed across movements
    var lift: Float=0.35
    var depth: Float=0.30
    var clearanceAbovePath: Float=0.14 // default half panel + ball radius + margin
    func anchor(start: SIMD3<Float>) -> SIMD3<Float> {
        var point=start + SIMD3<Float>(0,lift,-depth)
        point.y=max(point.y,0.70 + clearanceAbovePath)
        return point
    }
}
