import Foundation
import simd
// ReachBoundaryModel lives in Native/SwiftCore (UnityFramework) so the game can load it.
// Mac checks compile that file into the same module instead.
#if canImport(UnityFramework)
import UnityFramework
#endif

// 측정 데이터의 모양과 원본 기록을 결과로 바꾸는 계산 수행
// Pure data API. No SwiftUI, ReachSession or scene dependency.
enum ReachAffectedSide: String, Codable, CaseIterable {
    case left, right

    init(_ hand: AffectedHand) { self = hand == .left ? .left : .right }
    var hand: AffectedHand { self == .left ? .left : .right }
}

// Keep the affectedSide key present even when a bilateral result is undecided.
@propertyWrapper
struct StoredAffectedSide: Codable {
    var wrappedValue: ReachAffectedSide?

    init(wrappedValue: ReachAffectedSide?) { self.wrappedValue = wrappedValue }
    init(from decoder: Decoder) throws { wrappedValue = try Optional<ReachAffectedSide>(from: decoder) }
    func encode(to encoder: Encoder) throws { try wrappedValue.encode(to: encoder) }
}

enum ReachMeasurementProtocol: String, Codable { // 어떤 측정인지, 좌표의 기준이 무엇인지?
    case affectedThreePlaneV1 = "affected-three-plane-v1"
    case unaffectedForwardKinematicsV1 = "unaffected-forward-kinematics-v1"
    case bilateralContinuousV1 = "bilateral-continuous-v1"

    var isMeasuredGameProtocol: Bool { self == .affectedThreePlaneV1 || self == .bilateralContinuousV1 }
    var movementRoutes: [ReachRoute] { self == .bilateralContinuousV1 ? [.continuousSweep] : ReachRoute.allCases }
    static func validate(version: Int, identifier: Self?) throws {
        guard (1...4).contains(version) else { throw ReachDataError.unsupportedVersion(version) }
        guard (version == 1 && identifier == nil) || (version == 2 && identifier == .affectedThreePlaneV1) || (version == 3 && identifier == .unaffectedForwardKinematicsV1) ||
              (version == 4 && identifier == .bilateralContinuousV1) else {
            throw ReachDataError.invalid("schema / measurement protocol")
        }
    }
}
struct ReachFrame: Codable { // 측정 좌표계: Unity 좌표계 변환 방법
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
            -forward.x,-forward.y,-forward.z,0, origin.x,origin.y,origin.z,1] // 4x4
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
struct ReachTrackingFlag: Codable { // 원본 데이터: 손 좌표 한 건의 기록 형식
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
    var palmCorrection: ReachPalmCorrection? = nil
}
extension HandTrackingState {
    var isWristReferencedPalm: Bool {
        positionSource == "wristReferencedPalm" && positionEstimated == true && wristTracked == true &&
            providerRunning == true && handTracked == true && skeletonAvailable == true &&
            (0...1).contains(trackedKnuckleCount ?? -1)
    }
}

extension ReachRawObservation {
    var isObservedPalmPoint: Bool {
        phase == "measuring" && inclusion == "observed" && tracking.positionEstimated != true &&
            time.isFinite && position?.vector.allFinite == true
    }

    var isWristReferencedPathPoint: Bool {
        phase == "measuring" && inclusion == "excluded" && reason == "wristReferencedPalm" &&
            jointMethod == "wristReferencedPalm" && tracking.isWristReferencedPalm &&
            sourceTimeKnown && sourceTime?.isFinite == true && time.isFinite && position?.vector.allFinite == true
    }

    var isPalmPathPoint: Bool { isObservedPalmPoint || isWristReferencedPathPoint }
}

// Shared by the live trail and final three-plane summary. A short break can connect
// its two observed endpoints; no interpolated position becomes a palm sample.
enum ReachPalmPath { // 손 경로 잇기: 관측 점들을 선으로 이을지 끊을지 판단
    static let maximumRecoveryInterval = 0.40
    private static let recoverableLosses: Set<String> = [
        "handUnavailable", "handNotTracked", "skeletonUnavailable",
        "wristNotTracked", "knuckleNotTracked", "staleObservation"
    ]

    static func breaksStroke(_ event: String) -> Bool {
        event != "tracking_gap_stage_retained" && event != "tracking_recovered_without_resume_gate"
    }

    static func forEachPoint(in rows: [ReachRawObservation], hand: AffectedHand, route: ReachRoute,
                             events: [SessionEvent], accepted: (ReachRawObservation) -> Bool = { _ in true },
                             visit: (ReachRawObservation, SIMD3<Float>, Int) -> Void) {
        var boundaries = events.filter { breaksStroke($0.kind) }.map(\.time).sorted().makeIterator()
        var boundary = boundaries.next()
        var tracker = StrokeTracker()
        for row in rows where row.hand == hand && row.route == route {
            while let time = boundary, time < row.time {
                tracker.breakStroke()
                boundary = boundaries.next()
            }
            if let point = tracker.append(row, accepted: row.isPalmPathPoint && accepted(row)) {
                visit(row, point.position, point.stroke)
            }
        }
    }

