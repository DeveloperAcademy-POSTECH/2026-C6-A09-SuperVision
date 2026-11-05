import Foundation
import simd

@MainActor final class HandTrackingService {
    struct PalmObservation { var palm: SIMD3<Float>; var time: Double }
    var statusMessage="synthetic test"; var trackingState=HandTrackingState()
    var environmentSnapshot=EnvironmentSnapshot.demoClear
    var latest: PalmObservation?; var deviceTransform: simd_float4x4?; var errorMessage:String?
    func start(hand:AffectedHand) async throws {}
    func stop() {}
    func refreshDevice(at time:Double, allowWristReference: Bool = false) {}
}
struct FlowCase: Codable { var name:String; var status:String; var detail:String }
@main struct AutomaticCompletionChecks {
    @MainActor static var time=0.0, rows:[FlowCase]=[]
    static let palm=SIMD3<Float>(-0.12,1.1,-0.45)
    static var head:simd_float4x4 { var h=matrix_identity_float4x4;h.columns.3=[0,1.35,0,1];return h }
    static let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
    @MainActor static func check(_ name:String,_ value:Bool,_ detail:String) { let row=FlowCase(name:name,status:value ? "PASS":"FAIL",detail:detail);rows.append(row);print("\(row.status) \(name): \(detail)") }
    @MainActor static func tick(_ s:ReachSession,_ p:SIMD3<Float>?,environment:EnvironmentSnapshot = .demoClear,dt:Double=1.0/30,headValid:Bool=true) {
        time += dt;s.tick(now:time,dt:dt,palm:p,device:headValid ? head:nil,environment:environment,trackingState:p == nil ? HandTrackingState(handTracked:false):good)
    }
    @MainActor static func ready(_ s:ReachSession) {
        for _ in 0..<600 { if s.phase == .measuring {return};tick(s,palm);if s.phase == .positioning{s.confirmSeatReference()};if s.phase == .calibrating{s.confirmMovementStart()} }
        fatalError("measurement gate")
    }
    @MainActor static func make()->ReachSession { let s=ReachSession();s.prepare(demo:false);ready(s);return s }
    // Hand-authored test input is anchored at both ends and never invokes completion itself.
    @MainActor static func roundtrip(_ s:ReachSession,environment:EnvironmentSnapshot = .demoClear,seconds:Double=6) {
        let route=s.currentRoute,start=s.movementStartWorld!,first=route.roundTripPoint(0,hand:s.hand)
        for i in 0..<Int((seconds+1)*30) {
            if s.phase != .measuring {return}
            let t=Float(min(Double(i)/30/seconds,1))
            tick(s,start+(route.roundTripPoint(t,hand:s.hand)-first)*0.25,environment:environment)
        }
    }
    @MainActor static func preparationChecks() {
        func waiting() -> ReachSession {
            let s=ReachSession();s.prepare(demo:false)
            for _ in 0..<600 { if s.phase == .calibrating { return s };tick(s,palm);if s.phase == .positioning{s.confirmSeatReference()} }
            fatalError("preparation entry")
        }
        func frames(_ s:ReachSession,_ count:Int,_ p:SIMD3<Float>? = palm) { for _ in 0..<count { tick(s,p) } }
        let s=waiting();frames(s,90)
        check("prep-video-gate",s.phase == .calibrating && s.movementStartWorld == nil,"stable hand alone cannot skip instruction")
        let intro=s.instructionID;s.instructionPresented(id:intro);frames(s,25)
        check("prep-automatic-fixed-start",s.phase == .movementPreview && s.movementStartWorld == palm,"fresh stable hand fixes start without a button")
        for _ in 0..<130 { if s.phase == .measuring { break };tick(s,palm) }
        check("prep-three-valid-seconds",s.phase == .measuring && s.samples.isEmpty,"three valid seconds lead to measurement; preparation is not raw")
        roundtrip(s)
        check("prep-next-intro-required",s.phase == .calibrating && s.currentRoute == .frontalArc && !s.instructionReady,"automatic completion opens the next instruction gate")
        s.instructionPresented(id:intro);frames(s,60)
        check("prep-old-media-event-ignored",s.phase == .calibrating && !s.instructionReady,"stale instruction identity cannot unlock next movement")
        s.instructionPresented(id:s.instructionID);frames(s,150)
        check("prep-next-automatic",s.phase == .measuring,"next movement prepares automatically after its own instruction")
        let jitter=waiting();jitter.instructionPresented(id:jitter.instructionID)
        for i in 0..<28 {tick(jitter,palm+[0.012*sin(Float(i)*0.6),0.01*cos(Float(i)*0.5),0])}
        check("prep-tremor-tolerated",jitter.phase == .movementPreview && simd_distance(jitter.movementStartWorld!,palm)<0.02,"small tremor does not endlessly reset readiness")
        let moving=waiting();moving.instructionPresented(id:moving.instructionID)
        for i in 0..<240 {tick(moving,palm+[Float(i % 120)*0.006,0,0])}
        check("prep-large-motion-waits",moving.phase == .calibrating,"moving hand is not captured as a ready start")
        frames(moving,40)
        check("prep-motion-settles",moving.phase == .movementPreview,"stationary fresh hand after motion can prepare")
        let gap=waiting();gap.instructionPresented(id:gap.instructionID);frames(gap,10);frames(gap,30,nil);frames(gap,10)
        check("prep-gap-breaks-candidate",gap.phase == .calibrating,"candidate observations do not bridge tracking loss")
        frames(gap,35);let fixed=gap.movementStartWorld!;frames(gap,40);let remaining=gap.preparationRemaining
        frames(gap,90,nil)
        check("prep-loss-freezes-count",gap.phase == .movementPreview && gap.preparationRemaining == remaining && gap.movementStartWorld == fixed,"tracking loss preserves fixed point and pauses countdown")
        frames(gap,10)
        check("prep-reacquisition-settles",gap.phase == .movementPreview && gap.preparationRemaining == remaining,"reacquisition needs 0.35s before countdown resumes")
        frames(gap,120)
        check("prep-recovery-starts",gap.phase == .measuring,"fresh stable reacquisition resumes instead of restarting task")
        let paused=waiting();paused.instructionPresented(id:paused.instructionID);frames(paused,25);frames(paused,40);let remain=paused.preparationRemaining
        paused.toggleUserPause();frames(paused,240)
        check("prep-rest-freezes",paused.phase == .movementPreview && paused.preparationRemaining == remain && paused.rawObservations.isEmpty,"deliberate rest cannot count as readiness or raw")
        paused.toggleUserPause();frames(paused,130)
        check("prep-rest-resumes",paused.phase == .measuring,"rest resumes via fresh observation gate")
        let leave=waiting();leave.instructionPresented(id:leave.instructionID);frames(leave,25);let first=leave.movementStartWorld!
        frames(leave,180,palm+[0.15,0,0])
        check("prep-exit-keeps-start",leave.phase == .movementPreview && leave.preparationNeedsReturn && leave.movementStartWorld == first,"start does not chase a moved hand")
        leave.confirmMovementStart();let replacement=leave.movementStartWorld;frames(leave,130,palm+[0.15,0,0])
        check("prep-explicit-reset",replacement != first && leave.phase == .measuring,"manual reset chooses new start then preserves countdown rule")
        let headLoss=waiting();headLoss.instructionPresented(id:headLoss.instructionID)
        for _ in 0..<120 { tick(headLoss,palm,headValid:false) }
        check("prep-head-required",headLoss.phase == .calibrating && headLoss.movementStartWorld == nil,"head loss cannot prepare")
        let stale=waiting();stale.instructionPresented(id:stale.instructionID);let old=time
        for _ in 0..<120 {time += 1.0/30;stale.tick(now:time,dt:1.0/30,palm:palm,device:head,environment:.demoClear,trackingState:good,sourceTime:old)}
        check("prep-duplicate-stale-source",stale.phase == .calibrating && stale.movementStartWorld == nil,"repeated source observation is not fresh preparation time")
        let text=waiting();text.instructionPresented(id:text.instructionID,unavailable:true);frames(text,80)
        check("prep-text-time",text.phase == .calibrating,"failed video still allows time to read text")
        frames(text,150)
        check("prep-text-fallback",text.phase == .measuring,"text plus valid stable tracking cannot permanently block measurement")
        let jumped=waiting();jumped.instructionPresented(id:jumped.instructionID);frames(jumped,10)
        tick(jumped,palm+[0.3,0,0]);frames(jumped,10)
        check("prep-coordinate-jump-rejected",jumped.phase == .calibrating && jumped.movementStartWorld == nil,"jump and return cannot complete the readiness window")
        frames(jumped,40)
        check("prep-jump-recovered",jumped.phase == .movementPreview,"fresh observations recover after an outlier without freezing readiness forever")
        let restText=waiting();restText.instructionPresented(id:restText.instructionID,unavailable:true);restText.toggleUserPause();frames(restText,180)
        check("prep-text-rest-paused",!restText.instructionReady && restText.phase == .calibrating,"deliberate rest does not consume text instruction time")
        let manual=waiting();manual.confirmMovementStart();frames(manual,130)
        check("prep-manual-fallback",manual.phase == .measuring,"explicit readiness remains available without automatic pose acceptance")
        let start=ReachRoute.sagittalArc.roundTripPoint(0,hand:.left)
        let high=ReachRoute.sagittalArc.roundTripPoint(0.25,hand:.left)
        check("sagittal-low-forward-up",high.y>start.y && high.z<start.z && ReachRoute.sagittalArc.roundTripPoint(1,hand:.left)==start,"new example raises forward from low then returns")
        check("protocol-distinguishable",manual.progressReport().guidePolicy.contains("three-plane-v2"),"existing guidePolicy identifies changed protocol without new JSON keys")
    }
    @MainActor static func replayChecks() {
        func waiting() -> ReachSession {
            let s=ReachSession();s.prepare(demo:false)
            for _ in 0..<600 {if s.phase == .calibrating{return s};tick(s,palm);if s.phase == .positioning{s.confirmSeatReference()}}
            fatalError("replay test guidance")
        }
        func frames(_ s:ReachSession,_ n:Int) {for _ in 0..<n{tick(s,palm)}}
        let s=waiting(), id=s.instructionID, first=UUID(), second=UUID(), third=UUID()
        s.handleInstructionPlayback(.started(first),id:id);frames(s,30)
        check("replay-initial-video-blocks",s.movementStartWorld == nil && !s.canConfirmMovementStart,"video playback blocks automatic and manual preparation")
        s.handleInstructionPlayback(.started(second),id:id);frames(s,90)
        check("replay-before-completion-blocks",s.phase == .calibrating && s.movementStartWorld == nil,"replay before first completion cannot fix a start")
        let staleComplete=s.handleInstructionPlayback(.completed(first),id:id), staleFailure=s.handleInstructionPlayback(.failed(first),id:id)
        check("replay-stale-events-ignored",!staleComplete && !staleFailure && !s.instructionReady,"old completion/failure cannot unlock or start text fallback")
        s.handleInstructionPlayback(.completed(second),id:id);frames(s,10)
        s.handleInstructionPlayback(.started(third),id:id);frames(s,100)
        check("replay-after-completion-blocks",s.phase == .calibrating && s.movementStartWorld == nil && !s.instructionReady,"replay clears ready flag and partial candidate")
        s.handleInstructionPlayback(.completed(third),id:id);frames(s,25);frames(s,45)
        check("replay-preparing-fixture",s.phase == .movementPreview && s.preparationRemaining<3,"fixture has fixed start and elapsed preparation")
        let fourth=UUID();s.handleInstructionPlayback(.started(fourth),id:id)
        check("replay-fixed-start-cleared",s.phase == .calibrating && s.instructionID == id && s.movementStartWorld == nil && s.preparationRemaining == 3,"same movement reopens guidance and discards only pre-measurement state")
        frames(s,180)
        check("replay-preparing-no-start",s.phase == .calibrating && s.rawObservations.isEmpty,"no countdown or raw data while rewatching a fixed-start preparation")
        s.handleInstructionPlayback(.failed(fourth),id:id);frames(s,80)
        check("replay-failure-fresh-reading-time",!s.instructionReady && !s.canConfirmMovementStart && s.movementStartWorld == nil,"new failure guarantees three text seconds; previous ready state is gone")
        _=s.handleInstructionPlayback(.failed(fourth),id:id);_=s.handleInstructionPlayback(.completed(third),id:id)
        frames(s,15)
        check("replay-duplicate-failure-no-reset",s.instructionReady && s.movementStartWorld == nil,"duplicate failure and old completion cannot alter text timing")
        frames(s,20)
        check("replay-text-new-countdown",s.phase == .movementPreview && s.preparationRemaining == 3 && s.rawObservations.isEmpty,"new candidate is followed by a new full preparation interval")
        frames(s,120)
        check("replay-text-recovery-starts",s.phase == .measuring,"text fallback recovers safely after reading/candidate/preparation")
        let count=s.rawObservations.count, start=s.movementStartWorld
        let rejected = !s.handleInstructionPlayback(.started(UUID()),id:id) && !s.handleInstructionPlayback(.failed(fourth),id:id) && !s.handleInstructionPlayback(.completed(fourth),id:id)
        check("replay-measuring-untouched",rejected && s.phase == .measuring && s.rawObservations.count == count && s.movementStartWorld == start,"media events cannot reset measured data or the fixed detector start")
        roundtrip(s)
        check("replay-detector-still-completes",s.currentRoute == .frontalArc && s.routeObservations.last?.endReason == .automaticRoundTrip,"unchanged round-trip detector still completes after rejected media events")
        let failed=waiting(), failID=failed.instructionID, token=UUID()
        failed.handleInstructionPlayback(.started(token),id:failID);failed.handleInstructionPlayback(.failed(token),id:failID);frames(failed,80)
        check("replay-initial-failure-reading",failed.phase == .calibrating && !failed.instructionReady,"first failure also preserves text reading time")
        let retry=UUID();failed.handleInstructionPlayback(.started(retry),id:failID)
        failed.handleInstructionPlayback(.failed(retry),id:failID);frames(failed,80)
        check("replay-failure-timer-restarts",failed.phase == .calibrating && !failed.instructionReady,"a new failed replay does not inherit a prior text timer")
    }
    @MainActor static func main() async throws {
        setbuf(stdout,nil)
        let output=URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        preparationChecks()
        replayChecks()
        let still=make();for _ in 0..<600{tick(still,palm)}
        check("stationary-no-completion",still.phase == .measuring,"20s valid stationary frames do not establish excursion")
        let tiny=make();for i in 0..<300{tick(tiny,palm+SIMD3<Float>(0.025*sin(Float(i)/20),0,0))}
        check("insufficient-excursion",tiny.phase == .measuring,"2.5cm jitter stays below unchanged 5-8cm radius + 2cm excursion margin")
        let noDwell=make();let start=noDwell.movementStartWorld!
        for i in 0..<270 { let f=Float(i%90)/90;let d:Float=f<0.45 ? 0.22 : (f<0.55 ? 0:0.22);tick(noDwell,start+[d,0,0]) }
        check("no-dwell-no-completion",noDwell.phase == .measuring,"brief returns and coordinate jumps do not satisfy 0.6s dwell")
        let smoothNoDwell=make()
        for i in 0..<600 {
            let t=Double(i%60)/30
            let d:Float=t<0.4 ? Float(t/0.4)*0.22 : (t<1.5 ? 0.22:(t<1.9 ? Float((1.9-t)/0.4)*0.22:0))
            tick(smoothNoDwell,palm+[d,0,0])
        }
        check("smooth-return-short-dwell",smoothNoDwell.phase == .measuring && smoothNoDwell.rawObservations.allSatisfy{$0.reason != "positionJump"},"continuous valid round trips with <0.6s inside return region do not complete")
        let slow=make()
        for i in 0..<48 {
            let t=Float(min(Double(i)/24,1)),delta=slow.currentRoute.roundTripPoint(t,hand:slow.hand)-slow.currentRoute.roundTripPoint(0,hand:slow.hand)
            time += 0.5
            slow.tick(now:time,dt:0.06,palm:slow.movementStartWorld!+delta*0.25,device:head,environment:.demoClear,trackingState:good)
        }
        check("slow-poll-breaks-continuity",slow.phase == .measuring,"0.5s observation spacing exceeds unchanged 0.4s continuity window; raw count alone does not prove detector timing")
        let missing=make();roundtrip(missing,environment:EnvironmentSnapshot(isRunning:true,surfaces:[]))
        check("no-planes-blocks-auto",missing.phase == .measuring && missing.guideObstructed && missing.rawObservations.allSatisfy{$0.inclusion == "excluded"},"real gating: environmentHasObservation=false invalidates detector despite valid palm round trip")
        roundtrip(missing)
        check("planes-recovered-fresh-roundtrip",missing.currentRoute == .frontalArc,"fresh supported round trip after plane recovery completes horizontal route")
        let loss=make();for i in 0..<120{tick(loss,palm+[Float(i)/120*0.22,0,0])}
        for _ in 0..<30{tick(loss,nil)}
        for _ in 0..<90{tick(loss,palm)}
        check("loss-return-not-completion",loss.phase == .measuring,"tracking loss breaks return travel/dwell; teleport back and wait cannot finish")
        roundtrip(loss)
        check("loss-then-fresh-roundtrip",loss.currentRoute == .frontalArc,"new observed excursion/return/dwell succeeds after tracking recovery")
        let rest=make();for i in 0..<120{tick(rest,palm+[Float(i)/120*0.22,0,0])};rest.toggleUserPause()
        let rawBefore=rest.rawObservations.count;for _ in 0..<120{tick(rest,palm)};rest.toggleUserPause()
        for _ in 0..<90{tick(rest,palm)}
        check("rest-breaks-return",rest.phase == .measuring && rawBefore+90 == rest.rawObservations.count,"pause does not record/dwell; resume at start alone cannot complete")
        roundtrip(rest);check("rest-then-fresh-roundtrip",rest.currentRoute == .frontalArc,"unchanged rules permit fresh observed trip after rest")
        let headLost=make();for _ in 0..<120{tick(headLost,palm,headValid:false)}
        check("head-loss-excluded",headLost.phase == .measuring && headLost.rawObservations.allSatisfy{$0.inclusion == "excluded"},"invalid head transform excludes frames and prevents automatic completion")
        // Exercise unchanged production detector directly at the minimum-clock boundary.
        var detector=RoundTripDetector();detector.prime(start:.zero);var beforeMinimum=false,afterMinimum=false
        for i in 0..<150 {
            let t=Double(i)/30;let x:Float=t<0.6 ? Float(t/0.6)*0.2 : (t<1.2 ? Float((1.2-t)/0.6)*0.2:0)
            let complete=detector.observe([x,0,0],time:t)
            if t<3{beforeMinimum = beforeMinimum || complete}else{afterMinimum = afterMinimum || complete}
        }
        check("minimum-duration-unchanged",!beforeMinimum && afterMinimum,"minimum 3s gate remains; successful return may dwell while waiting for the minimum clock")
        // Retain the historical bug fixture as a negative control; test the actual
        // production helper separately, so a duplicated QA-only formula cannot hide regressions.
        for hand in AffectedHand.allCases {
            for routeIndex in 0..<3 {
                let s=ReachSession();s.hand=hand;s.prepare(demo:false);ready(s)
                for _ in 0..<routeIndex{s.requestDirectionComplete();ready(s)}
                let route=s.currentRoute, fixed=s.movementStartWorld!
                let first=s.demoPalmPosition(progress:0),last=s.demoPalmPosition(progress:1)
                check("demo-endpoints-\(hand.rawValue)-\(route.rawValue)",simd_distance(first,fixed)<0.00001 && simd_distance(last,fixed)<0.00001,"production demo begins/ends at the fixed blue start")
                let old=route.roundTripPoint(1,hand:hand)
                check("legacy-offset-control-\(hand.rawValue)-\(route.rawValue)",simd_length(SIMD3<Float>(old.x*0.4,old.y*0.45,old.z*0.4))>0.3,"historical offset fixture retained as a negative control")
                for i in 0..<450 {
                    if s.phase != .measuring {break}
                    tick(s,s.demoPalmPosition(progress:Float(min(Double(i)/30/12,1))))
                }
                check("production-demo-auto-\(hand.rawValue)-\(route.rawValue)",s.routeObservations.last?.endReason == .automaticRoundTrip,"actual production demo path completes without manual finish")
            }
        }
        // A translated/yawed frame and a recaptured route start must use the new blue start.
        let moved=ReachSession();moved.prepare(demo:false)
        time += 1
        var rotated=simd_float4x4(simd_quatf(angle:.pi/3,axis:[0,1,0]));rotated.columns.3=[1,1.35,2,1]
        moved.tick(now:time,dt:1.0/30,palm:palm,device:rotated,environment:.demoClear,trackingState:good)
        moved.confirmSeatReference();ready(moved);moved.requestDirectionComplete()
        let newStart=palm+[0.1,0.1,0.1]
        for _ in 0..<600 {
            if moved.phase == .measuring {break}
            tick(moved,newStart);if moved.phase == .calibrating{moved.confirmMovementStart()}
        }
        let fixed=moved.movementStartWorld!
        let delta=moved.currentRoute.roundTripPoint(0.5,hand:moved.hand)-moved.currentRoute.roundTripPoint(0,hand:moved.hand)
        let expected=fixed+moved.right*(delta.x*0.4)+SIMD3<Float>(0,delta.y*0.45,0)-moved.forward*(delta.z*0.4)
        check("demo-recaptured-yawed-start",simd_distance(fixed,newStart)<0.00001 && simd_distance(moved.demoPalmPosition(progress:0),fixed)<0.00001 && simd_distance(moved.demoPalmPosition(progress:0.5),expected)<0.00001,"new route start and frozen rotated axes drive the production demo")
        // A blocked sensor tick must break dwell even between the 0.09s legacy samples.
        let transient=make()
        for i in 0..<120 { tick(transient,palm+[Float(i)/120*0.22,0,0]) }
        for i in 0..<30 { tick(transient,palm+[Float(30-i)/30*0.22,0,0]) }
        while !transient.movementReturnInstruction.contains("잠깐") { tick(transient,palm) }
        for _ in 0..<9 { tick(transient,palm) }
        tick(transient,palm,environment:EnvironmentSnapshot(isRunning:true,surfaces:[]),dt:0.001)
        tick(transient,palm,dt:0.001)
        for _ in 0..<11 { tick(transient,palm) }
        check("brief-environment-loss-clears-dwell",transient.phase == .measuring,"one blocked tick between legacy samples must not carry previous dwell into completion")
        check("environment-diagnostic",missing.automaticCompletionDiagnostic?.blocker != nil,"diagnostic snapshot available without adding patient JSON fields")
        roundtrip(transient)
        check("brief-environment-loss-recovery",transient.currentRoute == .frontalArc,"a fresh observed round trip completes after the brief environment loss")
        let diagnostic=make()
        tick(diagnostic,palm,environment:EnvironmentSnapshot(isRunning:true,surfaces:[]))
        check("diagnostic-missing-environment",diagnostic.automaticCompletionDiagnostic?.blocker == "environmentUnobserved","missing planes are not reported as a hand tracking failure")
        var surface=matrix_identity_float4x4;surface.columns.3=SIMD4<Float>(palm,1)
        tick(diagnostic,palm,environment:EnvironmentSnapshot(isRunning:true,surfaces:[DetectedSurface(kind:"test",worldFromSurface:surface,width:1,depth:1)]))
        check("diagnostic-surface-conflict",diagnostic.automaticCompletionDiagnostic?.blocker == "environmentConflict","actual surface conflict distinguished from no observations")
        tick(diagnostic,nil)
        check("diagnostic-tracking-loss",diagnostic.automaticCompletionDiagnostic?.blocker == "handNotTracked","tracking loss distinguished from environment gating")
        tick(diagnostic,palm,headValid:false)
        check("diagnostic-head-loss",diagnostic.automaticCompletionDiagnostic?.blocker == "headUnavailable","head validity distinguished from hand availability")
        diagnostic.toggleUserPause();tick(diagnostic,palm)
        check("diagnostic-rest",diagnostic.automaticCompletionDiagnostic?.blocker == "userPaused","rest cannot contribute return dwell")
        diagnostic.toggleUserPause();tick(diagnostic,palm,dt:0.5)
        check("diagnostic-poll-gap",(diagnostic.automaticCompletionDiagnostic?.tickInterval ?? 0)>0.4,"unclamped sensor polling interval remains visible in diagnostics")
        // Each selected side independently completes three automatic movements.
        for side in ReachAffectedSide.allCases {
            let s=ReachSession(),store=ReachWorkspaceStore(root:output.appendingPathComponent("records-"+side.rawValue)),flow=ReachMeasurementCoordinator(session:s,store:store)
            flow.affectedSide=side;flow.begin(demo:true);s.spaceIsOpen=true
            let hand: AffectedHand = side == .left ? .left : .right
            check("selected-hand-\(side.rawValue)",s.hand == hand,"selected affected hand starts")
            for (index,route) in ReachRoute.allCases.enumerated() {
                ready(s)
                for i in 0..<450 {
                    if s.phase != .measuring {break}
                    tick(s,s.demoPalmPosition(progress:Float(min(Double(i)/30/12,1))))
                }
                check("auto-\(hand.rawValue)-\(route.rawValue)",s.hand == hand && s.routeObservations.last?.endReason == .automaticRoundTrip,"production automatic detector; no manual completion")
                try await flow.flush().get()
                let n=flow.movementSaveRequestCount,builds=await store.workspaceBuildCount
                check("storage-\(side.rawValue)-\(n)",n == index+1 && builds == (n==3 ? 1:0),"one checkpoint per prior movement; one final build")
            }
            let next=try await flow.completeArmOrSession().get()
            let healthy=flow.record!.arms.first { $0.hand != hand }!
            check("three-auto-final-\(side.rawValue)",!next && s.phase == .completed && flow.record?.isSynthetic == true && flow.result?.workflowStatus == "completed" && flow.storageState == .saved && flow.movementSaveRequestCount == 3,"three automatic reasons terminate and save selected side")
            check("healthy-unmeasured-\(side.rawValue)",healthy.workflowStatus == "notStarted" && healthy.observations.isEmpty && healthy.report == nil && flow.result?.arm(healthy.hand)?.workspace == nil,"healthy hand has no fabricated evidence or completion")
        }
        try JSONEncoder().encode(rows).write(to:output.appendingPathComponent("automatic-cases.json"))
        print("AUTOMATIC CHECKS: \(rows.count), FAILURES: \(rows.filter{$0.status == "FAIL"}.count)")
        if rows.contains(where:{$0.status == "FAIL"}){exit(1)}
    }
}
