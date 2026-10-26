//
//  LiveServiceFactory.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

@MainActor enum LiveServiceFactory {
    static func makeSource() -> any AnalysisSource {
        #if os(visionOS) && !targetEnvironment(simulator)
        if #available(visionOS 26.0, *) { return ProbPoseTrackingSource() }
        #endif
        return UnconnectedAnalysisSource()
    }
}