    struct StrokeTracker {
        private var lastRow: ReachRawObservation?
        private var lastPalm: ReachRawObservation?
        private var lastWasRecovery = false
        private var stroke = 0

        mutating func breakStroke() { lastPalm = nil }

        mutating func append(_ row: ReachRawObservation, accepted: Bool = true) -> (position: SIMD3<Float>, stroke: Int)? {
            if let previous = lastRow, previous.frameID != row.frameID ||
                row.sequence != previous.sequence + 1 || row.time <= previous.time { lastPalm = nil }
            defer { lastRow = row }
            guard row.isPalmPathPoint, accepted, let point = row.position?.vector else {
                if row.phase != "measuring" || row.inclusion != "excluded" || !recoverableLosses.contains(row.reason) {
                    lastPalm = nil
                }
                return nil
            }
            let recovering = lastRow.map { !$0.isPalmPathPoint } ?? false
            var connected = false
            if let previous = lastPalm, let prevPoint = previous.position?.vector,
               (previous.jointMethod == "wrist") == (row.jointMethod == "wrist") {
                let dt = row.time - previous.time
                let distance = simd_distance(point, prevPoint)
                if previous.isWristReferencedPathPoint || row.isWristReferencedPathPoint {
                    connected = dt > 0 && dt <= maximumRecoveryInterval &&
                        distance <= min(0.18, 0.015 + 1.5 * Float(dt))
                } else if dt > 0, dt <= 0.15, previous.segmentID == row.segmentID, !recovering {
                    connected = distance <= 0.25
                } else if dt > 0, dt <= maximumRecoveryInterval,
                          recovering || lastWasRecovery || previous.segmentID == row.segmentID {
                    connected = distance <= min(0.18, 0.015 + 1.5 * Float(dt))
                }
            }
            if !connected { stroke += 1 }
            lastPalm = row
            lastWasRecovery = recovering
            return (point, stroke)
        }
    }
}
struct ReachRawArm: Codable { // 원본 기록: raw.json 구조
    var hand: AffectedHand
    var workflowStatus: String
    var observations: [ReachRawObservation]
    var events: [SessionEvent]
    var report: ReachReport?

    func usesOnly(_ landmark: ReachMeasurementLandmark) -> Bool {
        report?.movementStartLandmark == landmark && observations.allSatisfy { row in
            !row.isObservedPalmPoint || !row.tracking.isDirectGuidancePoint || row.tracking.directGuidanceLandmark == landmark
        }
    }
}
struct ReachRawRecord: Codable { 
    var schemaVersion = 1
    var measurementProtocol: ReachMeasurementProtocol? = nil
    var forwardReach: ReachForwardReachMeasurement? = nil
    var kinematicParameters: ReachKinematicParameters? = nil
    var sessionID: String
    var attemptID: String
    @StoredAffectedSide var affectedSide: ReachAffectedSide?
    var createdAt: String
    var updatedAt: String
    var isSynthetic: Bool
    var workflowStatus: String
    var frame: ReachFrame?
    var arms: [ReachRawArm]
    var requiredHands: [AffectedHand] {
        switch measurementProtocol {
        case .unaffectedForwardKinematicsV1:
            return affectedSide.map { [$0 == .left ? .right : .left] } ?? []
        case .affectedThreePlaneV1:
            return affectedSide.map { [$0.hand] } ?? []
        default:
            return AffectedHand.allCases
        }
    }
    var requiredArmsCompleted: Bool {
        guard !requiredHands.isEmpty else { return false }
        if measurementProtocol == .unaffectedForwardKinematicsV1 {
            return forwardReach != nil && kinematicParameters != nil && requiredHands.allSatisfy { hand in arms.first { $0.hand == hand }?.workflowStatus == "completed" }
        }
        return requiredHands.allSatisfy { hand in
            guard let arm = arms.first(where: { $0.hand == hand }) else { return false }
            return arm.workflowStatus == "completed" && arm.report?.completed == true && arm.report?.routes.map(\.route) == (measurementProtocol?.movementRoutes ?? ReachRoute.allCases)
        }
    }
}
struct ReachWorkspaceParameters: Codable { // 결과 형식: workspace.json 구조와 조회 함수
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
    var boundaryUsesPalmCorrections: Bool? = nil
}
struct ReachRange: Codable, Equatable {
    enum Source: String, Codable { case observedTrajectory, kinematicEstimate }
    let hand: AffectedHand
    let frameID: String
    let units: String
    let source: Source
    let positions: [Position3D]
}

struct ReachSweepComparison: Codable {
    struct DirectionalReach: Codable {
        let upwardsMeters: Float
        let outwardsMeters: Float

        init(upwardsMeters: Float, outwardsMeters: Float) {
            self.upwardsMeters = upwardsMeters
            self.outwardsMeters = outwardsMeters
        }

