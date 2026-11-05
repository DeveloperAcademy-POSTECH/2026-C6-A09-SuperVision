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
    enum AuditError: Error { case invalid }
    private struct Workspace: Decodable {
        struct Frame: Decodable { var id: String; var units: String; var canonicalWorldFromMeasurement: [Float] }
        struct Arm: Decodable { var hand: String; var workflowStatus: String; var assumedRegion: Region?; var boundaryModel: ReachBoundaryModel? }
        var schemaVersion: Int; var workflowStatus: String; var affectedSide: String; var frame: Frame?; var arms: [Arm]
    }
    private struct Region: Decodable {
        struct Parameters: Decodable { var inwardMargin: Float; var boundaryTolerance: Float }
        struct Node: Decodable { var position: Point }
        struct Face: Decodable { var indices: [Int] }
        var model: String; var modelVersion: Int; var status: String; var frameID: String
        var center: Point?; var parameters: Parameters; var nodes: [Node]; var triangles: [Face]
    }
    // Same contracted radial-triangle support predicate as the C# reader. The SwiftUI
    // measurement model is a DIFFERENT module; decode only this validated input contract.
    private struct Support {
        struct Face { var bc: SIMD3<Float>; var ca: SIMD3<Float>; var ab: SIMD3<Float>; var inverse: Float }
        var center: SIMD3<Float>; var margin: Float; var tolerance: Float; var faces: [Face]
        init(_ region: Region, frame: String) throws {
            guard region.model == "LimitedAngularRadialPatches", region.modelVersion == 1,
                  region.status == "partialCandidate", region.frameID == frame, let center = region.center,
                  region.nodes.count <= 256, !region.triangles.isEmpty,
                  region.parameters.inwardMargin.isFinite, region.parameters.inwardMargin >= 0,
                  region.parameters.boundaryTolerance.isFinite, region.parameters.boundaryTolerance > 0,
                  region.parameters.boundaryTolerance <= 0.01 else { throw AuditError.invalid }
            self.center = center.vector; margin = region.parameters.inwardMargin; tolerance = region.parameters.boundaryTolerance; faces = []
            for face in region.triangles {
                guard face.indices.count == 3, Set(face.indices).count == 3,
                      face.indices.allSatisfy(region.nodes.indices.contains) else { throw AuditError.invalid }
                let a = region.nodes[face.indices[0]].position.vector-self.center
                let b = region.nodes[face.indices[1]].position.vector-self.center
                let c = region.nodes[face.indices[2]].position.vector-self.center
                let determinant = simd_dot(a,simd_cross(b,c))
                guard determinant.isFinite else { throw AuditError.invalid }
                if abs(determinant) > 0.00000001 { faces.append(.init(bc:simd_cross(b,c),ca:simd_cross(c,a),ab:simd_cross(a,b),inverse:1/determinant)) }
            }
            guard !faces.isEmpty else { throw AuditError.invalid }
        }
        func contains(_ point: SIMD3<Float>) -> Bool {
            guard point.x.isFinite,point.y.isFinite,point.z.isFinite else { return false }
            let delta = point-center, length = simd_length(delta)
            if length <= 0.000001 { return true }
            let direction = delta/length
            for face in faces {
                let a = simd_dot(direction,face.bc)*face.inverse, b = simd_dot(direction,face.ca)*face.inverse, c = simd_dot(direction,face.ab)*face.inverse
                let sum = a+b+c
                if min(a,min(b,c)) >= -0.00001, sum > 0, length <= 1/sum-margin+tolerance { return true }
            }
            return false
        }
    }
    struct Step: Decodable { var hold: Int; var body: Float; var hand: Int; var target: Point; var pull: Float; var targets: [Point] }
    struct Request: Decodable { var frameID: String; var steps: [Step] }
    struct Result { var steps = 0; var amplified = 0; var maximumGain: Float = 1; var failure: String?; var correction: (hold: Int, cap: Float)? }
    static func check(workspace: Data, request: Data, enabled: Bool) throws -> Result {
        let input = try JSONDecoder().decode(Workspace.self,from:workspace)
        guard input.schemaVersion == 1,input.workflowStatus == "completed",input.arms.count == 2,["left","right"].contains(input.affectedSide),Set(input.arms.map(\.hand)) == Set(["left","right"]),let frame = input.frame,frame.units == "m",frame.canonicalWorldFromMeasurement.count == 16,frame.canonicalWorldFromMeasurement.allSatisfy(\.isFinite) else { throw AuditError.invalid }
        let plan = try JSONDecoder().decode(Request.self, from: request)
        guard input.frame?.id == plan.frameID else { throw AuditError.invalid }
        var result = Result()
        var hands: [Int: SIMD3<Float>] = [:]
        var amplifiers: [Int: ReachBoundaryAmplifier] = [:]
        var times: [Int: Double] = [:]
        for (index, step) in plan.steps.enumerated() {
            guard step.hand == 0 || step.hand == 1, step.pull.isFinite, step.pull >= 0,
                  let arm = input.arms.first(where: { $0.hand == (step.hand == 0 ? "left" : "right") && $0.workflowStatus == "completed" }), let region = arm.assumedRegion,
                  let center = region.center else { throw AuditError.invalid }
            let support = try Support(region,frame:plan.frameID)
            try arm.boundaryModel?.validate()
            guard arm.boundaryModel == nil || (arm.boundaryModel?.frameID == plan.frameID && arm.boundaryModel?.hand == arm.hand) else { throw AuditError.invalid }
            let from = hands[step.hand] ?? center.vector
            let target = step.target.vector
            var amp = amplifiers[step.hand] ?? ReachBoundaryAmplifier(model: enabled && arm.hand == input.affectedSide ? arm.boundaryModel : nil)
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
                    if support.contains(candidate) { break }
                    delta *= 0.5; candidate = real + delta
                }
                if support.contains(candidate) { real = candidate }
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
                guard support.contains(real) else {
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
