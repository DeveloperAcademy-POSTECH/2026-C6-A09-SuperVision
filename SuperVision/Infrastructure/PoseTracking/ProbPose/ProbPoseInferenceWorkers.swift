//
//  ProbPoseInferenceWorkers.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import CoreML
import CoreVideo
import CoreGraphics

/// Each buffer is independently allocated and retained. After publishing it, no writer mutates it.
struct OwnedCameraImage: @unchecked Sendable {
    let buffer: CVPixelBuffer
    let scale: Float
    let cropX: Int
    let cropY: Int
}
/// RAFT output is read-only after prediction. Sampling never mutates this array.
struct OwnedDisparity: @unchecked Sendable { let value: MLMultiArray }

/// Separate actors preserve parallel pose/stereo inference while serializing use of each model.
actor RaftInferenceWorker {
    private var model: RaftStereo512?
    func predict(left: OwnedCameraImage, right: OwnedCameraImage) throws -> OwnedDisparity {
        if model == nil {
            let configuration = MLModelConfiguration(); configuration.computeUnits = .cpuAndGPU
            model = try RaftStereo512(configuration: configuration)
        }
        guard let model else { throw PoseInferenceError.modelUnavailable }
        return OwnedDisparity(value: try model.prediction(input: RaftStereo512Input(left_: left.buffer, right_: right.buffer)).var_4967)
    }
}

actor PoseInferenceWorker {
    private var model: ProbPoseEstimator?
    func detect(image: OwnedCameraImage, region: CGRect) throws -> [Joint2D] {
        if model == nil { model = ProbPoseEstimator() }
        guard let model else { throw PoseInferenceError.modelUnavailable }
        return model.detect(in: image.buffer, region: region)
    }
}

enum PoseInferenceError: Error { case modelUnavailable }
