import Foundation
import simd
// ReachBoundaryModel lives in Native/SwiftCore (UnityFramework) so the game can load it.
// Mac checks compile that file into the same module instead.
#if canImport(UnityFramework)
import UnityFramework
#endif

// Pure data API. No SwiftUI, ReachSession or scene dependency.
enum ReachAffectedSide: String, Codable, CaseIterable { case left, right }
// Missing identifier + schema 1 is the historical bilateral protocol.
// New protocols must opt in explicitly; never infer completion from empty arm slots.
enum ReachMeasurementProtocol: String, Codable {
    case affectedThreePlaneV1 = "affected-three-plane-v1"
    static func validate(version: Int, identifier: Self?) throws {
        guard version == 1 || version == 2 else { throw ReachDataError.unsupportedVersion(version) }
        guard (version == 1 && identifier == nil) || (version == 2 && identifier == .affectedThreePlaneV1) else {
            throw ReachDataError.invalid("schema / measurement protocol")
        }
    }
}
struct ReachFrame: Codable {
    var id: String
    var worldEpochID: String
    var origin = "initialHead"
    var units = "m"
    var axes = "+x right; +y up; -z forward; right-handed"
    var matrixLayout = "column-major"
    var canonicalWorldFromMeasurement: [Float]
    var requiresRegistrationOnLoad = true
    init(id: String = UUID().uuidString, worldEpochID: String, origin: SIMD3<Float>, right: SIMD3<Float>, forward: SIMD3<Float>) {
        self.id = id; self.worldEpochID = worldEpochID
        canonicalWorldFromMeasurement = [right.x,right.y,right.z,0, 0,1,0,0,
            -forward.x,-forward.y,-forward.z,0, origin.x,origin.y,origin.z,1]
    }
    func unityWorld(_ p: Position3D, registeredWorldEpochID: String) throws -> Position3D {
        guard registeredWorldEpochID == worldEpochID else { throw ReachDataError.registrationRequired }
        try validate()
        let m = canonicalWorldFromMeasurement, v = p.vector
        return Position3D([m[0]*v.x+m[4]*v.y+m[8]*v.z+m[12],
                           m[1]*v.x+m[5]*v.y+m[9]*v.z+m[13],
                          -(m[2]*v.x+m[6]*v.y+m[10]*v.z+m[14])])
    }
    func measurementPosition(unityWorld: Position3D, registeredWorldEpochID: String) throws -> Position3D {
        guard registeredWorldEpochID == worldEpochID else { throw ReachDataError.registrationRequired }
        try validate()
        guard unityWorld.vector.allFinite else { throw ReachDataError.invalid("Unity world position") }
        let m=canonicalWorldFromMeasurement, delta=SIMD3<Float>(unityWorld.x,unityWorld.y,-unityWorld.z)-SIMD3<Float>(m[12],m[13],m[14])
        return Position3D([simd_dot(delta,[m[0],m[1],m[2]]),simd_dot(delta,[m[4],m[5],m[6]]),simd_dot(delta,[m[8],m[9],m[10]])])
    }
    func validate() throws {
        let m = canonicalWorldFromMeasurement
        guard !id.isEmpty, !worldEpochID.isEmpty, origin == "initialHead", units == "m", matrixLayout == "column-major",
              requiresRegistrationOnLoad, axes == "+x right; +y up; -z forward; right-handed",
              m.count == 16, m.allSatisfy(\.isFinite), abs(m[3])+abs(m[7])+abs(m[11])+abs(m[15]-1) < 0.0001 else { throw ReachDataError.invalid("coordinate frame") }
        let x = SIMD3<Float>(m[0],m[1],m[2]), y = SIMD3<Float>(m[4],m[5],m[6]), z = SIMD3<Float>(m[8],m[9],m[10])
        guard abs(simd_length(x)-1)<0.001, abs(simd_length(y)-1)<0.001, abs(simd_length(z)-1)<0.001,
              abs(simd_dot(x,y))<0.001, abs(simd_dot(x,z))<0.001, abs(simd_dot(y,z))<0.001,
              simd_dot(simd_cross(x,y),z)>0.999 else { throw ReachDataError.invalid("non-rigid frame") }
    }
}
struct ReachTrackingFlag: Codable {
    var name: String; var known: Bool; var value: Bool
    static func flags(_ state: HandTrackingState) -> [Self] {
        [("providerRunning",state.providerRunning),("handTracked",state.handTracked),("skeletonAvailable",state.skeletonAvailable),
         ("wristTracked",state.wristTracked),("middleFingerKnuckleTracked",state.middleFingerKnuckleTracked)]
            .map { .init(name:$0.0,known:$0.1 != nil,value:$0.1 ?? false) }
    }
}
struct ReachRawObservation: Codable {
    var id: String
    var sequence: Int
    var time: Double // monotonic seconds in this arm recording, never wall-clock time
    var sourceTimeKnown: Bool
    var sourceTime: Double? // provider monotonic time when available; not UTC
    var hand: AffectedHand
    var route: ReachRoute
    var phase: String
    var frameID: String
    var segmentID: Int
    var position: Position3D? // null/missing when unavailable, never fabricated
    var jointMethod = "wrist-middleFingerKnuckle midpoint"
    var tracking: HandTrackingState
    var trackingFlags: [ReachTrackingFlag]
    var inclusion: String // observed or excluded
    var reason: String
    var boundaryContext: ReachBoundaryContext? = nil
}
struct ReachRawArm: Codable {
    var hand: AffectedHand
    var workflowStatus: String
    var observations: [ReachRawObservation]
    var events: [SessionEvent]
    var report: ReachReport?
}
struct ReachRawRecord: Codable {
    var schemaVersion = 1
    var measurementProtocol: ReachMeasurementProtocol? = nil
    var sessionID: String
    var attemptID: String
    var affectedSide: ReachAffectedSide
    var createdAt: String
    var updatedAt: String
    var isSynthetic: Bool
    var workflowStatus: String
    var frame: ReachFrame?
    var arms: [ReachRawArm]
    var requiredHands: [AffectedHand] {
        measurementProtocol == .affectedThreePlaneV1 ? [affectedSide == .left ? .left : .right] : AffectedHand.allCases
    }
    var requiredArmsCompleted: Bool {
        requiredHands.allSatisfy { hand in
            guard let arm = arms.first(where: { $0.hand == hand }) else { return false }
            return arm.workflowStatus == "completed" && arm.report?.completed == true && arm.report?.routes.map(\.route) == ReachRoute.allCases
        }
    }
}
struct ReachWorkspaceParameters: Codable {
    var cellSize: Float = 0.04
    var maxTimeGap: Double = 0.4
    var maxLinkDistance: Float = 0.04
    var minimumSupport = 3
    var queryTolerance: Float = 0.005
    func validate() throws {
        guard cellSize.isFinite, cellSize > 0, maxTimeGap.isFinite, maxTimeGap > 0,
              maxLinkDistance.isFinite, maxLinkDistance > 0, minimumSupport >= 3,
              queryTolerance.isFinite, queryTolerance > 0, queryTolerance <= cellSize else { throw ReachDataError.invalid("parameters") }
    }
}
struct ReachWorkspacePoint: Codable {
    var observationID: String; var sequence: Int; var segmentID: Int; var route: ReachRoute; var position: Position3D
}
struct ReachWorkspaceLink: Codable {
    var fromID: String; var toID: String; var supportIDs: [String]
}
struct ReachExcludedObservation: Codable { var observationID: String; var reason: String; var position: Position3D? }
struct ReachWorkspaceCell: Codable { var x: Int; var y: Int; var z: Int; var pointIndices: [Int] }
struct ReachDirectionObservation: Codable {
    var direction: String; var status: String; var maxDistance: Float?; var observationIDs: [String]
}
struct ReachWorkspace: Codable {
    var algorithm = "ObservedTrajectoryGraph"
    var algorithmVersion = 1
    var hand: AffectedHand
    var frameID: String
    var status: String // empty / trajectoryOnly / localInterpolation; NOT workflow completion
    var fullVolumeReconstructed = false
    var parameters: ReachWorkspaceParameters
    var points: [ReachWorkspacePoint]
    var links: [ReachWorkspaceLink]
    var cells: [ReachWorkspaceCell]
    var excluded: [ReachExcludedObservation]
    var directions: [ReachDirectionObservation]
    var hasBounds: Bool
    var minimumHeight: Float?
    var maximumHeight: Float?
    var minimumDepth: Float?
    var maximumDepth: Float?
    var caution = "Partial hand-path evidence only. Unknown is not unreachable. Cell size and tolerance are unvalidated engineering settings. Convex hull interiors are not reachable-space evidence. Not a clinical assessment."
    struct Query { var state: String; var distance: Float?; var evidence: [String] }
    func query(_ position: Position3D, frameID: String, tolerance: Float? = nil) throws -> Query {
        guard frameID == self.frameID else { throw ReachDataError.registrationRequired }
        guard position.vector.allFinite else { throw ReachDataError.invalid("query position") }
        let radius = tolerance ?? parameters.queryTolerance
        guard radius.isFinite, radius >= 0, radius <= parameters.cellSize else { throw ReachDataError.invalid("query tolerance") }
        let p = position.vector
        // Cells are an index, never solid reachable cubes. Distances use actual geometry.
        let candidates = cells.filter { cell in
            let lower = SIMD3<Float>(Float(cell.x),Float(cell.y),Float(cell.z))*parameters.cellSize
            let upper = lower + SIMD3<Float>(repeating: parameters.cellSize)
            let delta = simd_max(lower-p, simd_max(p-upper, .zero))
            return simd_length(delta) <= radius
        }.flatMap(\.pointIndices)
        if let i = candidates.min(by: { simd_distance(points[$0].position.vector,p) < simd_distance(points[$1].position.vector,p) }), simd_distance(points[i].position.vector,p) <= radius {
            return Query(state:"observed",distance:simd_distance(points[i].position.vector,p),evidence:[points[i].observationID])
        }
        let byID = Dictionary(uniqueKeysWithValues: points.map { ($0.observationID,$0.position.vector) })
        for link in links {
            guard let a = byID[link.fromID], let b = byID[link.toID] else { continue }
            let ab = b-a, denominator = simd_length_squared(ab)
            guard denominator > 0 else { continue }
            let t = max(0,min(1,simd_dot(p-a,ab)/denominator)), d = simd_distance(p,a+t*ab)
            if d <= radius { return Query(state:"interpolated",distance:d,evidence:link.supportIDs) }
        }
        // Excluded is negative data provenance, NOT proof that the position is impossible.
        if let x = excluded.first(where: { $0.position.map { simd_distance($0.vector,p)<=radius } ?? false }) {
            return Query(state:"excluded",distance:nil,evidence:[x.observationID])
        }
        return Query(state:"unknown",distance:nil,evidence:[])
    }
}
struct ReachWorkspaceArm: Codable {
    var hand: AffectedHand; var workflowStatus: String; var completionReasons: [RouteObservation]; var workspace: ReachWorkspace?
    var assumedRegion: AssumedReachRegion? = nil
    // Directional boundary for reach amplification. Built only from a usable assumedRegion.
    var boundaryModel: ReachBoundaryModel? = nil
}
struct ReachWorkspaceResult: Codable {
    var schemaVersion = 1
    var measurementProtocol: ReachMeasurementProtocol? = nil
    var sessionID: String; var attemptID: String; var affectedSide: ReachAffectedSide
    var createdAt: String; var generatedAt: String; var isSynthetic: Bool; var workflowStatus: String
    var rawRecordRef = "raw.json"
    var frame: ReachFrame?
    var arms: [ReachWorkspaceArm]
    func arm(_ hand: AffectedHand) -> ReachWorkspaceArm? { arms.first { $0.hand == hand } }
    var affectedArm: ReachWorkspaceArm? { arm(affectedSide == .left ? .left : .right) }
}
enum ReachDataError: Error, LocalizedError {
    case unsupportedVersion(Int), invalid(String), registrationRequired
    var errorDescription: String? {
        switch self { case .unsupportedVersion(let v): "지원하지 않는 데이터 버전: \(v)"
        case .invalid(let text): "유효하지 않은 측정 데이터: \(text)"
        case .registrationRequired: "현재 공간에 기준 좌표계를 다시 등록해야 합니다." }
    }
}
enum ReachWorkspaceBuilder {
    static func build(_ raw: ReachRawRecord, parameters: ReachWorkspaceParameters = .init(), assumedParameters: AssumedReachParameters = .init()) throws -> ReachWorkspaceResult {
        try parameters.validate()
        try ReachMeasurementProtocol.validate(version: raw.schemaVersion, identifier: raw.measurementProtocol)
        var result = ReachWorkspaceResult(schemaVersion:raw.schemaVersion,measurementProtocol:raw.measurementProtocol,sessionID:raw.sessionID,attemptID:raw.attemptID,affectedSide:raw.affectedSide,
            createdAt:raw.createdAt,generatedAt:raw.updatedAt,isSynthetic:raw.isSynthetic,workflowStatus:raw.workflowStatus,frame:raw.frame,arms:[])
        for hand in AffectedHand.allCases {
            let arm = raw.arms.first { $0.hand == hand }
            var workspace: ReachWorkspace?
            if let arm, let frame = raw.frame, raw.requiredHands.contains(hand) {
                try frame.validate()
                let ordered = arm.observations.sorted { $0.sequence < $1.sequence }
                var points: [ReachWorkspacePoint] = [], excluded: [ReachExcludedObservation] = []
                var accepted: [ReachRawObservation] = []
                var last: ReachRawObservation?
                for x in ordered {
                    var reason = x.reason
                    var valid = x.inclusion == "observed" && x.frameID == frame.id && x.hand == hand && x.position?.vector.allFinite == true && x.time.isFinite
                    if let previous = last, let p = x.position, let q = previous.position,
                       previous.segmentID == x.segmentID, previous.route == x.route, x.time-previous.time < 0.15,
                       x.time > previous.time, simd_distance(p.vector,q.vector)>0.08 { valid = false; reason = "positionJump" }
                    if valid, let p = x.position {
                        points.append(.init(observationID:x.id,sequence:x.sequence,segmentID:x.segmentID,route:x.route,position:p)); accepted.append(x)
                    } else { excluded.append(.init(observationID:x.id,reason:reason,position:x.position)) }
                    // A rejection breaks continuity; never connect across it.
                    last = valid ? x : nil
                }
                var links: [ReachWorkspaceLink] = []
                if accepted.count >= parameters.minimumSupport {
                    for end in (parameters.minimumSupport-1)..<accepted.count {
                        let window = Array(accepted[(end-parameters.minimumSupport+1)...end])
                        let pairs = zip(window,window.dropFirst())
                        guard pairs.allSatisfy({ a,b in
                            a.segmentID == b.segmentID && a.route == b.route && b.sequence == a.sequence+1 &&
                            b.time > a.time && b.time-a.time <= parameters.maxTimeGap &&
                            simd_distance(a.position!.vector,b.position!.vector) <= parameters.maxLinkDistance
                        }) else { continue }
                        // Three *spatially distinct* observations support interpolation; duplicate polls do not.
                        guard Set(window.map { "\($0.position!.x),\($0.position!.y),\($0.position!.z)" }).count >= parameters.minimumSupport else { continue }
                        for (a,b) in zip(window,window.dropFirst()) where !links.contains(where: { $0.fromID==a.id && $0.toID==b.id }) {
                            links.append(.init(fromID:a.id,toID:b.id,supportIDs:window.map(\.id)))
                        }
                    }
                }
                var buckets: [String:ReachWorkspaceCell] = [:]
                for (index,p) in points.enumerated() {
                    let v = p.position.vector/parameters.cellSize
                    guard abs(v.x)<Float(Int32.max), abs(v.y)<Float(Int32.max), abs(v.z)<Float(Int32.max) else { throw ReachDataError.invalid("position magnitude") }
                    let x=Int(floor(v.x)), y=Int(floor(v.y)), z=Int(floor(v.z)), key="\(x),\(y),\(z)"
                    if buckets[key] == nil { buckets[key] = .init(x:x,y:y,z:z,pointIndices:[]) }
                    buckets[key]!.pointIndices.append(index)
                }
                let axes: [(String,SIMD3<Float>)] = [("right",[1,0,0]),("left",[-1,0,0]),("up",[0,1,0]),("down",[0,-1,0]),("forward",[0,0,-1]),("back",[0,0,1])]
                // Direction bins are +/-30 degrees, observed radius only (not inferred radial fill).
                let directions = axes.map { name,axis -> ReachDirectionObservation in
                    let evidence = points.filter { simd_length($0.position.vector)>0 && simd_dot(simd_normalize($0.position.vector),axis)>=0.8660254 }
                    return .init(direction:name,status:evidence.isEmpty ? "unknown":"observed",maxDistance:evidence.map { simd_length($0.position.vector) }.max(),observationIDs:evidence.map(\.observationID))
                }
                workspace = .init(hand:hand,frameID:frame.id,status:points.isEmpty ? "empty":(links.isEmpty ? "trajectoryOnly":"localInterpolation"),parameters:parameters,
                    points:points,links:links,cells:buckets.values.sorted { ($0.x,$0.y,$0.z)<($1.x,$1.y,$1.z) },excluded:excluded,directions:directions,
                    hasBounds:!points.isEmpty,minimumHeight:points.map(\.position.y).min(),maximumHeight:points.map(\.position.y).max(),minimumDepth:points.map(\.position.z).min(),maximumDepth:points.map(\.position.z).max())
            }
            let assumed = try arm.flatMap { arm in try raw.frame.flatMap { frame in try AssumedReachBuilder.build(arm:arm,frameID:frame.id,parameters:assumedParameters) } }
            // Same boundary proxies and fitted center as assumedRegion; no new evidence selection.
            let boundary = try assumed.flatMap { region -> ReachBoundaryModel? in
                guard region.status == "partialCandidate", let center = region.center else { return nil }
                return try ReachBoundaryModel.build(hand:hand.rawValue,frameID:region.frameID,center:center.vector,
                    centerSource:"assumedRegion.center (geometric sphere-center fit; not an observed shoulder)",
                    samples:region.boundarySamples.map(\.position.vector))
            }
            result.arms.append(.init(hand:hand,workflowStatus:arm?.workflowStatus ?? "notStarted",completionReasons:arm?.report?.routes ?? [],workspace:workspace,assumedRegion:assumed,boundaryModel:boundary))
        }
        return result
    }
}
