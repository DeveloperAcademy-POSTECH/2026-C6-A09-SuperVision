import Foundation
import simd

@main struct AssumedRegionChecks {
    static func main() async throws {
        func check(_ condition: Bool,_ text: String = "check") { precondition(condition,text) }
        check(AssumedReachParameters().maximumCenterExtrapolationFraction == 0.3,
              "Default center extrapolation should permit bounded measured-path fits")
        let destination=URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        let state=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
        let frame=ReachFrame(id:"assumed-frame",worldEpochID:"synthetic-assumed-world",origin:[0,1.3,0],right:[1,0,0],forward:[0,0,-1])
        func arm(_ hand: AffectedHand) -> ReachRawArm {
            let center=SIMD3<Float>(hand == .left ? -0.24:0.24,-0.25,0)
            let scale:Float=hand == .left ? 1:0.8
            var observations:[ReachRawObservation]=[]
            for (routeIndex,route) in ReachRoute.allCases.enumerated() {
                func position(_ i:Int) -> SIMD3<Float> {
                    let t=Float(i)*Float.pi/110
                    switch route {
                    case .horizontalSweep: return center+scale*SIMD3<Float>(0.55*cos(t),0,-0.72*sin(t))
                    case .frontalArc: return center+scale*SIMD3<Float>(0.55*cos(t),0.42*sin(t),0)
                    default: return center+scale*SIMD3<Float>(0,0.42*cos(t),-0.72*sin(t))
                    }
                }
                for i in 0...110 {
                    let sequence=observations.count, p=position(i), start=position(0)
                    let context=ReachBoundaryContext(startPosition:Position3D(start),excursionConfirmed:i>=8,returnObserved:i>=103,returnRadius:0.05)
                    observations.append(.init(id:"\(hand.rawValue)-\(sequence)",sequence:sequence,time:Double(sequence)*0.033,sourceTimeKnown:true,sourceTime:Double(sequence)*0.033,
                        hand:hand,route:route,phase:"measuring",frameID:frame.id,segmentID:routeIndex,position:Position3D(p),tracking:state,trackingFlags:ReachTrackingFlag.flags(state),
                        inclusion:"observed",reason:"valid",boundaryContext:context))
                }
            }
            // These cannot become boundary samples even with an excursion flag.
            for (phase,inclusion,reason) in [("movementPreview","excluded","nonMeasurementPhase"),("measuring","excluded","positionJump")] {
                let sequence=observations.count
                observations.append(.init(id:"\(hand.rawValue)-bad-\(sequence)",sequence:sequence,time:Double(sequence)*0.033,sourceTimeKnown:false,sourceTime:nil,hand:hand,route:.sagittalArc,phase:phase,
                    frameID:frame.id,segmentID:9,position:Position3D([8,8,8]),tracking:state,trackingFlags:ReachTrackingFlag.flags(state),inclusion:inclusion,reason:reason,
                    boundaryContext:.init(startPosition:Position3D(.zero),excursionConfirmed:true,returnObserved:false,returnRadius:0.05)))
            }
            return .init(hand:hand,workflowStatus:"interrupted",observations:observations,events:[],report:nil)
        }
        let raw=ReachRawRecord(sessionID:"00000000-0000-4000-8000-000000000101",attemptID:"00000000-0000-4000-8000-000000000102",affectedSide:.left,
            createdAt:"2026-10-29T00:00:00Z",updatedAt:"2026-10-29T00:02:00Z",isSynthetic:true,workflowStatus:"interrupted",frame:frame,arms:[arm(.left),arm(.right)])
        try ReachWorkspaceIO.validate(raw)
        struct QueryCase: Codable {
            var hand:String;var position:Position3D;var contracted:Bool;var state:String;var relation:String;var armState:String;var radialLimit:Float?
        }
        struct Cases:Codable {var cases:[QueryCase]}
        var cases:[QueryCase]=[]
        let result=try ReachWorkspaceBuilder.build(raw)
        let again=try ReachWorkspaceBuilder.build(raw)
        check(try ReachWorkspaceIO.encoder().encode(result)==ReachWorkspaceIO.encoder().encode(again),"Determinism")
        for hand in AffectedHand.allCases {
            let a=result.arm(hand)!, r=a.assumedRegion!
            print("\(hand.rawValue): \(r.status), proxies=\(r.boundarySamples.count), nodes=\(r.nodes.count), faces=\(r.triangles.count), center=\(String(describing:r.center))")
            check(r.status=="partialCandidate","Expected a supported partial region")
            try r.validate()
            check(!r.maximumExtensionVerified && !r.fullDirectionalCoverage)
            let original=raw.arms.first { $0.hand==hand }!
            let byID=Dictionary(uniqueKeysWithValues:original.observations.map { ($0.id,$0) })
            check(r.boundarySamples.allSatisfy { s in
                let x=byID[s.observationID]!
                return x.phase=="measuring" && x.inclusion=="observed" && x.boundaryContext!.excursionConfirmed && !x.boundaryContext!.returnObserved && !x.id.contains("bad")
            },"Boundary extraction excludes approach, preparation, return and outliers")
            check(r.nodes.map(\.radius).max()!-r.nodes.map(\.radius).min()!>0.1,"Directional asymmetry retained")
            let face=r.triangles[0].indices, c=r.center!.vector
            let boundary=face.map { r.nodes[$0].position.vector }.reduce(SIMD3<Float>.zero,+)/3
            let direction=simd_normalize(boundary-c)
            let outer=try r.radialLimit(direction:direction,contracted:false)!.0
            let inner=try r.radialLimit(direction:direction,contracted:true)!.0
            check(abs(outer-inner-r.parameters.inwardMargin)<0.00001,"Radial engineering contraction")
            check(try r.query(Position3D(c+direction*(inner*0.5)),frameID:frame.id).state=="assumedReachable")
            check(try r.query(Position3D(c+direction*inner),frameID:frame.id).relation=="boundary")
            let nearOuter=c+direction*(outer-r.parameters.inwardMargin/2)
            check(try r.query(Position3D(nearOuter),frameID:frame.id,contracted:false).relation=="inside")
            check(try r.query(Position3D(nearOuter),frameID:frame.id).relation=="outside")
            check(try r.query(Position3D(c+direction*(outer+0.1)),frameID:frame.id).state=="unknown","Outside is not unreachable")
            check(try r.radialLimit(direction:[0,0,1])==nil,"No blind rear closure")
            var edges:[String:(Int,Int,Int)]=[:]
            for face in r.triangles {for i in 0..<3 {
                let a=min(face.indices[i],face.indices[(i+1)%3]),b=max(face.indices[i],face.indices[(i+1)%3]),key="\(a):\(b)"
                edges[key]=(a,b,(edges[key]?.2 ?? 0)+1)
            }}
            func edgePoint(_ count:Int) -> SIMD3<Float> {
                let edge=edges[edges.keys.sorted().first { edges[$0]!.2==count }!]!
                let boundary=(r.nodes[edge.0].position.vector+r.nodes[edge.1].position.vector)/2
                return c+(boundary-c)*0.5
            }
            let angularBoundaryPoint=edgePoint(1),internalPoint=edgePoint(2)
            check(try r.query(Position3D(angularBoundaryPoint),frameID:frame.id).relation=="boundary","Angular side wall is a boundary")
            check(try r.query(Position3D(internalPoint),frameID:frame.id).relation=="inside","Shared triangulation edges are not exterior boundaries")
            for contracted in [false,true] {
                for point in [c,c+direction*(inner*0.5),c+direction*inner,c+direction*outer,nearOuter,c+direction*(outer+0.1),c+SIMD3<Float>(0,0,0.5),r.nodes[0].position.vector,angularBoundaryPoint,internalPoint] {
                    let q=try r.query(Position3D(point),frameID:frame.id,contracted:contracted)
                    let armQuery=try a.query(Position3D(point),frameID:frame.id,contracted:contracted)
                    cases.append(.init(hand:hand.rawValue,position:Position3D(point),contracted:contracted,state:q.state,relation:q.relation,armState:armQuery.0,radialLimit:q.radialLimit))
                }
            }
            let node=r.nodes[0].position
            check(try a.query(node,frameID:frame.id).0=="observed","Observation evidence wins")
            check(try a.query(Position3D(c+direction*(inner*0.5)),frameID:frame.id).0=="assumedReachable")
            do { _=try r.query(node,frameID:"wrong");preconditionFailure() } catch ReachDataError.registrationRequired {}
            var parameters=r.parameters;parameters.inwardMargin=10
            let empty=try AssumedReachBuilder.build(arm:original,frameID:frame.id,parameters:parameters)!
            check(try empty.query(Position3D(c),frameID:frame.id).state=="unknown","Huge margin cannot produce negative-radius space")
        }
        check(result.arms[0].assumedRegion!.center!.x<0 && result.arms[1].assumedRegion!.center!.x>0,"Independent arm centers")
        var sparse=raw.arms[0];sparse.observations=sparse.observations.filter { $0.route == .horizontalSweep }
        check(try AssumedReachBuilder.build(arm:sparse,frameID:frame.id)!.status=="insufficient")
        var incomplete=raw
        for i in incomplete.arms.indices {incomplete.arms[i].observations=incomplete.arms[i].observations.filter { $0.route == .horizontalSweep }}
        let insufficient=try ReachWorkspaceBuilder.build(incomplete)
        check(insufficient.arms.allSatisfy { $0.assumedRegion?.status=="insufficient" && $0.assumedRegion?.center==nil })
        let incompleteFolder=destination.appendingPathComponent("incomplete")
        try FileManager.default.createDirectory(at:incompleteFolder,withIntermediateDirectories:true)
        try ReachWorkspaceIO.encoder().encode(incomplete).write(to:incompleteFolder.appendingPathComponent("raw.json"))
        try ReachWorkspaceIO.encoder().encode(insufficient).write(to:incompleteFolder.appendingPathComponent("workspace.json"))
        var unknownTracking=raw.arms[0]
        for i in unknownTracking.observations.indices { unknownTracking.observations[i].tracking.skeletonAvailable=nil }
        check(try AssumedReachBuilder.build(arm:unknownTracking,frameID:frame.id)!.boundarySamples.isEmpty,"Unknown tracking cannot establish maximum boundary proxies")
        var legacy=raw
        for i in legacy.arms.indices { for j in legacy.arms[i].observations.indices { legacy.arms[i].observations[j].boundaryContext=nil } }
        let old=try ReachWorkspaceBuilder.build(legacy)
        check(old.arms.allSatisfy { $0.assumedRegion==nil },"Legacy files cannot gain inferred regions")
        for i in result.arms.indices {
            check(try ReachWorkspaceIO.encoder().encode(result.arms[i].workspace)==ReachWorkspaceIO.encoder().encode(old.arms[i].workspace),"Observed workspace unchanged")
        }
        let local=Position3D([0.1,-0.3,-0.4]), world=try frame.unityWorld(Position3D([0.1,-0.3,-0.4]),registeredWorldEpochID:frame.worldEpochID)
        check(try simd_distance(frame.measurementPosition(unityWorld:world,registeredWorldEpochID:frame.worldEpochID).vector,local.vector)<0.00001,"World/local roundtrip")
        let rotated=ReachFrame(worldEpochID:"rotated",origin:[1,2,3],right:[0,0,-1],forward:[-1,0,0])
        let rotatedWorld=try rotated.unityWorld(local,registeredWorldEpochID:"rotated")
        check(try simd_distance(rotated.measurementPosition(unityWorld:rotatedWorld,registeredWorldEpochID:"rotated").vector,local.vector)<0.00001,"Rotated inverse transform")
        let store=ReachWorkspaceStore(root:destination.appendingPathComponent("store"))
        try await store.save(raw)
        let (_,loaded)=try await store.load(destination.appendingPathComponent("store").appendingPathComponent(raw.attemptID))
        check(try ReachWorkspaceIO.encoder().encode(loaded)==ReachWorkspaceIO.encoder().encode(result),"JSON/store roundtrip")
        var custom=AssumedReachParameters();custom.inwardMargin=0.07
        try await store.save(raw,assumedParameters:custom)
        let (_,customLoaded)=try await store.load(destination.appendingPathComponent("store").appendingPathComponent(raw.attemptID))
        check(customLoaded.arms.allSatisfy { $0.assumedRegion?.parameters.inwardMargin==0.07 },"Custom contraction persisted")
        if let r=result.arms[0].assumedRegion {
            var invalid=r;invalid.triangles[0].indices=[0,0,1]
            do {try invalid.validate();preconditionFailure()} catch ReachDataError.invalid(_) {}
        }
        try ReachWorkspaceIO.encoder().encode(Cases(cases:cases)).write(to:destination.appendingPathComponent("query-cases.json"))
        try ReachWorkspaceIO.encoder().encode(raw).write(to:destination.appendingPathComponent("raw.json"))
        try ReachWorkspaceIO.encoder().encode(result).write(to:destination.appendingPathComponent("workspace.json"))
        print("PASS assumed boundary selection, asymmetric patches, interior/boundary/outside, unknown gaps, margins, provenance, determinism, bilateral separation, legacy compatibility and JSON/store")
    }
}
