// Adapted for the user-approved measurement/results-only scope, 2026-10-29.
import Foundation
import simd

@main
struct GeometryChecks {
    static func main() throws {
        var checks = 0
        func check(_ condition: @autoclosure () -> Bool, _ message: String) {
            precondition(condition(), message); checks += 1
        }
        let bounds = SweepLevels(low: -0.25, high: 0.55, left: -0.2, right: 0.4, depth: 0.45, hasObservedRange: true)
        check(ReachRoute.allCases == [.horizontalSweep, .frontalArc, .sagittalArc], "Horizontal precedes frontal and sagittal tasks")
        for route in ReachRoute.allCases {
            for i in 0...100 {
                let t = Float(i)/100
                let p = route.illustrationPoint(t, hand: .right)
                let l = route.illustrationPoint(t, hand: .left)
                check(p.x.isFinite && p.y.isFinite && p.z.isFinite, "Teaching shapes are finite")
                check(abs(p.x+l.x) < 0.00001 && abs(p.y-l.y) < 0.00001 && abs(p.z-l.z) < 0.00001, "Teaching shapes mirror the selected hand")
                check(route.offset(progress: t, hand: .right, sweeps: bounds) == .zero, "A teaching illustration never sets a physical target")
            }
        }
        check(ReachRoute.horizontalSweep.illustrationPoint(0, hand: .right).x > 0.99 && ReachRoute.horizontalSweep.illustrationPoint(1, hand: .right).x < -0.99, "Horizontal movement goes from arm side across the front")
        check(ReachRoute.horizontalSweep.illustrationPoint(0.5, hand: .right).z < -0.99, "Horizontal middle passes in front")
        check(ReachRoute.frontalArc.illustrationPoint(0.5, hand: .right).y > 0.99, "Frontal example passes above before crossing to opposite side")
        check(ReachRoute.sagittalArc.illustrationPoint(0, hand: .right).y < -0.99 && ReachRoute.sagittalArc.illustrationPoint(1, hand: .right).y > 0.99, "Step 4 sagittal example rises from low; roundTripPoint returns along the same path")
        check(ReachRoute.sagittalArc.illustrationPoint(0.5, hand: .right).z < -0.99, "Sagittal middle extends forward")
        let legacyRoute = try JSONDecoder().decode(ReachRoute.self, from: Data("\"verticalFront\"".utf8))
        check(legacyRoute == .verticalFront, "Prior route identifiers remain decodable")
        func observations(_ p: SIMD3<Float>, route: ReachRoute = .reachForward, count: Int = 3, start: Double = 0) -> [ReachSample] {
            (0..<count).map { i in ReachSample(time: start+Double(i)*0.1, route: route, position: Position3D(p), target: Position3D(p), targetDistance: 0) }
        }
        let zero = SweepLevels.exploration(in: observations(.zero))
        check(!zero.hasObservedRange && zero.high == 0 && zero.left == 0 && zero.right == 0, "Stationary observations do not manufacture adult reach limits")
        let personal = SweepLevels.exploration(in: observations([0,0,-0.45]) + observations([0,0.55,0], route: .reachUp) + observations([0.4,0,0], route: .reachOutward) + observations([-0.2,0,0], route: .reachInward) + observations([0,-0.25,0], route: .reachDown))
        check(personal.depth == 0.45 && personal.high == 0.55 && personal.low == -0.25 && personal.left == -0.2 && personal.right == 0.4, "Five directions set individual asymmetric guide bounds")
        let spike = observations([0,0,-0.1], count: 20) + observations([0,0,-0.9], count: 1, start: 2.1)
        check(abs(SweepLevels.exploration(in: spike).depth-0.1) < 0.0001, "A lone extreme cannot stretch the guide")
        check(abs(ReachGeometry.supportedDistance(in: spike)-0.1) < 0.0001, "Live reach distance also rejects a lone extreme")
        let briefReach = observations(.zero, count: 100) + observations([0,0,-0.5], start: 10)
        check(abs(ReachGeometry.supportedDistance(in: briefReach)-0.5) < 0.0001, "A supported brief reach is not buried by a long stationary interval")
        let continuous = (0..<20).map { i in ReachSample(time: Double(i)*0.1, route: .reachForward, position: Position3D([0,0,-Float(i)*0.02]), target: Position3D(.zero), targetDistance: 0) }
        check(SweepLevels.exploration(in: continuous).depth > 0.33, "Continuous reaching establishes a boundary without a hold success condition")
        var conflicted = observations([0,0.9,-0.8]); for i in conflicted.indices { conflicted[i].environmentConflict = true }
        check(!SweepLevels.exploration(in: conflicted).hasObservedRange, "Conflicted observations do not set personal guide bounds")
        let gap = observations([0,0,-0.8], count: 1) + observations([0,0,-0.8], count: 2, start: 5)
        check(!SweepLevels.exploration(in: gap).hasObservedRange, "Separated tracking points are not a consecutive reach window")
        check(ReachGeometry.isFresh(now: 10, timestamp: 9.9, maximumAge: 0.25), "Fresh data accepted")
        check(!ReachGeometry.isFresh(now: 10, timestamp: 9, maximumAge: 0.25), "Stale data rejected")
        check(!ReachGeometry.isFresh(now: 10, timestamp: 11, maximumAge: 0.25), "Future timestamp rejected")
        let fullFrame = ReachGeometry.displayBlend(deltaTime: 1.0/30), halfFrame = ReachGeometry.displayBlend(deltaTime: 1.0/60)
        check(abs((1-fullFrame)-(1-halfFrame)*(1-halfFrame)) < 0.00001, "Display interpolation is frame-rate independent")
        let table = DetectedSurface(kind: "table", worldFromSurface: matrix_identity_float4x4, width: 1, depth: 1)
        check(table.intersects(from: [0,0.4,0], to: [0,-0.4,0], margin: 0.08), "Segments crossing a table are blocked even with endpoints clear")
        check(!table.intersects(from: [1,0.4,0], to: [1,-0.4,0], margin: 0.08), "Finite surface extent does not block unrelated paths")
        check(table.intersects(from: [0,0.04,0], to: [0,0.04,0], margin: 0.08), "Hand clearance margin is considered")
        check(EnvironmentGeometry.handConflicts(from: [0,0.2,0], to: [0,-0.2,0], surfaces: [table], margin: 0.08) == ["table"], "Actual hand segment crossings are checked, not only endpoints")
        var wallTransform = matrix_identity_float4x4
        wallTransform.columns.1 = [0,0,1,0]; wallTransform.columns.2 = [0,-1,0,0]
        let wall = DetectedSurface(kind: "wall", worldFromSurface: wallTransform, width: 1, depth: 1)
        check(wall.intersects(from: [0,0,-0.4], to: [0,0,0.4], margin: 0.08), "Rotated wall geometry uses its local surface axes")
        var offsetTable = matrix_identity_float4x4
        let obstaclePoint = ReachRoute.verticalOutward.offset(progress: 0.56, hand: .right, sweeps: bounds) + SIMD3<Float>(0,1,0)
        offsetTable.columns.3 = SIMD4<Float>(obstaclePoint, 1)
        let sideTable = DetectedSurface(kind: "table", worldFromSurface: offsetTable, width: 0.1, depth: 0.2)
        var narrowMargin = ReachConfiguration(); narrowMargin.obstacleMargin = 0.01
        check(!EnvironmentGeometry.conflicts(route: .verticalOutward, baseline: [0,1,0], right: [1,0,0], forward: [0,0,-1], configuration: narrowMargin, hand: .right, sweeps: bounds, surfaces: [sideTable]).isEmpty, "Right-side obstacle intersects right-hand outward guide")
        check(EnvironmentGeometry.conflicts(route: .verticalOutward, baseline: [0,1,0], right: [1,0,0], forward: [0,0,-1], configuration: narrowMargin, hand: .left, sweeps: bounds, surfaces: [sideTable]).isEmpty, "Obstacle checks mirror the selected hand correctly")
        let positions: [SIMD3<Float>] = [[0,0,-0.05],[0,0,-0.055],[0,0,-0.059],[0,0,-0.10],[0,0,-0.105],[0,0,-0.109],[0,0,-0.2]]
        let samples = positions.enumerated().map { i, p in
            ReachSample(time: Double(i) * 0.11, route: .verticalFront, position: Position3D(p), target: Position3D(p), targetDistance: 0)
        }
        check(abs(ReachGeometry.directionalDistance(.forward, samples: samples, hand: .right) - 0.105) < 0.0001, "Directional summary uses consecutive outer observations")
        check(ReachGeometry.directionalDistance(.upward, samples: samples, hand: .right) == 0, "Forward reach does not invent upward reach")
        var regionSamples: [ReachSample] = []
        for route in ReachRoute.allCases {
            for i in 0...60 {
                let p = route.illustrationPoint(Float(i)/60, hand: .right)*0.4
                regionSamples.append(ReachSample(time: Double(i)*0.1, route: route,
                    position: Position3D(p), target: Position3D(p), targetDistance: 0,
                    headPosition: Position3D(p + [0,-0.2,-0.3])))
            }
        }
        check(ReachRegion.estimate(regionSamples).count == 3, "Three planar sweeps form three estimated regions")
        var stationary = regionSamples
        for i in stationary.indices { stationary[i].headPosition = Position3D([0,-0.2,-0.4]) }
        check(ReachRegion.estimate(stationary).isEmpty, "A stationary hand never invents a region")
        var regionConflicts = regionSamples
        for i in regionConflicts.indices { regionConflicts[i].environmentConflict = true }
        check(ReachRegion.estimate(regionConflicts).isEmpty, "Conflicted points cannot define a region")
        var sparse = regionSamples
        for i in sparse.indices { sparse[i].time = Double(i) }
        check(ReachRegion.estimate(sparse).isEmpty, "Isolated observations across tracking gaps cannot form an envelope")
        var headGrid: [ReachSample] = []
        for x: Float in [-0.3,0,0.3] {
            for y: Float in [-0.7,-0.45,-0.2] {
                for _ in 0..<8 {
                    let p = Position3D([x,y,-0.4])
                    headGrid.append(ReachSample(time: Double(headGrid.count)*0.12,route: .horizontalSweep,position: p,target: p,targetDistance: 0,headPosition: p,positionReference: "initialHead"))
                }
            }
        }
        for _ in 0..<8 {
            let p = Position3D(SIMD3<Float>(0,-0.7,-1.2))
            headGrid.append(ReachSample(time: Double(headGrid.count)*0.12,route: .horizontalSweep,position: p,target: p,targetDistance: 0,headPosition: p,positionReference: "initialHead"))
        }
        var stationaryHead = headGrid
        for i in stationaryHead.indices {
            stationaryHead[i].position = Position3D([0.2,-0.3,0.1])
            stationaryHead[i].headPosition = stationaryHead[i].position
        }
        let headBounds = SweepLevels.exploration(in: stationaryHead)
        check(!headBounds.hasObservedRange && abs(headBounds.right-headBounds.left) < 0.0001 && abs(headBounds.high-headBounds.low) < 0.0001, "Distance from the head does not invent a swept range, even behind the head")
        for route in ReachRoute.allCases {
            check(simd_distance(route.roundTripPoint(0,hand: .right),route.roundTripPoint(1,hand: .right)) < 0.00001, "A round trip ends where its example started")
            check(simd_distance(route.roundTripPoint(0.5,hand: .right),route.illustrationPoint(1,hand: .right)) < 0.00001, "The middle of a round trip is its turn-around")
        }
        let estimates = ReachRegion.estimate(regionSamples)
        check(estimates.allSatisfy { region in region.vertices.allSatisfy { p in regionSamples.contains { $0.route == region.route && $0.headPosition == p } } }, "Estimated boundaries retain observed 3D depth instead of flattening vertices")
        check(!ObservedCell.supported(in: regionSamples).isEmpty, "Supported hand observations create observed-space cells")
        check(ObservedCell.supported(in: regionConflicts).isEmpty && ObservedCell.supported(in: sparse).isEmpty, "Conflicts and isolated observations across gaps do not create observed-space cells")
        let envelope = ReachEnvelope.estimate(regionSamples)
        check(envelope != nil && envelope!.triangles.count >= 4, "Three supported curves create a closed spatial preview")
        if let envelope {
            var edgeCounts: [String:Int] = [:]
            for face in envelope.triangles {
                check(face.count == 3 && face.allSatisfy { envelope.vertices.indices.contains($0) }, "Envelope triangles index real vertices")
                for i in 0..<3 {
                    let a = face[i], b = face[(i+1)%3]
                    edgeCounts["\(min(a,b)):\(max(a,b))",default: 0] += 1
                }
            }
            check(edgeCounts.values.allSatisfy { $0 == 2 }, "The display envelope is closed without open edges")
            check(envelope.vertices.allSatisfy { vertex in regionSamples.contains { $0.headPosition == vertex } }, "Envelope vertices are observations, not invented outer positions")
        }
        check(ReachEnvelope.estimate(stationary) == nil && ReachEnvelope.estimate(regionConflicts) == nil && ReachEnvelope.estimate(sparse) == nil, "Stationary, conflicted and isolated data never fabricate a filled volume")
        var detector = RoundTripDetector()
        for i in 0..<100 { check(!detector.observe(.zero,time: Double(i)*0.1), "Stillness never completes a movement") }
        for i in 0..<40 { check(!detector.observe([Float(i)*0.005,0,0],time: 10+Double(i)*0.1), "Outward movement alone never completes") }
        detector.invalidateContinuity()
        for i in 0..<20 { check(!detector.observe(.zero,time: 14+Double(i)*0.1), "An unseen return after tracking loss cannot count as an observed return") }
        detector = RoundTripDetector()
        var autoFinished = false
        for i in 0...100 {
            let t = Double(i)*0.1
            let x: Float = i < 40 ? Float(i)*0.005 : (i < 80 ? Float(80-i)*0.005 : 0)
            autoFinished = detector.observe([x,0,0],time: t) || autoFinished
        }
        check(autoFinished, "Supported outward and return movement plus a near-start dwell completes automatically")
        detector = RoundTripDetector()
        autoFinished = false
        for i in 0...100 {
            let x: Float = i < 10 ? 0 : (i < 45 ? Float(i-10)*0.006 : (i < 80 ? 0.21-Float(i-45)*0.0047 : 0.045))
            autoFinished = detector.observe([x,0,0],time: Double(i)*0.1) || autoFinished
        }
        check(autoFinished, "A 4.5cm return offset inside the visible region completes without pinpoint precision")
        check(detector.returnRadius >= 0.05 && detector.returnRadius <= 0.08, "Displayed return radius matches the bounded detector tolerance")
        detector = RoundTripDetector()
        autoFinished = false
        for i in 0...100 {
            let x: Float = i < 10 ? 0 : (i < 45 ? Float(i-10)*0.006 : (i < 80 ? 0.21-Float(i-45)*0.0034 : 0.09))
            autoFinished = detector.observe([x,0,0],time: Double(i)*0.1) || autoFinished
        }
        check(!autoFinished, "Stopping outside the return region never completes automatically")
        detector = RoundTripDetector()
        for i in 0...4 { _ = detector.observe([Float(i%2)*0.004,0,0],time: Double(i)*0.1) }
        check(abs(detector.start!.x - 0.001333333) < 0.0001, "Stable initial points are averaged instead of selecting one noisy frame")
        print("Passed \(checks) measurement geometry, freshness and result checks")
    }
}
