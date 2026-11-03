import Foundation
import simd

struct ReachDisplayPoint: Codable, Equatable {
    var x: Float; var y: Float; var z: Float
    init(_ p: SIMD3<Float>) { x=p.x; y=p.y; z=p.z }
}
struct UnityDisplayFrame: Encodable {
    var hasTarget=false, hasPalm=false, hasStart=false
    var target: ReachDisplayPoint?; var palm: ReachDisplayPoint?; var start: ReachDisplayPoint?
    var radius: Float=0
    var trail: [ReachDisplayPoint]=[]; var guides: [ReachDisplayPoint]=[]
    var hasGuidanceBall=false; var guidanceBall: ReachDisplayPoint?; var guidanceProgress=0.0; var guidanceState="waiting"
    var route=0; var demo=false
    var showTrail=false; var trailSegments: [Int]=[]; var trailKey=""
}
// Display-only state. Never referenced by the session, detector, workspace or store.
@MainActor final class ReachVisualizationState {
    static let shared = ReachVisualizationState()
    static let maximumPoints=1024
    private var key=""
    private var count = -1
    private var points: [ReachDisplayPoint]=[]
    private var segments: [Int]=[]
    func frame(session: ReachSession) -> UnityDisplayFrame {
        let measuring=session.spaceIsOpen && session.phase == .measuring
        let preparing: Set<ReachSession.Phase> = [.positioning,.checking,.spaceChecking,.calibrating,.movementPreview]
        var result=UnityDisplayFrame()
        result.hasPalm=session.spaceIsOpen && (preparing.contains(session.phase) || (session.usesBallGuidance && measuring)) && session.palmWorld != nil && !session.isUserPaused
        result.palm=session.palmWorld.map(ReachDisplayPoint.init)
        result.hasStart=[.movementPreview,.measuring].contains(session.phase) && session.movementStartWorld != nil
        result.start=session.movementStartWorld.map(ReachDisplayPoint.init)
        result.hasGuidanceBall=session.usesBallGuidance && session.ballConfiguration.isValid && session.spaceIsOpen && !session.waitingForBothHands && [.calibrating,.movementPreview,.measuring].contains(session.phase)
        result.guidanceBall=result.hasGuidanceBall ? ReachDisplayPoint(session.ballPosition) : nil
        result.guidanceProgress=session.ballGuidance.progress; result.guidanceState=session.ballGuidance.state.rawValue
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
