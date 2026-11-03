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
