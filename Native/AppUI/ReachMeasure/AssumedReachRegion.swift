import Foundation
import simd

// Additive metadata: intent/proxy state, never a measured elbow-extension claim.
struct ReachBoundaryContext: Codable {
    var protocolID = "maximumExtensionSweep-v1"
    var startPosition: Position3D
    var excursionConfirmed: Bool
    var returnObserved: Bool
    var returnRadius: Float
    var maximumExtensionVerified = false
}
struct AssumedReachParameters: Codable {
    var inwardMargin: Float = 0.03
    var boundaryTolerance: Float = 0.001
    var spatialBinSize: Float = 0.02
    var angularBinDegrees: Float = 10
    var maximumAngularGapDegrees: Float = 60
    var maxTimeGap: Double = 0.4
    var maxSupportStep: Float = 0.04
    var minimumSpatialSpan: Float = 0.1
    // The fitted geometric center can lie just outside the hand-path bounding
    // box. Permit a bounded, recorded extrapolation while retaining all route,
    // support, angular-gap and boundary-model checks.
    var maximumCenterExtrapolationFraction: Float = 0.3
    var startExclusionMargin: Float = 0.02
    var minimumNodeRadius: Float = 0.01
    var minimumBoundarySamples = 24
    var minimumSamplesPerRoute = 6
    var maximumNodes = 144
    var centerPivotTolerance: Double = 0.0001
    func validate() throws {
        guard [inwardMargin,boundaryTolerance,spatialBinSize,angularBinDegrees,maximumAngularGapDegrees,maxSupportStep,minimumSpatialSpan,maximumCenterExtrapolationFraction,startExclusionMargin,minimumNodeRadius].allSatisfy(\.isFinite),
              inwardMargin >= 0, boundaryTolerance > 0, boundaryTolerance <= 0.01, spatialBinSize >= 0.001,
              angularBinDegrees >= 2, angularBinDegrees <= 30, maximumAngularGapDegrees >= angularBinDegrees,
              maximumAngularGapDegrees <= 90, maxTimeGap.isFinite, maxTimeGap > 0, maxSupportStep > 0,
              minimumSpatialSpan > 0, maximumCenterExtrapolationFraction >= 0, maximumCenterExtrapolationFraction <= 1,
              startExclusionMargin >= 0, minimumNodeRadius > 0,
              minimumBoundarySamples >= 12, minimumSamplesPerRoute >= 3, maximumNodes >= 12, maximumNodes <= 256,
              centerPivotTolerance.isFinite, centerPivotTolerance > 0, centerPivotTolerance < 0.1 else { throw ReachDataError.invalid("assumed-region parameters") }
    }
}
struct ReachBoundarySample: Codable {
    var observationID: String
    var supportIDs: [String]
    var route: ReachRoute
    var segmentID: Int
    var time: Double
    var position: Position3D
    var startPosition: Position3D
    var selection = "supported outward-excursion protocol proxy; extension unverified"
}
struct ReachRadialNode: Codable {
    var position: Position3D // an actual boundary proxy sample, NOT a synthetic shoulder pose
    var radius: Float
    var observationID: String
    var supportIDs: [String]
    var route: ReachRoute
    var evidence = "observedBoundaryProxy"
}
struct AssumedBoundaryFit: Codable {
    var supportedDirections: Int
    var unknownDirections: Int
    var maximumAbsoluteRadialDifference: Float?
    var meanAbsoluteRadialDifference: Float?
}
struct ReachRadialFace: Codable { var indices: [Int] }
struct AssumedReachRegion: Codable {
    var model = "LimitedAngularRadialPatches"
    var modelVersion = 1
    var hand: AffectedHand
    var frameID: String
    var status: String // partialCandidate / insufficient
    var insufficiencyReasons: [String]
    var center: Position3D?
    var centerMethod = "algebraic least-squares sphere-center fit to protocol proxies; geometric only, not anatomical"
    var parameters: AssumedReachParameters
    var boundarySamples: [ReachBoundarySample]
    var nodes: [ReachRadialNode]
    var triangles: [ReachRadialFace]
    var fitDiagnostics: AssumedBoundaryFit? = nil
    var maximumExtensionVerified = false
    var fullDirectionalCoverage = false
    var assumptions = [
        "Protocol intent, excursion/return state and local continuity are proxies; elbow extension is not measured.",
        "Only nearby sampled angular directions are bridged by planar boundary patches.",
        "Along a supported ray from the fitted geometric center, the interior is assumed available by posture adjustment.",
        "The center is neither the starting hand nor an observed shoulder joint. Body occupancy is not removed.",
        "Unsupported angular directions remain unknown; no global spherical closure or reachability proof.",
        "The fixed frame assumes no material torso/seating change; head tracking does not verify stationary shoulders.",
        "Interior candidates are not obstacle/body collision checked; observed path clearance does not certify interior free space.",
        "Margin is an engineering contraction, not a clinically validated safety clearance."
    ]
    struct Query {
        var state: String
        var relation: String // inside / boundary / outside / unknown
        var radialLimit: Float?
        var radiusFromCenter: Float?
        var evidence: [String]
    }
    func radialLimit(direction: SIMD3<Float>, contracted: Bool = true) throws -> (Float,[String])? {
        guard let details=try radialDetails(direction:direction,contracted:contracted) else { return nil }
        return (details.0,details.1)
    }
    private func radialDetails(direction: SIMD3<Float>, contracted: Bool) throws -> (Float,[String],Bool)? {
        guard direction.allFinite, simd_length(direction)>0 else { throw ReachDataError.invalid("radial direction") }
        guard status == "partialCandidate", let center else { return nil }
        let d=simd_normalize(direction), c=center.vector
        var best: (Float,[String],Bool)?
        var edgeCounts:[String:Int]=[:]
        func key(_ a:Int,_ b:Int) -> String { "\(min(a,b)):\(max(a,b))" }
        for face in triangles { for i in 0..<3 { edgeCounts[key(face.indices[i],face.indices[(i+1)%3]),default:0]+=1 } }
        for face in triangles {
            let vertices=face.indices.map { nodes[$0].position.vector-c }
            let m=simd_float3x3(columns:(vertices[0],vertices[1],vertices[2]))
            guard abs(simd_determinant(m))>0.00000001 else { continue }
            let coefficients=simd_inverse(m)*d, sum=coefficients.x+coefficients.y+coefficients.z
            guard coefficients.min() >= -0.00001, sum > 0 else { continue }
            let radius=1/sum - (contracted ? parameters.inwardMargin:0)
            guard radius>0 else { continue }
            let ids=Array(Set(face.indices.flatMap { nodes[$0].supportIDs })).sorted()
            // Shared triangle edges can have roundoff differences; use the same max rule in C#.
            let angularBoundary=(0..<3).contains { i in
                abs(coefficients[i]/sum)<=0.00001 && edgeCounts[key(face.indices[(i+1)%3],face.indices[(i+2)%3])]==1
            }
            if best == nil || radius > best!.0 { best=(radius,ids,angularBoundary) }
            else if abs(radius-best!.0)<0.000001 && angularBoundary { best!.2=true }
        }
        return best
    }
    func query(_ position: Position3D, frameID: String, contracted: Bool = true) throws -> Query {
        guard frameID == self.frameID else { throw ReachDataError.registrationRequired }
        guard position.vector.allFinite else { throw ReachDataError.invalid("assumed-region query") }
        guard status == "partialCandidate", let center else { return .init(state:"unknown",relation:"unknown",radialLimit:nil,radiusFromCenter:nil,evidence:[]) }
        let delta=position.vector-center.vector, radius=simd_length(delta)
        if radius<=0.000001 {
            let supported=Set(triangles.flatMap(\.indices)).sorted().map { nodes[$0] }.filter { $0.radius > (contracted ? parameters.inwardMargin:0) }
            return .init(state:supported.isEmpty ? "unknown":"assumedReachable",relation:supported.isEmpty ? "unknown":"boundary",
                radialLimit:nil,radiusFromCenter:radius,evidence:supported.first.map { $0.supportIDs } ?? [])
        }
        guard let (limit,ids,angularBoundary)=try radialDetails(direction:delta,contracted:contracted) else { return .init(state:"unknown",relation:"unknown",radialLimit:nil,radiusFromCenter:radius,evidence:[]) }
        let relation = radius > limit+parameters.boundaryTolerance ? "outside" : (abs(radius-limit)<=parameters.boundaryTolerance || angularBoundary ? "boundary":"inside")
        return .init(state:relation == "outside" ? "unknown":"assumedReachable",relation:relation,radialLimit:limit,radiusFromCenter:radius,evidence:ids)
    }
    func validate() throws {
        try parameters.validate()
        guard model == "LimitedAngularRadialPatches",modelVersion == 1,!maximumExtensionVerified,!fullDirectionalCoverage,
              ["insufficient","partialCandidate"].contains(status),center?.vector.allFinite != false,
              Set(boundarySamples.map(\.observationID)).count == boundarySamples.count,
              boundarySamples.allSatisfy({ $0.position.vector.allFinite && $0.startPosition.vector.allFinite && $0.time.isFinite && $0.supportIDs.count>=3 }),
              nodes.count <= parameters.maximumNodes, nodes.allSatisfy({ $0.position.vector.allFinite && $0.radius.isFinite && $0.radius>0 }),
              triangles.allSatisfy({ $0.indices.count==3 && Set($0.indices).count==3 && $0.indices.allSatisfy(nodes.indices.contains) }) else { throw ReachDataError.invalid("assumed-region geometry") }
        let ids=Set(boundarySamples.map(\.observationID))
        guard nodes.allSatisfy({ ids.contains($0.observationID) }), status != "partialCandidate" || (center != nil && !triangles.isEmpty) else { throw ReachDataError.invalid("assumed-region evidence") }
        if let center {
            guard nodes.allSatisfy({ abs(simd_length($0.position.vector-center.vector)-$0.radius)<0.001 }) else { throw ReachDataError.invalid("radial-node radius") }
            let cosine=cos(parameters.maximumAngularGapDegrees*Float.pi/180)
            guard triangles.count<=nodes.count*2, Set(triangles.map { $0.indices.sorted() }).count==triangles.count else { throw ReachDataError.invalid("duplicate angular faces") }
            for face in triangles {
                let directions=face.indices.map { simd_normalize(nodes[$0].position.vector-center.vector) }
                let a=directions[0],b=directions[1],c=directions[2]
                guard simd_dot(simd_cross(b-a,c-a),a)>0.000001,
                      simd_dot(a,b)>=cosine-0.00001,simd_dot(b,c)>=cosine-0.00001,simd_dot(c,a)>=cosine-0.00001,
                      abs(simd_determinant(simd_float3x3(columns:(a,b,c))))>0.00001 else { throw ReachDataError.invalid("unsupported angular face") }
            }
        }
        if let fit=fitDiagnostics {
            guard fit.supportedDirections>=0,fit.unknownDirections>=0,fit.supportedDirections+fit.unknownDirections==boundarySamples.count,
                  fit.maximumAbsoluteRadialDifference?.isFinite != false,fit.meanAbsoluteRadialDifference?.isFinite != false else { throw ReachDataError.invalid("boundary fit diagnostics") }
        }
    }
}