        var isValid: Bool {
            upwardsMeters.isFinite && upwardsMeters >= 0 && outwardsMeters.isFinite && outwardsMeters >= 0
        }

        init?(arm: ReachRawArm, workspace: ReachWorkspace?, landmark: ReachMeasurementLandmark, normalizedToPalm: Bool = false) {
            guard let report = arm.report, report.completed, report.guidePolicy == ReachContinuousSweep.guidePolicy,
                  normalizedToPalm || report.movementStartLandmark == landmark,
                  report.routes.count == 1, report.routes.first?.endReason == .automaticRoundTrip,
                  let workspace, workspace.hand == arm.hand else { return nil }
            // A dropout near a directional peak can resemble a smaller reach.
            // Require good direct coverage and reject discontinuities long
            // enough to break the workspace's own temporal link limit.
            let tracked = report.validTrackingSeconds, total = tracked + report.missingTrackingSeconds
            guard total.isFinite, total > 0, tracked / total >= 0.80,
                  let trackingGaps = report.trackingGaps,
                  trackingGaps.allSatisfy({ $0.duration <= workspace.parameters.maxTimeGap }) else { return nil }

            let directRows = arm.observations.filter {
                $0.isObservedPalmPoint && $0.tracking.isDirectGuidancePoint &&
                $0.frameID == workspace.frameID && $0.route == .continuousSweep
            }
            // A landmark change near an extremum can bias the peak in either direction.
            // Keep recording the mixed trajectory, but withhold the game comparison.
            guard let start = directRows.first?.boundaryContext?.startPosition.vector,
                  normalizedToPalm || directRows.allSatisfy({ $0.tracking.directGuidanceLandmark == landmark }) else { return nil }
            let directIDs = Set(directRows.map(\.id))
            let directPoints = Dictionary(uniqueKeysWithValues: workspace.points
                .filter { directIDs.contains($0.observationID) }.map { ($0.observationID, $0.position.vector) })

            // Only sustained maxima supported by the graph can nominate a
            // hand. The median of each linked window rejects a one-frame peak.
            var upwards: Float?, outwards: Float?
            for link in workspace.links {
                let points = link.supportIDs.compactMap { directPoints[$0] }
                guard points.count == link.supportIDs.count, points.count >= workspace.parameters.minimumSupport else { continue }
                let high = points.map { $0.y - start.y }.sorted()[points.count / 2]
                let wide = points.map { ($0.x - start.x) * arm.hand.sign }.sorted()[points.count / 2]
                upwards = max(upwards ?? 0, high)
                outwards = max(outwards ?? 0, wide)
            }
            guard let upwards, let outwards else { return nil }
            self.init(upwardsMeters: upwards, outwardsMeters: outwards)
            guard isValid else { return nil }
        }
    }

    let guideRevision: String
    let left: DirectionalReach
    let right: DirectionalReach
    var landmark: ReachMeasurementLandmark? = nil

    var isValid: Bool {
        !guideRevision.isEmpty && left.isValid && right.isValid
    }

    var canCompareForAmplification: Bool {
        isValid && landmark != nil && guideRevision == ReachContinuousSweep.calibrationRevision
    }

    static let upwardsCutoffMeters: Float = 0.07
    static let outwardsCutoffMeters: Float = 0.05
    /// Differences smaller than this (m) are a tie, not a shorter arm. Float rounding alone moves a
    /// difference by about 1e-7 m, so without it two equal arms were split by rounding noise (#280).
    /// Unvalidated engineering value, far below any reach difference tracking can resolve.
    static let tieMeters: Float = 0.001

    /// Affected side chosen automatically from the two sweeps (#280).
    /// 1. A clear deficit (upward ≥ 7 cm or outward ≥ 5 cm), with no clear deficit on the other
    ///    arm, picks that shorter arm.
    /// 2. Otherwise (smaller differences, or the two directions point at different arms) the arm
    ///    with the smaller combined reach is picked. Each direction's difference is scaled by its
    ///    cutoff, so 7 cm upward weighs as much as 5 cm outward. A combined difference worth less than
    ///    `tieMeters` of outward reach is a tie and picks no arm (the boundary models decide then).
    var assumedAffectedHand: AffectedHand? {
        guard canCompareForAmplification else { return nil }
        let upwards = Self.shorterHand(left: left.upwardsMeters, right: right.upwardsMeters, minimumMeters: Self.upwardsCutoffMeters)
        let outwards = Self.shorterHand(left: left.outwardsMeters, right: right.outwardsMeters, minimumMeters: Self.outwardsCutoffMeters)
        if upwards == nil || outwards == nil || upwards == outwards, let clear = upwards ?? outwards { return clear }
        let leftDeficit = (Double(right.upwardsMeters) - Double(left.upwardsMeters)) / Double(Self.upwardsCutoffMeters) +
            (Double(right.outwardsMeters) - Double(left.outwardsMeters)) / Double(Self.outwardsCutoffMeters)
        guard abs(leftDeficit) * Double(Self.outwardsCutoffMeters) >= Double(Self.tieMeters) else { return nil }
        return leftDeficit > 0 ? .left : .right
    }

