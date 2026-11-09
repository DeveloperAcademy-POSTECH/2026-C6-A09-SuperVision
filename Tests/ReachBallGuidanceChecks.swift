import Foundation
import simd

@main struct ReachBallGuidanceChecks {
    @MainActor static func main() async throws {
        var count=0
        func check(_ ok:Bool,_ name:String) { precondition(ok,name);count+=1;print("PASS \(name)") }
        let headFixed = ReachBallPathConfiguration.headFixed
        check(headFixed.duration == 16 && headFixed.startDelay == 0, "head-fixed 7.5 + 1 + 7.5 second timing")
        for (stage, route) in ReachRoute.allCases.enumerated() {
            for hand in AffectedHand.allCases {
                func position(_ seconds: Double) -> SIMD3<Float> {
                    headFixed.position(route: route, hand: hand, progress: seconds / headFixed.duration)
                }
                let start = position(0), end = position(7.5)
                check(simd_distance(start, position(16)) < 0.00001, "head-fixed route returns to its start")
                check(simd_distance(end, position(8)) < 0.00001 && simd_distance(end, position(8.5)) < 0.00001 &&
                      simd_distance(end, position(7.25)) > 0.0001 && simd_distance(end, position(8.75)) > 0.0001,
                      "endpoint is held exactly between seconds 7.5 and 8.5")
                let origin = stage == 0 ? headFixed.center : headFixed.position(route: ReachRoute.allCases[stage - 1], hand: hand, progress: 1)
                check(headFixed.approachPosition(route: route, hand: hand, progress: 0) == origin &&
                      headFixed.approachPosition(route: route, hand: hand, progress: 1) == start, "initial approach meets route")
                switch route {
                case .horizontalSweep:
                    let yaw = atan2(start.x, -start.z) * 180 / .pi
                    check(abs(yaw - hand.sign * 60) < 0.001 && abs(start.x + end.x) < 0.00001 && start.z == end.z,
                          "120 degree mirrored sweep stays in front")
                    check(start.y == -0.10 && position(3.75).y == start.y && abs(position(3.75).z + 0.8) < 0.00001,
                          "horizontal guide remains 10 cm below the head")
                case .frontalArc:
                    func coronalAngle(_ point: SIMD3<Float>) -> Float {
                        atan2(point.y - (0.63 - headFixed.radius), point.x * hand.sign) * 180 / .pi
                    }
                    check(abs(coronalAngle(start) - 10) < 0.001 && abs(coronalAngle(end) - 170) < 0.001 &&
                          abs(coronalAngle(position(3.75)) - 90) < 0.001, "160 degree frontal arc is centered overhead on both hands")
                    check(start.x * hand.sign > 0 && end.x * hand.sign < 0 && simd_distance(position(3.75), [0, 0.63, -0.25]) < 0.00001 &&
                          start.z == position(3.75).z, "frontal guide passes up and across")
                case .sagittalArc:
                    func pitch(_ point: SIMD3<Float>) -> Float { atan2(point.y, -point.z) * 180 / .pi }
                    check(abs(start.y + 0.30) < 0.00001 && abs(end.y - 0.63) < 0.0001,
                          "sagittal guide rises from 30 cm below to 63 cm above the initial head")
                    check(abs(start.z + 0.65) < 0.00001 && abs(end.z + 0.25) < 0.0001,
                          "sagittal guide begins 65 cm forward and peaks 25 cm in front of the head")
                    check(abs(pitch(start) + 24.77514) < 0.001 && abs(pitch(end) - 68.35556) < 0.001,
                          "sagittal side-view pitch reaches 68.36 degrees")
                    var previous = start
                    for i in 1...75 {
                        let seconds = Double(i) / 10
                        let point = position(seconds)
                        check(point.x == hand.sign * 0.20 && point.z < 0 && point.y >= previous.y &&
                              pitch(point) >= pitch(previous) && simd_distance(point, position(16 - seconds)) < 0.00001,
                              "sagittal guide rises monotonically and retraces the same planar arc")
                        previous = point
                    }
                default: preconditionFailure("unexpected active route")
                }
            }
        }
        for route in ReachRoute.allCases {
            let config=ReachBallPathConfiguration.defaults(for:route)
            let start=config.position(route:route,hand:.right,progress:0), end=config.position(route:route,hand:.right,progress:0.5)
            check(simd_distance(start,config.position(route:route,hand:.right,progress:1))<0.00001,"closed once \(route)")
            check(abs(simd_distance(start,end)-2*config.radius)<0.00001,"fixed conservative diameter \(route)")
            for i in 0...20 {
                let t=Double(i)/20, a=config.position(route:route,hand:.left,progress:t), b=config.position(route:route,hand:.right,progress:t)
                precondition(simd_distance(a,[-b.x,b.y,b.z])<0.00001)
            }
            check(true,"left/right reflection \(route)")
            switch route {
            case .horizontalSweep: check(end.x<start.x && abs(end.y-start.y)<0.00001,"horizontal plane and direction")
            case .frontalArc: check(config.position(route:route,hand:.right,progress:0.25).y>start.y && abs(end.z-start.z)<0.00001,"frontal upper arc")
            default: check(end.y>start.y && config.position(route:route,hand:.right,progress:0.25).z<start.z,"sagittal low forward up")
            }
            var slow=ReachBallGuidance(), fast=ReachBallGuidance()
            for i in 0...150 { slow.update(now:Double(i)/30,advancing:true,configuration:config) }
            for i in 0...600 { fast.update(now:Double(i)/120,advancing:true,configuration:config) }
            check(abs(slow.progress-fast.progress)<0.0000001,"monotonic time frame-rate independent \(route)")
            check(abs(slow.progress-((5-config.startDelay)/Double(2 * Float.pi * config.radius/config.speed)))<0.000001,"arc length gives fixed speed \(route)")
            let held=slow.progress
            for i in 151...240 { slow.update(now:Double(i)/30,advancing:false,configuration:config) }
            check(slow.progress==held && slow.state == .paused,"pause freezes position \(route)")
            slow.update(now:8.1,advancing:true,configuration:config)
            check(slow.progress==held,"recovery interval not charged")
            slow.update(now:8.2,advancing:true,configuration:config)
            check(slow.progress>held,"resume existing progress")
            let beforeGap=slow.progress;slow.update(now:10,advancing:true,configuration:config)
            check(slow.progress==beforeGap,"scheduler gap does not teleport")
            for i in 1...900 { slow.update(now:10+Double(i)/30,advancing:true,configuration:config) }
            check(slow.state == .finished && slow.progress==1,"one trip parks at start \(route)")
            slow.reset();check(slow.progress==0 && slow.state == .waiting,"reset \(route)")
        }
        let root=URL(fileURLWithPath:CommandLine.arguments[1]);let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
        for side in ReachAffectedSide.allCases {
            var time=100.0;var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
            let palm=SIMD3<Float>(side == .left ? -0.12:0.12,1.1,-0.45)
            let session=ReachSession(), store=ReachWorkspaceStore(root:root.appendingPathComponent(side.rawValue))
            let flow=ReachMeasurementCoordinator(session:session,store:store);flow.affectedSide=side;session.usesBallGuidance=true
            flow.begin(demo:false);session.spaceIsOpen=true
            func tick(_ p:SIMD3<Float>?,source:Double?=nil) { time+=1.0/30;session.tick(now:time,dt:1.0/30,palm:p,device:head,environment:.demoClear,trackingState:p == nil ? HandTrackingState(handTracked:false):good,sourceTime:source) }
            func frames(_ n:Int,_ p:SIMD3<Float>?) { for _ in 0..<n { tick(p) } }
            session.startFirstMovement();check(session.phase == .positioning,"early button rejected")
            for _ in 0..<600 { tick(palm);if session.phase == .positioning {session.confirmSeatReference()};if session.phase == .calibrating && !session.instructionReady {session.instructionPresented(id:session.instructionID)};if session.canStartFirstMovement {break} }
            check(session.canStartFirstMovement && session.phase == .movementPreview && session.rawObservations.isEmpty,"first waits for button after original gates \(side)")
            frames(60,palm);check(session.phase == .movementPreview && session.ballGuidance.progress==0,"ready pose alone cannot begin first or move ball")
            tick(nil);session.startFirstMovement();check(session.phase == .movementPreview,"tracking loss invalidates start button")
            for _ in 0..<150 {tick(palm);if session.canStartFirstMovement {break}}
            session.startFirstMovement();check(session.phase == .measuring && session.rawObservations.isEmpty,"button starts recording and guide together")
            frames(45,palm);let progress=session.ballGuidance.progress
            check(progress>0,"guide begins after configured delay")
            check(session.rawObservations.filter { $0.inclusion == "observed" }.allSatisfy { $0.position.map { simd_distance($0.vector,session.localPosition(palm))<0.00001 } == true },"moving ball never enters stationary hand raw data")
            let view=ReachVisualizationState(), beforeRaw=try ReachWorkspaceIO.encoder().encode(session.rawObservations)
            let display=view.frame(session:session)
            if CommandLine.arguments.count>2 {
                let folder=URL(fileURLWithPath:CommandLine.arguments[2]);try FileManager.default.createDirectory(at:folder,withIntermediateDirectories:true)
                try JSONEncoder().encode(display).write(to:folder.appendingPathComponent("display.json"))
            }
            check(display.hasGuidanceBall && display.hasPalm && display.guidanceBall != display.palm,"actual palm separate from autonomous ball")
            check(try ReachWorkspaceIO.encoder().encode(session.rawObservations)==beforeRaw,"render does not alter observations")
            frames(15,nil);let gap=session.ballGuidance.progress
            check(gap==progress && !view.frame(session:session).hasPalm,"loss freezes ball and hides actual palm")
            frames(15,palm);check(session.ballGuidance.progress>gap,"tracking recovery resumes existing guide")
            let strokes=Set(view.frame(session:session).trailSegments)
            check(strokes.count>1,"dotted trace never connects missing observations")
            session.toggleUserPause();let paused=session.ballGuidance.progress, rawCount=session.rawObservations.count
            frames(60,palm);check(session.ballGuidance.progress==paused && session.rawObservations.count==rawCount,"intentional rest freezes guide and actual recording")
            session.toggleUserPause();frames(30,palm)
            let beforeStale=session.ballGuidance.progress
            for _ in 0..<10 {tick(palm,source:time-1)}
            check(session.ballGuidance.progress==beforeStale,"stale hand source freezes guide")
            frames(650,palm)
            check(session.ballGuidance.state == .finished && session.phase == .measuring && session.routeIndex==0,"guide finish is not actual measurement completion")
            check(flow.movementSaveRequestCount==0 && flow.result==nil,"guide finish cannot save a movement/result")
            for route in ReachRoute.allCases {
                if route != .horizontalSweep {
                    check(session.currentRoute==route && session.phase == .calibrating && session.ballGuidance.progress==0,"actual completion resets guide and selects next \(route)")
                    check(view.frame(session:session).trail.isEmpty,"movement transition clears dotted trace")
                    frames(120,palm);check(session.phase == .calibrating && session.ballGuidance.progress==0,"next waits at start until instruction gate")
                    session.instructionPresented(id:session.instructionID)
                    for _ in 0..<200 {tick(palm);if session.phase == .measuring {break}}
                    check(session.phase == .measuring,"next starts automatically after unchanged readiness \(route)")
                }
                let actualStart=session.movementStartWorld!, first=route.roundTripPoint(0,hand:session.hand)
                for i in 0..<240 {
                    if session.phase != .measuring {break}
                    let t=Float(min(Double(i)/30/6,1))
                    tick(actualStart+(route.roundTripPoint(t,hand:session.hand)-first)*0.25)
                }
                check(session.routeObservations.last?.endReason == .automaticRoundTrip,"actual hand unchanged detector completes \(route)")
                try await flow.flush().get()
                // Move away only after the previous real motion has finished.
            }
            _=try await flow.completeArmOrSession().get()
            check(flow.result?.workflowStatus == "completed" && flow.movementSaveRequestCount==3,"selected-side final calculation/storage \(side)")
            check(flow.record!.arms.filter { $0.hand.rawValue != side.rawValue }.allSatisfy { $0.observations.isEmpty && $0.report==nil },"unaffected side never fabricated")
            check(flow.result?.modeledReach==nil && flow.record?.forwardReach==nil,"#73 model remains independent")
            session.recalibrateSeat();check(session.ballGuidance.progress==0 && view.frame(session:session).trail.isEmpty,"recalibration clears guide and trail")
        }
        print("BALL GUIDANCE CHECKS: \(count), FAILURES: 0")
    }
}
