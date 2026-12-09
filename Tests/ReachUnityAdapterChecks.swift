import Foundation
import QuartzCore
import UnityFramework
import simd

@main struct AdapterChecks {
    @MainActor static func main() async throws {
        let firstPresentation = ReachUnityTransport.beginPresentation()
        precondition(!ReachUnityTransport.presentationIsReady(firstPresentation))
        rcReachPresentationReady(firstPresentation + 1)
        precondition(!ReachUnityTransport.presentationIsReady(firstPresentation), "Unknown acknowledgements must not hide the introduction")
        rcReachPresentationReady(firstPresentation)
        precondition(ReachUnityTransport.presentationIsReady(firstPresentation))
        rcReachPresentationReady(firstPresentation)
        precondition(ReachUnityTransport.presentationIsReady(firstPresentation), "Duplicate acknowledgement is idempotent")
        let nextPresentation = ReachUnityTransport.beginPresentation()
        rcReachPresentationReady(firstPresentation)
        precondition(!ReachUnityTransport.presentationIsReady(firstPresentation))
        precondition(!ReachUnityTransport.presentationIsReady(nextPresentation), "A prior attempt cannot dismiss the new introduction")
        rcReachPresentationReady(nextPresentation)
        precondition(ReachUnityTransport.presentationIsReady(nextPresentation))
        precondition(!ReachUnityTransport.presentationIsReady(0))
        print("PASS: presentation handoff waits for matching Unity acknowledgement; stale, unknown and duplicate signals")
        let matrix: [Float] = [1,0,0,0, 0,1,0,0, 0,0,1,0, 0,1.35,0,1]
        func hand(_ tracked: Bool, _ wrist: Bool, _ knuckle: Bool, skeleton: Bool = true, age: Float = 0, count: Int = 3, timestamp: Double = 100) -> [String:Any] {
            ["sourceAge":age,"sourceTime":timestamp-Double(age),"trackedKnuckleCount":count,"trackedPalmCenter":["x":0.1,"y":1.24,"z":-0.5],"tracked":tracked,"skeletonKnown":true,"skeletonAvailable":tracked && skeleton,"wristValid":wrist,"knuckleValid":knuckle,
             "wrist":["x":0.1,"y":1.2,"z":-0.5],"knuckle":["x":0.1,"y":1.28,"z":-0.5]]
        }
        func publish(wrist: Bool = true, knuckle: Bool = true, world: Int = 1, head: Bool = true, skeleton: Bool = true, age: Float = 0, provider: Bool = true, count: Int = 3, reference: [String:Double]? = nil, defaultPalm: [String:Double]? = nil) throws {
            var right = hand(true,wrist,knuckle,skeleton:skeleton,age:age,count:count,timestamp:CACurrentMediaTime())
            right["defaultComparisonPalmValid"] = defaultPalm != nil
            right["defaultComparisonPalm"] = defaultPalm
            if let reference { right["wristReferencedPalmCenter"] = reference; right["wristReferencedPalmValid"] = true }
            let payload: [String:Any] = ["immersiveReady":true,"providerRunning":provider,"headValid":head,"head":matrix,
                "right":right,"left":hand(false,false,false),"planesRunning":true,
                "planes":[["id":"0000000000000001-0000000000000002","kind":"바닥","matrix":matrix,"width":2,"depth":3]],
                "handPermission":1,"worldPermission":world,"error":""]
            let bytes = try JSONSerialization.data(withJSONObject:payload)
            String(decoding:bytes,as:UTF8.self).withCString { rcReachPublishSensors($0) }
        }
        let dualPayload: [String:Any] = ["immersiveReady":true,"providerRunning":true,"headValid":true,"head":matrix,
            "right":hand(true,true,true),"left":hand(true,true,true),"planesRunning":true,"planes":[],"handPermission":1,"worldPermission":1,"error":""]
        let dual = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:dualPayload))
        let dualTime = 100.0
        let both = HandTrackingService.observations(frame:dual,received:dualTime,now:dualTime)
        precondition(AffectedHand.allCases.allSatisfy { both[$0]?.isValid(now:dualTime,maximumAge:0.25) == true })
        precondition(simd_distance(both[.left]!.position!,[0.1,1.24,-0.5])<0.00001)
        var changed = dualPayload; changed["left"] = hand(true,false,true,count:1)
        let missingLeft = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:changed))
        let split = HandTrackingService.observations(frame:missingLeft,received:dualTime,now:dualTime)
        precondition(split[.left]?.isValid(now:dualTime,maximumAge:0.25) == true && split[.right]?.isValid(now:dualTime,maximumAge:0.25) == true)
        changed = dualPayload; changed["right"] = hand(true,true,true,age:1)
        let staleRight = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:changed))
        let stale = HandTrackingService.observations(frame:staleRight,received:dualTime,now:dualTime)
        precondition(stale[.left]?.isValid(now:dualTime,maximumAge:0.25) == true && stale[.right]?.isValid(now:dualTime,maximumAge:0.25) == false)
        changed = dualPayload; changed["headValid"] = false
        let noHead = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:changed))
        precondition(HandTrackingService.observations(frame:noHead,received:dualTime,now:dualTime).values.allSatisfy { !$0.isValid(now:dualTime,maximumAge:0.25) })
        changed = dualPayload; changed["immersiveReady"] = false
        let noSpace = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:changed))
        precondition(HandTrackingService.observations(frame:noSpace,received:dualTime,now:dualTime).isEmpty)
        precondition(HandTrackingService.observations(frame:dual,received:dualTime+0.01,now:dualTime).isEmpty)
        print("PASS: both hands share the existing provider; independent wrist/stale loss, head/space gates, midpoint and source times")
        // Deterministic source and estimate timing independent of transport latency.
        var resolver = ReachMeasurementHandResolver()
        let wrist: SIMD3<Float> = [0.1,1.2,-0.5], knuckle: SIMD3<Float> = [0.1,1.28,-0.5]
        let first = resolver.resolve(wrist:wrist,knuckle:nil,time:1)!
        precondition(first.source == "wrist" && !first.estimated && first.position == wrist)
        precondition(resolver.resolve(wrist:nil,knuckle:knuckle,time:1.01) == nil,"No fabricated offset without both-joint calibration")
        _ = resolver.resolve(wrist:wrist,knuckle:knuckle,time:1.02)
        let bridge = resolver.resolve(wrist:nil,knuckle:knuckle+[0.02,0,0],time:1.1)!
        precondition(bridge.estimated && bridge.source == "wrist" && simd_distance(bridge.position,wrist+[0.02,0,0])<0.00001)
        precondition(resolver.resolve(wrist:nil,knuckle:knuckle,time:1.3) == nil,"Estimate expires at 0.25 seconds after real calibration")
        precondition(resolver.resolve(wrist:nil,knuckle:nil,time:1.31) == nil,"No hand means no extrapolated coordinate")
        let longPrimary = resolver.resolve(wrist:wrist,knuckle:nil,time:20)!
        precondition(!longPrimary.estimated && longPrimary.position == wrist,"Measured primary needs no second joint at any duration")
        resolver.reset();let other = resolver.resolve(wrist:nil,knuckle:knuckle,time:30)!
        precondition(other.source == "middleFingerKnuckle" && !other.estimated)
        let restored = resolver.resolve(wrist:wrist,knuckle:knuckle,time:30.01)!
        precondition(restored.position == knuckle && restored.source == "middleFingerKnuckle","Recovery never switches the actual measurement reference")
        resolver.reset();precondition(resolver.resolve(wrist:[Float.nan,0,0],knuckle:nil,time:31)==nil)
        let realOnly = HandTrackingState(wristTracked:false,middleFingerKnuckleTracked:true,positionSource:"middleFingerKnuckle",positionEstimated:false)
        let estimated = HandTrackingState(wristTracked:false,middleFingerKnuckleTracked:true,positionSource:"wrist",positionEstimated:true)
        precondition(realOnly.hasKnownMeasurementPosition && !estimated.hasMeasurementPosition && !estimated.hasKnownMeasurementPosition)
        print("PASS: fixed-source resolver, no-calibration rejection, 0.25-second display-only fallback, stale fallback expiry and no source jumps")
        let tracker = HandTrackingService()
        try await tracker.start(hand:.right)
        precondition(rcReachReadControl()==3)
        try publish(); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.errorMessage==nil && tracker.deviceTransform != nil)
        precondition(simd_distance(tracker.latest!.palm,[0.1,1.24,-0.5])<0.00001)
        precondition(tracker.environmentSnapshot.hasObservation && tracker.environmentSnapshot.surfaces.count==1)
        let identifier=tracker.environmentSnapshot.surfaces[0].id
        tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(identifier==tracker.environmentSnapshot.surfaces[0].id)
        precondition(tracker.trackingState.skeletonAvailable==true)
        try publish(skeleton:false);tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest==nil && tracker.trackingState.skeletonAvailable==false)
        precondition(tracker.trackingState.wristTracked==nil && tracker.trackingState.middleFingerKnuckleTracked==nil)
        try publish(age:1);tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest == nil && tracker.trackingState.handTracked==true)
        // Only the tracked anchor and two of the three MCPs are required.
        try publish(wrist:false,knuckle:false,count:2); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest != nil && tracker.trackingState.hasKnownMeasurementPosition)
        precondition(tracker.trackingState.positionSource == "trackedPalmCenter" && tracker.trackingState.positionEstimated == false)
        for count in [0, 1] {
            try publish(wrist:count == 0,knuckle:false,count:count)
            tracker.refreshDevice(at:CACurrentMediaTime())
            precondition(tracker.latest?.palm == SIMD3<Float>(0.1, count == 0 ? 1.2 : 1.24, -0.5))
            precondition(tracker.hands[.right]?.position == tracker.latest?.palm)
            precondition(tracker.trackingState.positionSource == (count == 0 ? "wrist" : "trackedPalmCenter"))
            precondition(tracker.trackingState.isDirectGuidancePoint)
        }
        let fallback = ["x":0.14, "y":1.2, "z":-0.5]
        try publish(knuckle:false,count:0,defaultPalm:fallback)
        tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest?.correction?.source == .defaultLength && tracker.latest?.palm == wrist)
        try publish(knuckle:false,count:0,reference:["x":0.1,"y":1.26,"z":-0.5],defaultPalm:fallback)
        tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest?.correction?.source == .measured &&
                     simd_distance(tracker.latest!.correction!.offset.vector,[0,0.06,0]) < 0.00001)
        try publish(knuckle:false,count:0,defaultPalm:["x":0.9,"y":1.2,"z":-0.5])
        tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest?.correction == nil && tracker.latest?.palm == wrist)
        try publish(wrist:false,knuckle:false,count:0)
        tracker.refreshDevice(at:CACurrentMediaTime(),allowWristReference:true)
        precondition(tracker.latest == nil)
        try publish(skeleton:false,count:0); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest == nil)
        try publish(age:0.2,count:0); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest == nil)
        var missingPalm = dualPayload
        var oldHand = hand(true,true,true)
        oldHand.removeValue(forKey:"trackedPalmCenter")
        missingPalm["right"] = oldHand
        let oldPacket = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:missingPalm))
        precondition(HandTrackingService.observations(frame:oldPacket,received:100,now:100)[.right]?.position == nil)
        print("PASS: observed wrist-base/MCP center, missing palm and one MCP, wrist alone and no tracked joints")
        try publish(head:false); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.deviceTransform==nil)
        try publish(world:2); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.errorMessage != nil)
        try await Task.sleep(for:.milliseconds(280)); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest==nil && tracker.deviceTransform==nil && !tracker.environmentSnapshot.hasObservation)
        tracker.stop(); precondition(rcReachReadControl()==0)
        let data=Data("{\"hasPalm\":false}".utf8); ReachUnityTransport.render(data)
        var tiny=[UInt8](repeating:0,count:1)
        let missing=tiny.withUnsafeMutableBufferPointer { rcReachCopyRender($0.baseAddress,1) }
        precondition(missing == -Int32(data.count))
        var buffer=[UInt8](repeating:0,count:100)
        let count=buffer.withUnsafeMutableBufferPointer { rcReachCopyRender($0.baseAddress,100) }
        precondition(Data(buffer.prefix(Int(count)))==data)
        let oldImage = ReachUnityTransport.publishInstructionImage(Data([1, 2]))
        precondition(rcReachCopyInstructionImage(oldImage, nil, 0) == -2)
        let newImage = ReachUnityTransport.publishInstructionImage(Data([3, 4, 5]))
        precondition(rcReachCopyInstructionImage(oldImage, &buffer, 100) == 0)
        precondition(rcReachCopyInstructionImage(newImage, &tiny, 1) == -3)
        precondition(rcReachCopyInstructionImage(newImage, &buffer, 100) == 3)
        precondition(Array(buffer.prefix(3)) == [3, 4, 5])
        print("PASS: SwiftUI card image sizing, revision and stale image rejection")
        if ProcessInfo.processInfo.arguments.contains("--reach-device-diagnostics") {
            print("DIAGNOSTIC CHECK BEGIN")
            "".withCString { rcReachPublishSensors($0) }
            let diagnosticTracker=HandTrackingService()
            try await diagnosticTracker.start(hand:.right)
            try await Task.sleep(for:.milliseconds(1050))
            try publish(); diagnosticTracker.refreshDevice(at:CACurrentMediaTime())
            for _ in 0..<200 { diagnosticTracker.refreshDevice(at:CACurrentMediaTime()) }
            try await Task.sleep(for:.milliseconds(1050))
            try publish(provider:false); diagnosticTracker.refreshDevice(at:CACurrentMediaTime())
            diagnosticTracker.stop()
            print("DIAGNOSTIC CHECK END")
        }
        print("PASS: Unity sensor decoding, native skeleton/joint validity and source timestamp freshness, head validity, stable plane IDs, permission denial, stale frames, stop, render buffer sizing")
    }
}