    private static func shorterHand(left: Float, right: Float, minimumMeters: Float) -> AffectedHand? {
        // Keep the cutoff inclusive when metre values round to neighboring Floats.
        if left < right && right >= (left + minimumMeters).nextDown { return .left }
        if right < left && left >= (right + minimumMeters).nextDown { return .right }
        return nil
    }

    /// Break a tie between comparable sweeps using the smaller directional boundary.
    /// Only directions observed on BOTH arms count, with the left arm mirrored across the body
    /// midline, so a direction one arm never visited cannot decide. Needs as many shared directions
    /// as a usable model needs observed ones; otherwise no arm. The same models always give the same
    /// answer, and a mean difference under `tieMeters` per direction is a tie (no arm).
    static func shorterBoundaryHand(left: ReachBoundaryModel, right: ReachBoundaryModel) -> AffectedHand? {
        guard left.isUsable, right.isUsable, left.hand == "left", right.hand == "right", left.frameID == right.frameID,
              left.parameters.binDegrees == right.parameters.binDegrees else { return nil }
        let halfTurn = Int((180 / left.parameters.binDegrees).rounded())
        func observed(_ model: ReachBoundaryModel, mirrored: Bool) -> [[Int]: Float] {
            var radii: [[Int]: Float] = [:]
            for bin in model.bins where bin.status == "observed" {
                var azimuth = mirrored ? -bin.azimuthIndex : bin.azimuthIndex
                if azimuth >= halfTurn { azimuth -= 2 * halfTurn }
                radii[[azimuth, bin.elevationIndex]] = bin.radius
            }
            return radii
        }
        let leftRadii = observed(left, mirrored: true), rightRadii = observed(right, mirrored: false)
        // Dictionary order changes with every app launch, and Float sums depend on their order, so
        // the same record could pick left, right or no arm when the totals were equal (#280).
        // Sum in a fixed (azimuth, elevation) order instead.
        let shared = leftRadii.keys.filter { rightRadii[$0] != nil }.sorted { $0.lexicographicallyPrecedes($1) }
        guard shared.count >= max(left.parameters.minimumObservedBins, right.parameters.minimumObservedBins) else { return nil }
        let leftDeficit = shared.reduce(0.0) { $0 + Double(rightRadii[$1]!) - Double(leftRadii[$1]!) }
        // A mean difference under `tieMeters` per shared direction is a tie: no arm.
        guard abs(leftDeficit) / Double(shared.count) >= Double(ReachSweepComparison.tieMeters) else { return nil }
        return leftDeficit > 0 ? .left : .right
    }
}

struct ReachWorkspaceResult: Codable {
    var reachRange: ReachRange? = nil
    var sweepComparison: ReachSweepComparison? = nil

    /// Project the protocol-specific evidence into a common measurement-local range.
    var derivedReachRange: ReachRange? {
        guard let frame else { return nil }
        switch measurementProtocol {
        case .affectedThreePlaneV1:
            guard let workspace = affectedArm?.workspace else { return nil }
            return ReachRange(hand: workspace.hand, frameID: workspace.frameID, units: frame.units,
                              source: .observedTrajectory, positions: workspace.points.map(\.position))
        case .unaffectedForwardKinematicsV1:
            guard let model = modeledReach else { return nil }
            return ReachRange(hand: model.hand, frameID: model.frameID, units: frame.units,
                              source: .kinematicEstimate, positions: model.points.map(\.position))
        case .bilateralContinuousV1, nil:
            return nil
        }
    }

    var schemaVersion = 1
    var measurementProtocol: ReachMeasurementProtocol? = nil
    var modeledReach: ReachKinematicEstimate? = nil
    var sessionID: String; var attemptID: String
    @StoredAffectedSide var affectedSide: ReachAffectedSide?
    var createdAt: String; var generatedAt: String; var isSynthetic: Bool; var workflowStatus: String
    var rawRecordRef = "raw.json"
    var frame: ReachFrame?
    var arms: [ReachWorkspaceArm]
    func arm(_ hand: AffectedHand) -> ReachWorkspaceArm? { arms.first { $0.hand == hand } }
    var measuredHand: AffectedHand? {
        guard let affectedSide else { return nil }
        if measurementProtocol == .unaffectedForwardKinematicsV1 { return affectedSide == .left ? .right : .left }
        return affectedSide.hand
    }
    var affectedArm: ReachWorkspaceArm? { affectedSide.flatMap { arm($0.hand) } }
    var gameArm: ReachWorkspaceArm? { gameSelection()?.arm }

