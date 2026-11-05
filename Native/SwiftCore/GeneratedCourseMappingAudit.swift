//
//  GeneratedCourseMappingAudit.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/05/26.
//
import Foundation
import simd

/// Side-effect-free replay through the production amplifier. Does not install a model,
/// change live reach state, infer unknown directions, or certify actual hand tracking.
enum GeneratedCourseMappingAudit {
    struct Point: Decodable { var x: Float; var y: Float; var z: Float; var vector: SIMD3<Float> { [x,y,z] } }
    struct Step: Decodable { var hold: Int; var body: Float; var hand: Int; var target: Point; var pull: Float; var targets: [Point] }
    struct Request: Decodable { var frameID: String; var steps: [Step] }
    struct Result { var steps = 0; var amplified = 0; var maximumGain: Float = 1; var failure: String?; var correction: (hold: Int, cap: Float)? }
    static func check(workspace: Data, request: Data, enabled: Bool) throws -> Result {
        let input = try ReachWorkspaceIO.decodeResult(workspace)
        let plan = try JSONDecoder().decode(Request.self, from: request)
        guard input.frame?.id == plan.frameID else { throw ReachDataError.registrationRequired }
        var result = Result()
        var hands: [Int: SIMD3<Float>] = [:]
        var amplifiers: [Int: ReachBoundaryAmplifier] = [:]
        var times: [Int: Double] = [:]
        for (index, step) in plan.steps.enumerated() {
            guard step.hand == 0 || step.hand == 1, step.pull.isFinite, step.pull >= 0,
                  let arm = input.arm(step.hand == 0 ? .left : .right), let region = arm.assumedRegion,
                  let center = region.center else { throw ReachDataError.invalid("generated reach step") }
            let from = hands[step.hand] ?? center.vector
            let target = step.target.vector
            var amp = amplifiers[step.hand] ?? ReachBoundaryAmplifier(model: enabled && arm.hand.rawValue == input.affectedSide.rawValue ? arm.boundaryModel : nil)
            amp.configuration.useBoundaryTargetWithoutHolds = false
            amp.setHolds(step.targets.map { .init(center: $0.vector, radius: 0.06) })
            var time: Double = times[step.hand] ?? 0
            var output = amp.update(hand: from, time: time)
            for _ in 0..<30 { time += 0.01; output = amp.update(hand: from, time: time) }
            var hit = false
            var real = from
            // Follow the virtual contact error using REAL 3mm steps. This inverts the
            // actual filtered / multi-target mapping without assuming G·radius.
            for _ in 1...450 {
                let error = target-output.virtualHand
                let distance = simd_length(error)
                if distance <= 0.003 { hit = true; break }
                var delta = error * min(0.07,0.003/max(distance,0.000001))
                var candidate = real + delta
                for _ in 0..<8 {
                    if try region.query(.init(candidate),frameID:plan.frameID).state == "assumedReachable" { break }
                    delta *= 0.5; candidate = real + delta
                }
                if try region.query(.init(candidate),frameID:plan.frameID).state == "assumedReachable" { real = candidate }
                time += 0.01; output = amp.update(hand: real, time: time)
                result.maximumGain = max(result.maximumGain,output.gain)
            }
            guard hit else { result.failure = "step \(index): mapped contact not acquired"; return result }
            if output.gain > 1.001 { result.amplified += 1 }
            amp.beginHold()
            let acquisition = real
            let count = max(1,Int(ceil(step.pull/0.003)))
            for n in 1...count {
                let real = acquisition - SIMD3<Float>(0,step.pull*Float(n)/Float(count),0)
                guard try region.query(.init(real), frameID: plan.frameID).state == "assumedReachable" else {
                    result.failure = "step \(index): real pull exits support"; result.correction = (step.hold,step.body+max(0,step.pull*Float(n-1)/Float(count)-0.015)); return result
                }
                time += 0.02; output = amp.update(hand: real,time:time)
            }
            hands[step.hand] = acquisition - SIMD3<Float>(0,step.pull,0)
            amp.endHold(); amplifiers[step.hand] = amp; times[step.hand] = time
            result.steps += 1
        }
        return result
    }
}

@_cdecl("RC_PersonalizedValidateGenerated")
public func personalizedValidateGenerated(_ workspace: UnsafePointer<CChar>?, _ request: UnsafePointer<CChar>?, _ enabled: Int32, _ correction: UnsafeMutablePointer<Float>?) -> Int32 {
    guard let workspace, let request else { return 0 }
    do {
        let result = try GeneratedCourseMappingAudit.check(workspace: Data(bytes: workspace,count: strlen(workspace)),
            request: Data(bytes: request,count: strlen(request)),enabled: enabled != 0)
        if let correction { correction[2] = result.maximumGain; correction[3] = Float(result.amplified); correction[4] = Float(result.steps) }
        if let adjustment = result.correction, let correction { correction[0] = Float(adjustment.hold); correction[1] = adjustment.cap; return 2 }
        if let failure = result.failure { NSLog("Generated mapping rejected: %@",failure); UserDefaults.standard.set("실제/증폭 손 경로를 연결할 수 없어 시작을 보류했습니다. 측정을 재확인해 주세요.",forKey:"DYNO.Personalized.status"); return 0 }
        return 1
    } catch { UserDefaults.standard.set("코스 측정 좌표/손 경로를 재확인해 주세요.",forKey:"DYNO.Personalized.status"); return 0 }
}
