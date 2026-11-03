import Foundation
import AVFoundation
import simd

// Separate QA target only. Real ContentView and session/store, synthetic input and disk faults.
extension PreviewDriver {
    @MainActor func runWindowUICases() async {
        var checks: [String] = []
        var layouts: [String: [String: [Double]]] = [:]
        func require(_ condition: Bool, _ name: String) throws {
            if !condition { throw NSError(domain:"ReachWindowQA",code:1,userInfo:[NSLocalizedDescriptionKey:name]) }
            checks.append(name)
        }
        func snapshot(_ name: String) async throws {
            note("UI CASE: " + name)
            try await Task.sleep(for:.milliseconds(700))
            layouts[name] = PreviewLayoutProbe.json
            try JSONSerialization.data(withJSONObject: layouts, options: [.prettyPrinted,.sortedKeys]).write(to:folder.appendingPathComponent("ui-layout.json"),options:.atomic)
            try Data(name.utf8).write(to:folder.appendingPathComponent("ui-case.txt"),options:.atomic)
            for _ in 0..<300 {
                if (try? String(contentsOf:folder.appendingPathComponent("ui-ack.txt"),encoding:.utf8)) == name { return }
                try await Task.sleep(for:.milliseconds(50))
            }
            throw NSError(domain:"ReachWindowQA",code:2,userInfo:[NSLocalizedDescriptionKey:"Screenshot acknowledgement timeout: " + name])
        }
        var time = 1000.0
        let palm = SIMD3<Float>(-0.12,1.1,-0.45)
        var head=matrix_identity_float4x4;head.columns.3=[0,1.35,0,1]
        let good=HandTrackingState(providerRunning:true,handTracked:true,skeletonAvailable:true,wristTracked:true,middleFingerKnuckleTracked:true)
        func tick(_ p: SIMD3<Float>?) {
            time += 1.0/30
            session.tick(now:time,dt:1.0/30,palm:p,device:head,environment:.demoClear,
                trackingState:p == nil ? HandTrackingState(providerRunning:true,handTracked:false):good)
        }
        func waitForInstruction() async throws {
            for _ in 0..<240 {
                if session.canConfirmMovementStart { return }
                try await Task.sleep(for:.milliseconds(50))
            }
            throw NSError(domain:"ReachWindowQA",code:5,userInfo:[NSLocalizedDescriptionKey:"Instruction did not finish"])
        }
        func ready() throws {
            for _ in 0..<600 {
                if session.phase == .measuring { return }
                tick(palm)
                if session.phase == .positioning { session.confirmSeatReference() }
                if session.phase == .calibrating { session.confirmMovementStart() }
            }
            throw NSError(domain:"ReachWindowQA",code:3,userInfo:[NSLocalizedDescriptionKey:"Preparation did not finish"])
        }
        do {
            // Exercise the actual AVFoundation presentation object for all six bundled clips.
            for hand in AffectedHand.allCases {
                for (plane,start) in [("horizontal",0.0),("frontal",0.0),("sagittal",0.0)] {
                    let media=InstructionVideoPlayback()
                    let url=Bundle.main.url(forResource:plane+"-"+hand.rawValue,withExtension:"mp4",subdirectory:"ReachInstructionVideos")
                    let track = try await AVURLAsset(url: url!).loadTracks(withMediaType: .video).first!
                    let nativeSize = try await track.load(.naturalSize)
                    try require(abs(nativeSize.width/nativeSize.height-ReachMovementLayout.aspect)<0.001,"native-video-aspect-\(plane)-\(hand.rawValue)")
                    var starts = 0, completions = 0
                    media.onEvent = { event in
                        switch event {
                        case .started: starts += 1
                        case .completed: completions += 1
                        case .failed: break
                        }
                        return true
                    }
                    media.load(url:url,previewStart:start,showsStillFrame:false,paused:false)
                    for _ in 0..<120 {
                        if media.ready && media.poster != nil && media.player.currentTime().seconds > start+0.15 { break }
                        try await Task.sleep(for:.milliseconds(50))
                    }
                    try require(media.ready && media.poster != nil && !media.videoFailed,"media-ready-\(plane)-\(hand.rawValue)")
                    try require(abs((media.posterActualTime ?? .infinity)-start)<0.08,"poster-time-\(plane)-\(hand.rawValue)")
                    let before=media.player.currentTime().seconds
                    try await Task.sleep(for:.milliseconds(250))
                    try require(media.player.currentTime().seconds > before+0.05,"preview-playing-\(plane)-\(hand.rawValue)")
                    media.synchronize(showsStillFrame:true,paused:false)
                    let frozen=media.player.currentTime().seconds
                    try await Task.sleep(for:.milliseconds(250))
                    try require(media.player.rate == 0 && abs(media.player.currentTime().seconds-frozen)<0.05,"measurement-frozen-\(plane)-\(hand.rawValue)")
                    media.synchronize(showsStillFrame:false,paused:true)
                    try require(media.player.rate == 0,"rest-paused-\(plane)-\(hand.rawValue)")
                    media.synchronize(showsStillFrame:false,paused:false)
                    for _ in 0..<240 { if media.didPresentOnce { break };try await Task.sleep(for:.milliseconds(50)) }
                    try require(media.didPresentOnce,"instruction-presented-\(plane)-\(hand.rawValue)")
                    for _ in 0..<60 {
                        if media.player.rate > 0 && media.player.currentTime().seconds > 0.1 && media.player.currentTime().seconds < 2 { break }
                        try await Task.sleep(for:.milliseconds(50))
                    }
                    try require(media.player.rate > 0 && media.player.currentTime().seconds < 2,"instruction-loops-from-start-\(plane)-\(hand.rawValue)")
                    // A second real end must keep the same token and readiness event.
                    let token = media.generation
                    let duration = try await media.player.currentItem!.asset.load(.duration)
                    await media.player.seek(to: duration - CMTime(seconds:0.2,preferredTimescale:600), toleranceBefore:.zero,toleranceAfter:.zero)
                    try await Task.sleep(for:.milliseconds(700))
                    try require(media.player.rate > 0 && media.player.currentTime().seconds < 2 && media.generation == token && starts == 1 && completions == 1,"loop-does-not-reset-session-\(plane)-\(hand.rawValue)")
                    media.synchronize(showsStillFrame:false,paused:true)
                    let rested = media.player.currentTime().seconds
                    try await Task.sleep(for:.milliseconds(150))
                    try require(media.player.rate == 0 && abs(media.player.currentTime().seconds-rested)<0.05,"loop-rest-pauses-\(plane)-\(hand.rawValue)")
                    media.synchronize(showsStillFrame:false,paused:false)
                    try await Task.sleep(for:.milliseconds(150))
                    try require(media.player.rate > 0,"loop-rest-resumes-\(plane)-\(hand.rawValue)")
                    media.synchronize(showsStillFrame:true,paused:false)
                    NotificationCenter.default.post(name:.AVPlayerItemDidPlayToEndTime,object:media.player.currentItem)
                    try await Task.sleep(for:.milliseconds(150))
                    try require(media.player.rate == 0 && completions == 1,"measurement-end-cannot-restart-\(plane)-\(hand.rawValue)")
                    media.stop();try require(media.player.currentItem == nil,"media-released-\(plane)-\(hand.rawValue)")
                }
            }
            let replaySession=ReachSession();replaySession.prepare(demo:false)
            func replayTick() {
                time += 1.0/30
                replaySession.tick(now:time,dt:1.0/30,palm:palm,device:head,environment:.demoClear,trackingState:good)
                if replaySession.phase == .positioning {replaySession.confirmSeatReference()}
            }
            for _ in 0..<600 {if replaySession.phase == .calibrating{break};replayTick()}
            let replayID=replaySession.instructionID, media=InstructionVideoPlayback()
            media.onEvent = { replaySession.handleInstructionPlayback($0,id:replayID) }
            let replayURL=Bundle.main.url(forResource:"horizontal-left",withExtension:"mp4",subdirectory:"ReachInstructionVideos")
            media.load(url:replayURL,previewStart:0,showsStillFrame:false,paused:false)
            let firstToken=media.generation, oldItem=media.player.currentItem!
            media.replay();let secondToken=media.generation
            for _ in 0..<90 {replayTick()}
            try require(firstToken != secondToken && replaySession.movementStartWorld == nil && !replaySession.canConfirmMovementStart,"actual-replay-before-completion-blocks")
            NotificationCenter.default.post(name:.AVPlayerItemDidPlayToEndTime,object:oldItem)
            try await Task.sleep(for:.milliseconds(100))
            try require(!media.didPresentOnce && !replaySession.instructionReady,"old-item-end-notification-ignored")
            for _ in 0..<160 {if media.didPresentOnce{break};try await Task.sleep(for:.milliseconds(50))}
            try require(media.didPresentOnce && replaySession.instructionReady,"actual-replay-completion-unlocks")
            media.replay();for _ in 0..<90{replayTick()}
            try require(!replaySession.instructionReady && replaySession.movementStartWorld == nil,"actual-replay-after-completion-blocks")
            for _ in 0..<160 {if media.didPresentOnce{break};try await Task.sleep(for:.milliseconds(50))}
            for _ in 0..<25 {replayTick()}
            try require(replaySession.phase == .movementPreview,"actual-replay-fixed-start-fixture")
            media.synchronize(showsStillFrame:true,paused:false)
            media.replay(allowStillFrame:true);for _ in 0..<120{replayTick()}
            try require(replaySession.phase == .calibrating && replaySession.movementStartWorld == nil && !replaySession.canConfirmMovementStart,"actual-replay-from-still-blocks")
            for _ in 0..<120 {if media.ready && media.player.currentTime().seconds>0.15{break};try await Task.sleep(for:.milliseconds(50))}
            // Stop the real playback clock without setting the deliberate-rest flag.
            // This deterministically exercises the production stalled-playback watchdog.
            media.player.pause()
            for _ in 0..<190 {if media.videoFailed{break};try await Task.sleep(for:.milliseconds(50))}
            try require(media.videoFailed && !replaySession.instructionReady,"actual-stall-switches-to-fresh-text")
            for _ in 0..<80{replayTick()}
            try require(replaySession.phase == .calibrating && !replaySession.instructionReady && replaySession.movementStartWorld == nil,"actual-stall-preserves-reading-time")
            for _ in 0..<150{replayTick()}
            let measuredCount=replaySession.rawObservations.count
            let lateMedia=InstructionVideoPlayback()
            lateMedia.onEvent = {replaySession.handleInstructionPlayback($0,id:replayID)}
            lateMedia.load(url:replayURL,previewStart:0,showsStillFrame:false,paused:false)
            try require(replaySession.phase == .measuring && replaySession.rawObservations.count == measuredCount && lateMedia.player.currentItem == nil,"actual-media-start-rejected-after-measurement")
            media.stop()
            let missing=InstructionVideoPlayback();missing.load(url:nil,previewStart:0,showsStillFrame:false,paused:false)
            try require(missing.videoFailed && missing.posterFailed,"missing-media-fallback")
            let corrupt=InstructionVideoPlayback()
            let invalid=folder.appendingPathComponent("invalid-video.mp4");try Data("not a video".utf8).write(to:invalid)
            corrupt.load(url:invalid,previewStart:0,showsStillFrame:false,paused:false)
            for _ in 0..<100 { if corrupt.videoFailed && corrupt.posterFailed { break };try await Task.sleep(for:.milliseconds(50)) }
            try require(corrupt.videoFailed && corrupt.posterFailed,"invalid-media-fallback");corrupt.stop()
            try await snapshot("welcome")
            session.phase = .setup;try await snapshot("affected-side")
            measurement.begin(demo:true);session.spaceIsOpen=true;session.previewResetClock(time)
            tick(palm);try await snapshot("head-reference")
            session.confirmSeatReference();try await snapshot("left-hand-check")
            for _ in 0..<600 { if session.phase == .calibrating { break };tick(palm) }
            try require(session.phase == .calibrating && session.hand == .left,"left-first-guidance")
            try await snapshot("left-horizontal-guide")
            missingMedia=true;try await snapshot("video-failure")
            try require(!session.canConfirmMovementStart,"video-error-text-reading-blocks-ready")
            for _ in 0..<95 { tick(palm) }
            try require(session.canConfirmMovementStart,"video-error-does-not-block-ready")
            missingMedia=false
            // Restoring live media starts a fresh presentation in preparation too.
            // Yield to SwiftUI's onChange before waiting on the new readiness gate.
            try await Task.sleep(for:.milliseconds(150))
            try await waitForInstruction()
            session.confirmMovementStart()
            try await snapshot("left-horizontal-preparing")
            try ready()
            try await snapshot("left-horizontal-measuring")
            let visualRaw=try JSONEncoder().encode(session.rawObservations)
            let feedback = ReachVisualizationState.shared.frame(session:session)
            try require(feedback.showTrail && !feedback.hasPalm,"measured-trail-visible")
            try await snapshot("measured-trail")
            let unchangedVisualRaw=try JSONEncoder().encode(session.rawObservations)
            try require(unchangedVisualRaw==visualRaw && session.phase == .measuring,"trail-render-preserves-session")

            for _ in 0..<40 { tick(nil) }
            try require(session.showHandRecovery && session.phase == .measuring,"tracking-loss-retains-task")
            try await snapshot("tracking-loss")
            for _ in 0..<30 { tick(palm) };session.toggleUserPause()
            let count=session.rawObservations.count;for _ in 0..<60 { tick(palm) }
            try require(count == session.rawObservations.count && session.isUserPaused,"rest-excludes-raw")
            try await snapshot("rest")
            session.toggleUserPause();tick(palm)
            session.requestDirectionComplete();try await measurement.flush().get()
            try require(session.currentRoute == .frontalArc && measurement.movementSaveRequestCount == 1,"manual-completion-one-callback")
            try await snapshot("manual-next-guide")
            for hand in [session.hand] {
                try require(session.hand == hand,"hand-order-\(hand.rawValue)")
                let start = hand == .left ? 1:0
                for index in start..<3 {
                    for _ in 0..<600 { if session.phase == .calibrating { break };tick(palm) }
                    let plane = ["horizontal","frontal","sagittal"][index]
                    let prefix = hand.rawValue+"-"+plane
                    try await snapshot(prefix+"-guide")
                    try await waitForInstruction()
                    session.confirmMovementStart();try await snapshot(prefix+"-preparing")
                    try ready();tick(palm);try await snapshot(prefix+"-measuring")
                    if index == 2 { disk.set(fails:true) }
                    session.requestDirectionComplete()
                    if index != 2 { try await measurement.flush().get() }
                }
                let outcome=await measurement.completeArmOrSession()
                if case .success = outcome { try require(false,"final-failure-not-swallowed") }
            }
            try require(measurement.canRetrySave && measurement.hasUnsavedData && measurement.result == nil,"final-save-failure-retained")
            let attempt=measurement.record!.attemptID
            let rawCount=measurement.record!.arms.reduce(0) { $0+$1.observations.count }
            try await snapshot("save-failure")
            disk.set(fails:false,delay:3)
            let retry=Task { await measurement.retrySave() }
            try await Task.sleep(for:.milliseconds(50))
            try require(measurement.storageState == .saving,"retry-saving-state")
            try await snapshot("retry-saving")
            try await retry.value.get()
            try require(measurement.storageState == .saved && !measurement.hasUnsavedData,"retry-success-state")
            try require(measurement.record!.attemptID == attempt && measurement.record!.arms.reduce(0) { $0+$1.observations.count } == rawCount,"retry-preserves-raw")
            let builds=await store.workspaceBuildCount
            try require(builds == 1,"retry-no-extra-workspace-build")
            try await snapshot("retry-success")
            // A separate right affected attempt preserves all six media/layout checks.
            let previousAttempt = measurement.record!.attemptID
            measurement.affectedSide = .right;measurement.begin(demo:true)
            session.spaceIsOpen=true;session.previewResetClock(time)
            try require(session.hand == .right && measurement.record!.attemptID != previousAttempt && session.rawObservations.isEmpty,"independent-right-attempt")
            tick(palm);session.confirmSeatReference();try await snapshot("right-hand-check")
            for plane in ["horizontal","frontal","sagittal"] {
                for _ in 0..<600 { if session.phase == .calibrating { break };tick(palm) }
                let prefix="right-"+plane
                try await snapshot(prefix+"-guide");try await waitForInstruction()
                session.confirmMovementStart();try await snapshot(prefix+"-preparing")
                try ready();tick(palm);try await snapshot(prefix+"-measuring")
                session.requestDirectionComplete();try await measurement.flush().get()
            }
            let rightNext=try await measurement.completeArmOrSession().get()
            try require(!rightNext && measurement.storageState == .saved && measurement.record!.arms[0].report == nil,"right-only-final")
            for hand in AffectedHand.allCases {
                for plane in ["horizontal","frontal","sagittal"] {
                    let prefix=hand.rawValue+"-"+plane
                    let guide=layouts[prefix+"-guide"]!, preparation=layouts[prefix+"-preparing"]!, measuring=layouts[prefix+"-measuring"]!
                    for key in ["reach.media","reach.movement-heading","reach.movement-status","reach.movement-actions"] {
                        let base=guide[key]!
                        try require(zip(base,preparation[key]!).allSatisfy { abs($0-$1)<1 } && zip(base,measuring[key]!).allSatisfy { abs($0-$1)<1 },"fixed-layout-\(prefix)-\(key)")
                    }
                    let media=measuring["reach.media"]!, window=measuring["reach.window"]!, actions=measuring["reach.movement-actions"]!, pause=measuring["reach.pause"]!
                    try require(abs(media[2]/media[3]-ReachMovementLayout.aspect)<0.001 && media[3]>330,"large-uncropped-media-\(prefix)")
                    try require(media[1]+media[3]<=actions[1] && pause[3]>=44 && actions[1]+actions[3]<=750,"visible-pause-actions-\(prefix)")
                    try require(abs(window[2]-880)<1,"production-window-width-\(prefix)")
                }
            }
            try JSONSerialization.data(withJSONObject:["status":"PASS","checks":checks,"simulated":true,"deviceTested":false],options:[.prettyPrinted,.sortedKeys]).write(to:folder.appendingPathComponent("ui-result.json"),options:.atomic)
        } catch {
            note("UI QA FAIL: \(error)")
            try? JSONSerialization.data(withJSONObject:["status":"FAIL","error":String(describing:error),"checks":checks],options:[.prettyPrinted,.sortedKeys]).write(to:folder.appendingPathComponent("ui-result.json"),options:.atomic)
        }
    }
}