    /// Bilateral measurements choose the affected side automatically: the directional sweep
    /// comparison first, then the boundary models only for a comparable tie (#280).
    /// Completed, non-synthetic results with both arms completed only.
    var automaticAffectedHand: AffectedHand? {
        guard measurementProtocol == .bilateralContinuousV1, workflowStatus == "completed", !isSynthetic,
              AffectedHand.allCases.allSatisfy({ arm($0)?.workflowStatus == "completed" }),
              let comparison = sweepComparison, comparison.canCompareForAmplification else { return nil }
        if let hand = comparison.assumedAffectedHand { return hand }
        guard let left = arm(.left)?.boundaryModel, let right = arm(.right)?.boundaryModel else { return nil }
        return ReachSweepComparison.shorterBoundaryHand(left: left, right: right)
    }

    func gameSelection() -> (arm: ReachWorkspaceArm, amplification: ReachBoundaryModel?)? {
        guard measurementProtocol == .bilateralContinuousV1 else {
            return affectedArm.map { ($0, $0.boundaryModel) }
        }
        // Course placement and amplification are separate decisions. An
        // ambiguous comparison can still use a measured arm to place holds.
        if workflowStatus == "completed", !isSynthetic, let frame,
           let hand = affectedSide?.hand, hand == automaticAffectedHand, let candidate = arm(hand),
           candidate.workflowStatus == "completed", candidate.workspace?.frameID == frame.id,
           let boundary = candidate.boundaryModel, boundary.isUsable,
           boundary.hand == hand.rawValue, boundary.frameID == frame.id {
            return (candidate, boundary)
        }
        return (AffectedHand.allCases.compactMap(arm).first { $0.boundaryModel?.isUsable == true } ?? arm(.left))
            .map { ($0, nil) }
    }

}
enum ReachDataError: Error, LocalizedError {
    case unsupportedVersion(Int), invalid(String), registrationRequired
    var errorDescription: String? {
        switch self { case .unsupportedVersion(let v): DynoLanguage.formatted("지원하지 않는 데이터 버전: %1$@", "\(v)")
        case .invalid(let text): DynoLanguage.formatted("유효하지 않은 측정 데이터: %1$@", "\(text)")
        case .registrationRequired: DynoLanguage.localized("현재 공간에 기준 좌표계를 다시 등록해야 합니다.") }
    }
}
enum ReachWorkspaceBuilder { // 원본에서 결과를 만드는 부분
    // Temporary coordinates for the bilateral comparison. Every participating wrist
    // sample (including the held start) needs its own contemporaneous correction.
    private static func palmComparisonArm(_ original: ReachRawArm) -> ReachRawArm? {
        guard let start = original.report?.movementStartLandmark else { return nil }
        var startOffset = SIMD3<Float>.zero
        if start == .wrist {
            guard let correction = original.report?.startPalmCorrection, correction.isValid else { return nil }
            startOffset = correction.offset.vector
        }
        var arm = original
        for i in arm.observations.indices where arm.observations[i].isObservedPalmPoint {
            let row = arm.observations[i]
            guard let landmark = row.tracking.directGuidanceLandmark, let position = row.position,
                  var context = row.boundaryContext else { return nil }
            if landmark == .wrist {
                guard let correction = row.palmCorrection, correction.isValid else { return nil }
                arm.observations[i].position = Position3D(position.vector + correction.offset.vector)
            }
            context.startPosition = Position3D(context.startPosition.vector + startOffset)
            arm.observations[i].boundaryContext = context
        }
        return arm
    }

