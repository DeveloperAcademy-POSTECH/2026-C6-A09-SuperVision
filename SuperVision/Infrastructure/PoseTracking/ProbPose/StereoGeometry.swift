//
//  StereoGeometry.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

/*
See the LICENSE.txt file for this sample’s licensing information.

Abstract:
Stereo camera geometry for turning a pixel and its disparity into a 3D point.
*/

import CoreML
import simd

struct StereoCalibration {
    // Intrinsics of the left camera, expressed in the cropped and rescaled image.
    let fx: Float
    let fy: Float
    let cx: Float
    let cy: Float
    // Distance between the two cameras in meters.
    let baseline: Float
    // Transform from the left camera to the device, for camera points with x right, y down, z forward.
    let deviceFromCamera: simd_float4x4

    // Depths outside this range in meters are treated as invalid.
    static let validDepthRange: ClosedRange<Float> = 0.2...10

    init(leftIntrinsics: simd_float3x3,
         leftExtrinsics: simd_float4x4,
         rightExtrinsics: simd_float4x4,
         scale: Float,
         cropX: Int,
         cropY: Int) {
        fx = leftIntrinsics.columns.0.x * scale
        fy = leftIntrinsics.columns.1.y * scale
        // ORIGINAL HEURISTIC, NOT VALIDATED: verify index convention by logging a matrix
        // and testing targets near the edges before trusting angles/distances.
        let isRowMajor = leftIntrinsics.columns.2.x == 0
        let principalX = isRowMajor ? leftIntrinsics.columns.0.z : leftIntrinsics.columns.2.x
        let principalY = isRowMajor ? leftIntrinsics.columns.1.z : leftIntrinsics.columns.2.y
        cx = (principalX - Float(cropX)) * scale
        cy = (principalY - Float(cropY)) * scale

        let leftTranslation = leftExtrinsics.columns.3
        let rightTranslation = rightExtrinsics.columns.3
        baseline = simd_distance(leftTranslation, rightTranslation)

        // ORIGINAL HEURISTIC, NOT VALIDATED: check actual API extrinsic convention.
        // The left camera sits at a smaller device x than the right one. If the translations
        // already order that way they're camera positions, so the extrinsics map camera to device.
        let isDeviceFromCamera = leftTranslation.x < rightTranslation.x
        var transform = isDeviceFromCamera ? leftExtrinsics : leftExtrinsics.inverse

        // The device looks along -z. If the camera's z axis doesn't map to that direction, the
        // camera frame is y up, z backward, so flip image-convention points into it.
        let flipsYZ = transform.columns.2.z > 0
        if flipsYZ {
            transform = transform * simd_float4x4(diagonal: SIMD4<Float>(1, -1, -1, 1))
        }
        deviceFromCamera = transform

        print("Left intrinsics: \(leftIntrinsics)")
        print("Left extrinsics: \(leftExtrinsics)")
        print("Right extrinsics: \(rightExtrinsics)")
        print("[CALIBRATION UNVERIFIED: validate against a physical target and head-motion test]")
        print("Stereo calibration: fx \(fx), fy \(fy), cx \(cx), cy \(cy), baseline \(baseline) m")
        print("Extrinsics read as \(isDeviceFromCamera ? "device from camera" : "camera from device"), camera axes \(flipsYZ ? "y up, z backward" : "y down, z forward")")
    }

    // Single, shared conversion for both the preview and joint sampling. The sign
    // convention must be checked empirically for the exported RAFT model.
    func depthMeters(for disparity: Float, polarity: DisparityPolarity = .magnitude) -> Float? {
        guard polarity.accepts(disparity), fx.isFinite, fy.isFinite,
              baseline.isFinite, fx > 0, fy > 0, baseline > 0 else { return nil }
        let z = fx * baseline / abs(disparity)
        return z.isFinite && Self.validDepthRange.contains(z) ? z : nil
    }

    func cameraPoint(pixel: CGPoint, disparity: Float,
                     polarity: DisparityPolarity = .magnitude) -> SIMD3<Float>? {
        guard let z = depthMeters(for: disparity, polarity: polarity),
              pixel.x.isFinite, pixel.y.isFinite else { return nil }
        let x = (Float(pixel.x) - cx) * z / fx
        let y = (Float(pixel.y) - cy) * z / fy
        return SIMD3<Float>(x, y, z)
    }

    var diagnostics: String {
        String(format: "fx=%.1f fy=%.1f cx=%.1f cy=%.1f B=%.4fm", fx, fy, cx, cy, baseline)
    }

    func pixel(forCameraPoint point: SIMD3<Float>) -> CGPoint? {
        guard point.z > 0.1 else { return nil }
        return CGPoint(x: CGFloat(fx * point.x / point.z + cx),
                       y: CGFloat(fy * point.y / point.z + cy))
    }

}
