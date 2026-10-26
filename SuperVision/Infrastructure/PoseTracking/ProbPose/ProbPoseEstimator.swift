//
//  ProbPoseEstimator.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

/*
See the LICENSE.txt file for this sample’s licensing information.

Abstract:
2D human body pose estimation on a region of a camera frame using ProbPose.
*/

import CoreImage
import CoreML
import CoreVideo

final class ProbPoseEstimator: @unchecked Sendable {
    // Joints whose probability of being inside the region is below this are ignored.
    static let minimumConfidence: Float = 0.5
    // The model expects the person's bounding box enlarged by this factor, so joints just outside it still fit.
    static let regionPadding: CGFloat = 1.25

    private static let inputWidth = 192
    private static let inputHeight = 256
    // The order of the model's heatmaps.
    private static let joints: [BodyJoint] = [
        .nose, .leftEye, .rightEye, .leftEar, .rightEar,
        .leftShoulder, .rightShoulder, .leftElbow, .rightElbow, .leftWrist, .rightWrist,
        .leftHip, .rightHip, .leftKnee, .rightKnee, .leftAnkle, .rightAnkle
    ]

    private let model: ProbPoseS
    private let ciContext = CIContext()
    private let inputPool: CVPixelBufferPool

    init?() {
        let config = MLModelConfiguration()
        config.computeUnits = .all

        let attrs: [String: Any] = [
            kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA,
            kCVPixelBufferWidthKey as String: Self.inputWidth,
            kCVPixelBufferHeightKey as String: Self.inputHeight,
            kCVPixelBufferIOSurfacePropertiesKey as String: [:]
        ]
        var pool: CVPixelBufferPool?
        CVPixelBufferPoolCreate(nil, nil, attrs as CFDictionary, &pool)

        guard let model = try? ProbPoseS(configuration: config), let pool else {
            return nil
        }
        self.model = model
        self.inputPool = pool
    }

    // Returns the region the model should look at for a person with the given bounding box:
    // enlarged by the padding and widened or heightened to the model's aspect ratio.
    static func region(forBoundingBox box: CGRect) -> CGRect {
        let aspectRatio = CGFloat(inputWidth) / CGFloat(inputHeight)
        var width = box.width * regionPadding
        var height = box.height * regionPadding
        if width > height * aspectRatio {
            height = width / aspectRatio
        } else {
            width = height * aspectRatio
        }
        return CGRect(x: box.midX - width / 2, y: box.midY - height / 2, width: width, height: height)
    }

    // Returns the joints of the person in the region, in the pixel coordinates of the whole image.
    // The region uses a top-left origin and can extend past the image.
    func detect(in pixelBuffer: CVPixelBuffer, region: CGRect) -> [Joint2D] {
        guard let input = crop(pixelBuffer, to: region),
              let prediction = try? model.prediction(input: ProbPoseSInput(image: input)) else {
            return []
        }

        let heatmaps = MLShapedArray<Float>(converting: prediction.heatmaps)
        let presence = MLShapedArray<Float>(converting: prediction.presence).scalars
        guard heatmaps.shape.count == 4, heatmaps.shape[1] == Self.joints.count, presence.count == Self.joints.count else {
            print("Unexpected ProbPose output shape")
            return []
        }

        let height = heatmaps.shape[2]
        let width = heatmaps.shape[3]
        let values = heatmaps.scalars

        return Self.joints.enumerated().map { index, joint in
            let peak = Self.peak(in: values[(index * width * height)..<((index + 1) * width * height)], width: width, height: height)
            // The heatmap spans the whole region.
            let point = CGPoint(x: region.minX + peak.x / CGFloat(width - 1) * region.width,
                                y: region.minY + peak.y / CGFloat(height - 1) * region.height)
            return Joint2D(name: joint, point: point, confidence: presence[index])
        }
    }

    // Scales the region of the image to the model's input size. Parts outside the image are black, as in training.
    private func crop(_ pixelBuffer: CVPixelBuffer, to region: CGRect) -> CVPixelBuffer? {
        guard region.width > 0, region.height > 0 else { return nil }

        var outputBuffer: CVPixelBuffer?
        CVPixelBufferPoolCreatePixelBuffer(nil, inputPool, &outputBuffer)
        guard let output = outputBuffer else {
            print("Failed to allocate the ProbPose input buffer")
            return nil
        }

        let bounds = CGRect(x: 0, y: 0, width: Self.inputWidth, height: Self.inputHeight)
        // Core Image puts the origin at the bottom left.
        let flippedMinY = CGFloat(CVPixelBufferGetHeight(pixelBuffer)) - region.maxY
        let transform = CGAffineTransform(translationX: -region.minX, y: -flippedMinY)
            .concatenating(CGAffineTransform(scaleX: bounds.width / region.width, y: bounds.height / region.height))
        let image = CIImage(cvPixelBuffer: pixelBuffer)
            .transformed(by: transform)
            .composited(over: CIImage(color: .black).cropped(to: bounds))

        ciContext.render(image, to: output, bounds: bounds, colorSpace: CGColorSpaceCreateDeviceRGB())
        return output
    }

    // Finds the heatmap's maximum and refines it to a fraction of a cell with a parabola through its neighbors.
    private static func peak(in heatmap: ArraySlice<Float>, width: Int, height: Int) -> CGPoint {
        let start = heatmap.startIndex
        var best = start
        for index in heatmap.indices where heatmap[index] > heatmap[best] {
            best = index
        }
        let x = (best - start) % width
        let y = (best - start) / width

        func offset(_ before: Float, _ center: Float, _ after: Float) -> CGFloat {
            let curvature = before - 2 * center + after
            return curvature < 0 ? CGFloat(0.5 * (before - after) / curvature) : 0
        }

        var point = CGPoint(x: x, y: y)
        if x > 0, x < width - 1 {
            point.x += offset(heatmap[best - 1], heatmap[best], heatmap[best + 1])
        }
        if y > 0, y < height - 1 {
            point.y += offset(heatmap[best - width], heatmap[best], heatmap[best + width])
        }
        return point
    }
}