    static func build(_ raw: ReachRawRecord, parameters: ReachWorkspaceParameters = .init(), assumedParameters: AssumedReachParameters = .init()) throws -> ReachWorkspaceResult {
        try parameters.validate()
        try ReachMeasurementProtocol.validate(version: raw.schemaVersion, identifier: raw.measurementProtocol)
        let storedSide = raw.measurementProtocol == .bilateralContinuousV1 ? nil : raw.affectedSide
        var result = ReachWorkspaceResult(schemaVersion:raw.schemaVersion,measurementProtocol:raw.measurementProtocol,sessionID:raw.sessionID,attemptID:raw.attemptID,affectedSide:storedSide,
            createdAt:raw.createdAt,generatedAt:raw.updatedAt,isSynthetic:raw.isSynthetic,workflowStatus:raw.workflowStatus,frame:raw.frame,arms:[])
        if raw.measurementProtocol == .unaffectedForwardKinematicsV1 {
            if let measurement = raw.forwardReach, let parameters = raw.kinematicParameters {
                result.modeledReach = try ReachKinematicBuilder.build(measurement,parameters:parameters)
            }
            result.arms = raw.arms.map { .init(hand:$0.hand,workflowStatus:$0.workflowStatus,completionReasons:[],workspace:nil) }
            result.reachRange = result.derivedReachRange
            return result
        }
        func buildArm(_ arm: ReachRawArm?, hand: AffectedHand) throws -> ReachWorkspaceArm {
            var workspace: ReachWorkspace?
            if let arm, let frame = raw.frame, raw.requiredHands.contains(hand) {
                try frame.validate()
                let ordered = arm.observations.sorted { $0.sequence < $1.sequence }
                var points: [ReachWorkspacePoint] = [], excluded: [ReachExcludedObservation] = []
                var accepted: [ReachRawObservation] = []
                var last: ReachRawObservation?
                for x in ordered {
                    var reason = x.reason
                    var valid = x.inclusion == "observed" && x.tracking.positionEstimated != true && x.frameID == frame.id && x.hand == hand && x.position?.vector.allFinite == true && x.time.isFinite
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
                let continuous = raw.measurementProtocol == .bilateralContinuousV1
                var boundary = try ReachBoundaryModel.build(hand:hand.rawValue,frameID:region.frameID,center:center.vector,
                    centerSource:continuous ? region.centerMethod : "assumedRegion.center (geometric sphere-center fit; not an observed shoulder)",
                    samples:region.boundarySamples.map(\.position.vector))
                if continuous {
                    boundary.caution = "Directional boundary from one observed sweep per hand. Inferred bins use the smaller neighboring radius. Unknown directions return no radius; thresholds are engineering settings, not a clinical measurement."
                }
                return boundary
            }
            return .init(hand:hand,workflowStatus:arm?.workflowStatus ?? "notStarted",completionReasons:arm?.report?.routes ?? [],workspace:workspace,assumedRegion:assumed,boundaryModel:boundary)
        }
        for hand in AffectedHand.allCases {
            result.arms.append(try buildArm(raw.arms.first { $0.hand == hand }, hand: hand))
        }
        typealias ArmComparison = (reach: ReachSweepComparison.DirectionalReach, palmGeometry: ReachWorkspaceArm?)
        func compare(_ arm: ReachRawArm, using landmark: ReachMeasurementLandmark) throws -> ArmComparison? {
            if arm.usesOnly(landmark) {
                let workspace = result.arm(arm.hand)?.workspace
                return ReachSweepComparison.DirectionalReach(arm: arm, workspace: workspace, landmark: landmark).map { ($0, nil) }
            }
            guard landmark == .trackedPalmCenter, let normalized = palmComparisonArm(arm) else { return nil }
            let geometry = try buildArm(normalized, hand: arm.hand)
            return ReachSweepComparison.DirectionalReach(arm: normalized, workspace: geometry.workspace,
                landmark: landmark, normalizedToPalm: true).map { ($0, geometry) }
        }

        if raw.measurementProtocol == .bilateralContinuousV1, raw.workflowStatus == "completed",
           raw.requiredArmsCompleted, !raw.isSynthetic,
           let left = raw.arms.first(where: { $0.hand == .left }), let right = raw.arms.first(where: { $0.hand == .right }) {
            let landmark: ReachMeasurementLandmark = left.usesOnly(.wrist) && right.usesOnly(.wrist) ? .wrist : .trackedPalmCenter
            if let lhs = try compare(left, using: landmark), let rhs = try compare(right, using: landmark) {
                result.sweepComparison = ReachSweepComparison(guideRevision: ReachContinuousSweep.calibrationRevision,
                    left: lhs.reach, right: rhs.reach, landmark: landmark)
                // Preserve the observed workspace and raw trail. Use the same palm coordinates
                // for the directional tie-break and the boundary installed by the game.
                for i in result.arms.indices {
                    let comparison = result.arms[i].hand == .left ? lhs : rhs
                    guard let palm = comparison.palmGeometry else { continue }
                    result.arms[i].assumedRegion = palm.assumedRegion
                    result.arms[i].boundaryModel = palm.boundaryModel
                    result.arms[i].boundaryUsesPalmCorrections = true
                }
                result.affectedSide = result.automaticAffectedHand.map(ReachAffectedSide.init)
            }
        }
        result.reachRange = result.derivedReachRange
        return result
    }
}

// Research-derived kinematic prior, NOT a measured workspace or the full DAS3 simulator.
// DAS3 d6f2ff0d49ada37bd6c3c1edbacc101ea8d9af92, model/das3.osim:
// GH_y / GH_z / GH_yy rotations Y-Z-Y; EL_x axis and ranges; hu/ur/rc offsets.
// See Docs/UNAFFECTED-REACH-MODEL.md for sources, frame mapping and non-identifiability.
struct ReachKinematicParameters: Codable { // 건측 추정: 팔 관절 모델로 건측 도달 범위를 계산
    var sourceRevision = "DAS3/d6f2ff0d49ada37bd6c3c1edbacc101ea8d9af92"
    var lower: [Float] = [-2.9671, -0.5236, -3.0892, 0.08726646]
    var upper: [Float] = [3.0543, 1.4661, 3.1241, 2.44346095]
    var intervals = [12, 8, 8, 8]
    // Engineering calibration posture, not an observation of the subject's joints.
    // Elbow is the source model's 5-degree reference, not assumed fully extended.
    var calibrationAngles: [Float] = [0, 1.4661, 0, 0.08726646]
    var shoulderMethod = "forward-pose projection to initial-head coronal plane; unvalidated prior"
    var clipping = "elbow and hand anterior to estimated shoulder coronal plane; incomplete torso exclusion"
    static var referenceUpper: Float { simd_length(SIMD3<Float>(0.0058,-0.2907,0.0049)) }
    static var referenceDistal: Float {
        // Elbow -> ulna/radius joint -> capitate/wrist proxy at source PS_y reference.
        // This is NOT a measured forearm/palm-midpoint length; scale absorbs the proxy mismatch.
        simd_length(SIMD3<Float>(0.0171,-0.0133,-0.0163) + simd_quatf(angle:0.08726646,axis:[0,1,0]).act([0.0169,-0.2251,-0.0712]))
    }
    func validate() throws {
        let reference = Self()
        guard sourceRevision == reference.sourceRevision, shoulderMethod == reference.shoulderMethod, clipping == reference.clipping,
              lower.count == 4, upper.count == 4, intervals.count == 4, calibrationAngles.count == 4 else { throw ReachDataError.invalid("kinematic parameters") }
        for i in 0..<4 {
            guard lower[i].isFinite, upper[i].isFinite, calibrationAngles[i].isFinite,
                  lower[i] >= reference.lower[i], upper[i] <= reference.upper[i], lower[i] < upper[i],
                  calibrationAngles[i] >= lower[i], calibrationAngles[i] <= upper[i], (1...24).contains(intervals[i]) else {
                throw ReachDataError.invalid("joint limits / calibration posture")
            }
        }
        guard intervals.reduce(1, { $0 * ($1+1) }) <= 100_000 else { throw ReachDataError.invalid("sampling budget") }
    }
}
struct ReachKinematicPoint: Codable {
    var position: Position3D
    var jointAngles: [Float] // radians: GH_y, GH_z, GH_yy, EL_x; source local Y-Z-Y / oblique elbow axis
}
struct ReachKinematicEstimate: Codable {
    var modelID = "UnilateralForwardCalibratedFK"
    var modelVersion = 1
    var evidence = "modelBasedEstimateFromSingleRecognitionPose"
    var clinicallyValidated = false
    var fullDirectionalCoverage = false
    var measurementID: String
    var hand: AffectedHand
    var frameID: String
    var calibrationPosition: Position3D
    var shoulderCenter: Position3D
    var upperArmLength: Float
    var forearmHandProxyLength: Float
    var calibrationScale: Float
    var parameters: ReachKinematicParameters
    var assumptions: [String]
    var points: [ReachKinematicPoint] // sampled poses only; no hull, voxel interiors or observed labels
    func validate() throws {
        try parameters.validate()
        guard modelID == "UnilateralForwardCalibratedFK", modelVersion == 1,
              evidence == "modelBasedEstimateFromSingleRecognitionPose", !clinicallyValidated, !fullDirectionalCoverage,
              UUID(uuidString:measurementID) != nil, !frameID.isEmpty, calibrationPosition.vector.allFinite, calibrationPosition.z < 0, shoulderCenter.vector.allFinite,
              simd_distance(shoulderCenter.vector,[calibrationPosition.x,calibrationPosition.y,0]) < 0.00001,
              upperArmLength.isFinite, upperArmLength > 0, forearmHandProxyLength.isFinite, forearmHandProxyLength > 0,
              calibrationScale.isFinite, calibrationScale > 0, !assumptions.isEmpty, !points.isEmpty, points.count <= 100_001,
              abs(upperArmLength - ReachKinematicParameters.referenceUpper*calibrationScale) < 0.00001,
              abs(forearmHandProxyLength - ReachKinematicParameters.referenceDistal*calibrationScale) < 0.00001 else { throw ReachDataError.invalid("kinematic estimate") }
        let reference = ReachKinematicBuilder.sourcePose(parameters.calibrationAngles,upper:ReachKinematicParameters.referenceUpper,distal:ReachKinematicParameters.referenceDistal)
        guard abs(calibrationScale - (-calibrationPosition.z / simd_length(reference.hand))) < 0.00001,
              points[0].jointAngles == parameters.calibrationAngles,
              simd_distance(points[0].position.vector,calibrationPosition.vector) < 0.00001 else { throw ReachDataError.invalid("model calibration") }
        for p in points {
            guard p.jointAngles.count == 4, p.position.vector.allFinite,
                  (0..<4).allSatisfy({ p.jointAngles[$0].isFinite && p.jointAngles[$0] >= parameters.lower[$0] && p.jointAngles[$0] <= parameters.upper[$0] }) else {
                throw ReachDataError.invalid("sampled joint pose")
            }
            let pose = ReachKinematicBuilder.pose(p.jointAngles, scale:calibrationScale, hand:hand, shoulder:shoulderCenter.vector, parameters:parameters)
            guard pose.elbow.z <= shoulderCenter.z+0.000001, pose.hand.z <= shoulderCenter.z+0.000001,
                  simd_distance(pose.hand,p.position.vector) < 0.00001 else { throw ReachDataError.invalid("forward kinematics / torso clipping") }
        }
    }
}
enum ReachKinematicBuilder {
    // Source +X anterior, +Y superior, +Z right -> project +x right,+y up,-z forward.
    // Left arm is a reflection of the right-arm prior; angle bounds stay in source convention.
    static func sourcePose(_ q: [Float], upper: Float, distal: Float) -> (elbow:SIMD3<Float>, hand:SIMD3<Float>) {
        let shoulder = simd_quatf(angle:q[0],axis:[0,1,0]) * simd_quatf(angle:q[1],axis:[0,0,1]) * simd_quatf(angle:q[2],axis:[0,1,0])
        let elbowRotation = simd_quatf(angle:q[3],axis:simd_normalize([0.99976612,0.008446,-0.019909]))
        let u = SIMD3<Float>(0,-upper,0), f = SIMD3<Float>(0,-distal,0)
        return (shoulder.act(u), shoulder.act(u + elbowRotation.act(f)))
    }
    static func pose(_ q: [Float], scale: Float, hand: AffectedHand, shoulder: SIMD3<Float>, parameters: ReachKinematicParameters) -> (elbow:SIMD3<Float>, hand:SIMD3<Float>) {
        let reference = sourcePose(parameters.calibrationAngles,upper:ReachKinematicParameters.referenceUpper,distal:ReachKinematicParameters.referenceDistal)
        // Single-vector fit leaves anatomical orientation unobserved. Minimal rotation is an explicit prior.
        let alignment = simd_quatf(from:simd_normalize(reference.hand),to:SIMD3<Float>(1,0,0))
        let sample = sourcePose(q,upper:ReachKinematicParameters.referenceUpper*scale,distal:ReachKinematicParameters.referenceDistal*scale)
        func map(_ p: SIMD3<Float>) -> SIMD3<Float> {
            let v = alignment.act(p)
            return shoulder + SIMD3<Float>(hand.sign*v.z,v.y,-v.x)
        }
        return (map(sample.elbow),map(sample.hand))
    }
    static func build(_ measured: ReachForwardReachMeasurement, parameters: ReachKinematicParameters = .init()) throws -> ReachKinematicEstimate {
        try measured.validate(); try parameters.validate()
        let p = measured.position.vector
        // Hand x/y approximate shoulder x/y ONLY under the instructed forward pose.
        // Shoulder depth is fixed to the initial-head coronal plane, not measured by hand tracking.
        let shoulder = SIMD3<Float>(p.x,p.y,0)
        let reference = sourcePose(parameters.calibrationAngles,upper:ReachKinematicParameters.referenceUpper,distal:ReachKinematicParameters.referenceDistal)
        let scale = simd_distance(p,shoulder) / simd_length(reference.hand)
        guard scale.isFinite, scale > 0 else { throw ReachDataError.invalid("forward-reach calibration") }
        var points: [ReachKinematicPoint] = []
        func append(_ q: [Float]) {
            let value = pose(q,scale:scale,hand:measured.hand,shoulder:shoulder,parameters:parameters)
            guard value.elbow.z <= shoulder.z+0.000001, value.hand.z <= shoulder.z+0.000001 else { return }
            points.append(.init(position:Position3D(value.hand),jointAngles:q))
        }
        append(parameters.calibrationAngles)
        var q = [Float](repeating:0,count:4)
        func sample(_ joint: Int) {
            if joint == 4 { append(q); return }
            for i in 0...parameters.intervals[joint] {
                q[joint] = i == parameters.intervals[joint] ? parameters.upper[joint] : parameters.lower[joint] + (parameters.upper[joint]-parameters.lower[joint])*Float(i)/Float(parameters.intervals[joint])
                sample(joint+1)
            }
        }
        sample(0)
        let result = ReachKinematicEstimate(measurementID:measured.id,hand:measured.hand,frameID:measured.frame.id,calibrationPosition:measured.position,
            shoulderCenter:Position3D(shoulder),upperArmLength:ReachKinematicParameters.referenceUpper*scale,
            forearmHandProxyLength:ReachKinematicParameters.referenceDistal*scale,calibrationScale:scale,parameters:parameters,
            assumptions:[measured.interpretation,parameters.shoulderMethod,"DAS3 reference segment ratio; distal link uses a wrist/capitate proxy, not measured forearm/palm anatomy.",
                "Frozen shoulder girdle and wrist/pronation; calibration joint angles are an assumed reference pose, not detected patient angles.",
                "Single-vector minimal rotation aligns the assumed posture; one hand point does not identify anatomy or joint limits.",parameters.clipping,
                "Independent joint intervals omit coupled anatomical restrictions. Discrete anterior samples are incomplete; no clinical accuracy or exhaustive reachability claim."],points:points)
        try result.validate(); return result
    }
}
