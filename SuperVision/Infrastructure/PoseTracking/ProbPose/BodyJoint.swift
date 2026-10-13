//
//  BodyJoint.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

/*
See the LICENSE.txt file for this sample’s licensing information.

Abstract:
The body joints the app tracks and how they connect into a skeleton.
*/

import CoreGraphics

enum BodyJoint: String, CaseIterable, Sendable {
    case nose, leftEye, rightEye, leftEar, rightEar
    case leftShoulder, rightShoulder, leftElbow, rightElbow, leftWrist, rightWrist
    case leftHip, rightHip, leftKnee, rightKnee, leftAnkle, rightAnkle
    // Not predicted by the pose model: the midpoints of the shoulders and of the hips.
    case neck, root

    static let bones: [(BodyJoint, BodyJoint)] = [
        (.nose, .neck),
        (.neck, .leftShoulder), (.leftShoulder, .leftElbow), (.leftElbow, .leftWrist),
        (.neck, .rightShoulder), (.rightShoulder, .rightElbow), (.rightElbow, .rightWrist),
        (.neck, .root),
        (.root, .leftHip), (.leftHip, .leftKnee), (.leftKnee, .leftAnkle),
        (.root, .rightHip), (.rightHip, .rightKnee), (.rightKnee, .rightAnkle)
    ]
}

struct Joint2D: Sendable {
    let name: BodyJoint
    // Pixel coordinates in the camera image, with the origin at the top left. Can lie outside the image.
    let point: CGPoint
    let confidence: Float
}