enum AssumedReachBuilder {
    static func build(arm: ReachRawArm, frameID: String, parameters p: AssumedReachParameters = .init()) throws -> AssumedReachRegion? {
        try p.validate()
        // Legacy v1 files have no phase proxies. Never silently invent extension metadata.
        guard arm.observations.contains(where: { $0.boundaryContext != nil }) else { return nil }
        var region=AssumedReachRegion(hand:arm.hand,frameID:frameID,status:"insufficient",insufficiencyReasons:[],parameters:p,boundarySamples:[],nodes:[],triangles:[])
        let ordered=arm.observations.sorted { $0.sequence < $1.sequence }
        func eligible(_ x: ReachRawObservation) -> Bool {
            guard x.hand == arm.hand, x.frameID == frameID, x.phase == "measuring", x.inclusion == "observed",x.position?.vector.allFinite == true,
                  x.tracking.providerRunning == true,x.tracking.handTracked == true,x.tracking.skeletonAvailable == true,
                  x.tracking.hasKnownMeasurementPosition,
                  let context=x.boundaryContext, context.protocolID == "maximumExtensionSweep-v1", !context.maximumExtensionVerified,
                  context.excursionConfirmed, !context.returnObserved, context.returnRadius.isFinite,context.returnRadius>0,context.startPosition.vector.allFinite else { return false }
            return simd_distance(x.position!.vector,context.startPosition.vector)>context.returnRadius+p.startExclusionMargin
        }
        var bins=Set<String>()
        if ordered.count>=3 {
            for i in 2..<ordered.count {
                let window=Array(ordered[(i-2)...i]), x=window[1]
                guard window.allSatisfy(eligible),zip(window,window.dropFirst()).allSatisfy({ a,b in
                    a.route==b.route && a.segmentID==b.segmentID && b.sequence==a.sequence+1 && b.time>a.time && b.time-a.time<=p.maxTimeGap &&
                    (!(a.sourceTimeKnown && b.sourceTimeKnown) || (a.sourceTime != nil && b.sourceTime != nil && b.sourceTime!>a.sourceTime!)) &&
                    simd_distance(a.position!.vector,b.position!.vector)<=p.maxSupportStep
                }) else { continue }
                let v=x.position!.vector/p.spatialBinSize
                guard v.allFinite,abs(v.x)<Float(Int32.max),abs(v.y)<Float(Int32.max),abs(v.z)<Float(Int32.max) else { continue }
                let key="\(x.route.rawValue):\(Int(floor(v.x))):\(Int(floor(v.y))):\(Int(floor(v.z)))"
                guard bins.insert(key).inserted else { continue }
                region.boundarySamples.append(.init(observationID:x.id,supportIDs:window.map(\.id),route:x.route,segmentID:x.segmentID,time:x.time,position:x.position!,startPosition:x.boundaryContext!.startPosition))
            }
        }
        guard region.boundarySamples.count>=p.minimumBoundarySamples else { region.insufficiencyReasons=["insufficient supported boundary proxies"]; return region }
        let continuous = arm.report?.routes.map(\.route) == [.continuousSweep]
        let routes: [ReachRoute] = continuous ? [.continuousSweep] : ReachRoute.allCases
        guard routes.allSatisfy({ route in region.boundarySamples.filter { $0.route==route }.count>=p.minimumSamplesPerRoute }) else {
            region.insufficiencyReasons=["insufficient supported samples in one or more measurement movements"]; return region
        }
        let points=region.boundarySamples.map(\.position.vector)
        let center: SIMD3<Float>
        if continuous {
            // A one-sided sweep traces a narrow band. A free sphere fit can
            // mistake that band for a distant center. Reuse the head-relative
            // arm proxy, then keep the same sampled-angle and radius checks.
            let low = points.reduce(points[0], simd_min), high = points.reduce(points[0], simd_max)
            guard simd_distance(low, high) > p.minimumSpatialSpan else {
                region.insufficiencyReasons = ["insufficient spatial span for the continuous sweep"]; return region
            }
            center = ReachGuidanceBodyReference.make(hand: arm.hand).shoulder
            region.centerMethod = "head-relative shoulder proxy for one-sided sweep; not an observed shoulder"
            region.assumptions[2] = "Along a supported ray from the head-relative proxy, the interior is assumed available by posture adjustment."
        } else {
            guard let fitted = fitCenter(points, parameters: p) else {
                region.insufficiencyReasons = ["ill-conditioned or implausibly extrapolated geometric center"]; return region
            }
            center = fitted
        }
        region.center=Position3D(center)
        var angular: [String:ReachRadialNode]=[:]
        let radians=p.angularBinDegrees*Float.pi/180
        for sample in region.boundarySamples {
            let delta=sample.position.vector-center, radius=simd_length(delta)
            guard radius>p.minimumNodeRadius else { continue }
            let d=delta/radius
            let key="\(Int(floor(atan2(d.x,-d.z)/radians))):\(Int(floor(asin(max(-1,min(1,d.y)))/radians)))"
            if angular[key] == nil || radius>angular[key]!.radius {
                angular[key] = .init(position:sample.position,radius:radius,observationID:sample.observationID,supportIDs:sample.supportIDs,route:sample.route)
            }
        }
        let keys=angular.keys.sorted()
        // Bounded deterministic complexity, no random selection.
        let chosen=keys.count>p.maximumNodes ? (0..<p.maximumNodes).map { keys[$0*keys.count/p.maximumNodes] }:keys
        region.nodes=chosen.map { angular[$0]! }
        let directions=region.nodes.map { simd_normalize($0.position.vector-center) }
        let cosine=cos(p.maximumAngularGapDegrees*Float.pi/180)
        region.triangles=hull(directions).filter { face in
            let a=directions[face[0]], b=directions[face[1]], c=directions[face[2]]
            // Remove backwards hull-closing faces and bridges over large angular gaps.
            let n=simd_cross(b-a,c-a)
            return simd_dot(n,a)>0.000001 && simd_dot(a,b)>=cosine && simd_dot(b,c)>=cosine && simd_dot(c,a)>=cosine &&
                abs(simd_determinant(simd_float3x3(columns:(a,b,c))))>0.00001
        }.map { face in
            let j=face.firstIndex(of:face.min()!)!;return [face[j],face[(j+1)%3],face[(j+2)%3]]
        }.sorted { $0.lexicographicallyPrecedes($1) }.map { ReachRadialFace(indices:$0) }
        if region.triangles.isEmpty { region.insufficiencyReasons=["no supported 3D angular patches; unmeasured directions left unknown"]; return region }
        region.status="partialCandidate"
        var differences:[Float]=[]
        for sample in region.boundarySamples {
            let delta=sample.position.vector-center
            if simd_length(delta)>0,let (limit,_)=try region.radialLimit(direction:delta,contracted:false) { differences.append(abs(simd_length(delta)-limit)) }
        }
        region.fitDiagnostics = .init(supportedDirections:differences.count,unknownDirections:region.boundarySamples.count-differences.count,
            maximumAbsoluteRadialDifference:differences.max(),meanAbsoluteRadialDifference:differences.isEmpty ? nil:differences.reduce(0,+)/Float(differences.count))
        return region
    }
    // Solve 2*q dot center + constant ~= |q|^2 in a mean-centered coordinate system.
    // This fits only a center. Final radii are directional, not one fitted sphere radius.
    static func fitCenter(_ points: [SIMD3<Float>], parameters: AssumedReachParameters) -> SIMD3<Float>? {
        guard !points.isEmpty else { return nil }
        let mean=points.reduce(SIMD3<Float>.zero,+)/Float(points.count)
        var a=Array(repeating:Array(repeating:0.0,count:4),count:3)
        for point in points {
            let v=point-mean, q=[Double(v.x),Double(v.y),Double(v.z)], squared=q.reduce(0) { $0+$1*$1 }
            for i in 0..<3 { for j in 0..<3 { a[i][j]+=4*q[i]*q[j] }; a[i][3]+=2*q[i]*squared }
        }
        let scale=(0..<3).map { abs(a[$0][$0]) }.max() ?? 0
        guard scale>0 else { return nil }
        for col in 0..<3 {
            let pivot=(col..<3).max { abs(a[$0][col])<abs(a[$1][col]) }!
            guard abs(a[pivot][col])>scale*parameters.centerPivotTolerance else { return nil }
            if pivot != col { a.swapAt(pivot,col) }
            let divisor=a[col][col];for j in col..<4 { a[col][j]/=divisor }
            for row in 0..<3 where row != col { let factor=a[row][col];for j in col..<4 { a[row][j]-=factor*a[col][j] } }
        }
        let center=mean+SIMD3<Float>(Float(a[0][3]),Float(a[1][3]),Float(a[2][3]))
        guard center.allFinite else { return nil }
        let low=points.reduce(points[0],simd_min), high=points.reduce(points[0],simd_max), span=simd_length(high-low)
        guard span>parameters.minimumSpatialSpan, (0..<3).allSatisfy({ center[$0]>=low[$0]-span*parameters.maximumCenterExtrapolationFraction && center[$0]<=high[$0]+span*parameters.maximumCenterExtrapolationFraction }) else { return nil }
        return center
    }
    // Unit-direction convex hull supplies angular adjacency only. No measured-position
    // convex-hull interior is exposed as reachable. Long/backward closing facets are removed.
    static func hull(_ points: [SIMD3<Float>]) -> [[Int]] {
        guard points.count>=4 else { return [] }
        let a=0, b=points.indices.max { simd_distance_squared(points[$0],points[a])<simd_distance_squared(points[$1],points[a]) }!
        let line=points[b]-points[a]
        let c=points.indices.max { simd_length_squared(simd_cross(points[$0]-points[a],line))<simd_length_squared(simd_cross(points[$1]-points[a],line)) }!
        let normal=simd_cross(points[b]-points[a],points[c]-points[a])
        guard simd_length(normal)>0.00001 else { return [] }
        let d=points.indices.max { abs(simd_dot(points[$0]-points[a],normal))<abs(simd_dot(points[$1]-points[a],normal)) }!
        guard abs(simd_dot(points[d]-points[a],normal))>0.00001 else { return [] }
        let inside=(points[a]+points[b]+points[c]+points[d])/4
        func orient(_ f:[Int]) -> [Int] { simd_dot(simd_cross(points[f[1]]-points[f[0]],points[f[2]]-points[f[0]]),inside-points[f[0]])<=0 ? f:[f[0],f[2],f[1]] }
        var faces=[[a,b,c],[a,d,b],[a,c,d],[b,d,c]].map(orient)
        for i in points.indices where ![a,b,c,d].contains(i) {
            let visible=faces.indices.filter { f in
                let t=faces[f], n=simd_cross(points[t[1]]-points[t[0]],points[t[2]]-points[t[0]])
                return simd_dot(n,points[i]-points[t[0]])>0.000001*simd_length(n)
            }
            var edges:[String:(Int,Int,Int)]=[:]
            for f in visible { for j in 0..<3 {
                let u=faces[f][j],v=faces[f][(j+1)%3],key="\(min(u,v)):\(max(u,v))"
                edges[key]=(u,v,(edges[key]?.2 ?? 0)+1)
            } }
            let removed=Set(visible);faces=faces.enumerated().filter { !removed.contains($0.offset) }.map(\.element)
            for key in edges.keys.sorted() { let e=edges[key]!;if e.2==1 { faces.append(orient([e.0,e.1,i])) } }
        }
        return faces
    }
}

extension ReachWorkspaceArm {
    // Observation evidence wins. A negative/outside region result is never "unreachable".
    func query(_ position: Position3D, frameID: String, contracted: Bool = true) throws -> (state:String,relation:String,evidence:[String]) {
        if let workspace {
            let observed=try workspace.query(position,frameID:frameID)
            if observed.state != "unknown" { return (observed.state,"observation",observed.evidence) }
        }
        if let assumedRegion {
            let candidate=try assumedRegion.query(position,frameID:frameID,contracted:contracted)
            return (candidate.state,candidate.relation,candidate.evidence)
        }
        return ("unknown","unknown",[])
    }
}

extension ReachWorkspaceResult {
    func queryUnityWorld(_ position: Position3D, hand: AffectedHand, registeredWorldEpochID: String, contracted: Bool = true) throws -> (state:String,relation:String,evidence:[String]) {
        guard let frame else { throw ReachDataError.registrationRequired }
        guard let arm=arm(hand) else { throw ReachDataError.invalid("arm") }
        let local=try frame.measurementPosition(unityWorld:position,registeredWorldEpochID:registeredWorldEpochID)
        return try arm.query(local,frameID:frame.id,contracted:contracted)
    }
}
