import Foundation
import QuartzCore
import UnityFramework
import simd

@main struct AdapterChecks {
    @MainActor static func main() async throws {
        let matrix: [Float] = [1,0,0,0, 0,1,0,0, 0,0,1,0, 0,1.35,0,1]
        func hand(_ tracked: Bool, _ wrist: Bool, _ knuckle: Bool, skeleton: Bool = true, age: Float = 0) -> [String:Any] {
            ["sourceAge":age,"tracked":tracked,"skeletonKnown":true,"skeletonAvailable":tracked && skeleton,"wristValid":wrist,"knuckleValid":knuckle,
             "wrist":["x":0.1,"y":1.2,"z":-0.5],"knuckle":["x":0.1,"y":1.28,"z":-0.5]]
        }
        func publish(wrist: Bool = true, world: Int = 1, head: Bool = true, skeleton: Bool = true, age: Float = 0, provider: Bool = true) throws {
            let payload: [String:Any] = ["immersiveReady":true,"providerRunning":provider,"headValid":head,"head":matrix,
                "right":hand(true,wrist,true,skeleton:skeleton,age:age),"left":hand(false,false,false),"planesRunning":true,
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
        var changed = dualPayload; changed["left"] = hand(true,false,true)
        let missingLeft = try JSONDecoder().decode(UnitySensorFrame.self,from:JSONSerialization.data(withJSONObject:changed))
        let split = HandTrackingService.observations(frame:missingLeft,received:dualTime,now:dualTime)
        precondition(split[.left]?.isValid(now:dualTime,maximumAge:0.25) == false && split[.right]?.isValid(now:dualTime,maximumAge:0.25) == true)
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
        precondition(tracker.latest != nil && tracker.trackingState.handTracked==true)
        precondition(!ReachGeometry.isFresh(now:CACurrentMediaTime(),timestamp:tracker.latest!.time,maximumAge:0.25))
        try publish(wrist:false); tracker.refreshDevice(at:CACurrentMediaTime())
        precondition(tracker.latest==nil && tracker.trackingState.wristTracked==false)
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
