//
//  SpatialTrackingRuntime.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import ARKit
import Foundation
import simd

/// One ARKit session per immersive host. Floor sensing is requested only for replay.
@MainActor final class SpatialTrackingRuntime {
    let world = WorldTrackingProvider()
    private let planes = PlaneDetectionProvider(alignments:[.horizontal])
    private let session = ARKitSession()
    private var sensingRequested = false
    private var floorMessage = "바닥 확인 중"

    func start() async throws { try await session.run([world]) }
    func stop() { session.stop() }
    func update(store: ClinicalStore) async {
        guard store.replay.lifeSizeOpen else { return }
        #if targetEnvironment(simulator)
        // Simulator room uses the known ground origin, not unavailable camera sensing.
        store.replayFloors = [ReplayFloorPatch(transform:matrix_identity_float4x4,width:20,depth:20)]
        store.replayObstacles = []
        #else
        if !sensingRequested {
            sensingRequested = true
            guard PlaneDetectionProvider.isSupported else {
                floorMessage = "바닥 감지 미지원 · 실제 크기 재생 대기"; store.replay.placementStatus = floorMessage; return
            }
            let authorization = await session.requestAuthorization(for:[.worldSensing])
            guard authorization[.worldSensing] == .allowed else {
                floorMessage = "바닥 감지 권한이 필요합니다"; store.replay.placementStatus = floorMessage; return
            }
            do { try await session.run([world,planes]) }
            catch { floorMessage = "바닥 감지를 시작할 수 없습니다" }
        }
        var floors: [ReplayFloorPatch] = [], obstacles: [ReplayBounds] = []
        for anchor in planes.allAnchors {
            let floor: Bool
            if #available(visionOS 26.0, *) { floor = anchor.surfaceClassification == .floor }
            else { floor = anchor.classification == .floor }
            let extent = anchor.geometry.extent
            let transform = anchor.originFromAnchorTransform * extent.anchorFromExtentTransform
            if floor {
                floors.append(ReplayFloorPatch(transform:transform,width:extent.width,depth:extent.height))
            } else {
                let points: [SIMD3<Float>] = [-extent.width/2,extent.width/2].flatMap { x in
                    [-extent.height/2,extent.height/2].map { z in
                        let p = transform * SIMD4<Float>(x,0,z,1); return SIMD3(p.x,p.y,p.z)
                    }
                }
                if var bounds = ReplayBounds(points:points), bounds.high.y > 0.1 {
                    bounds.low.y = min(0,bounds.low.y); obstacles.append(bounds)
                }
            }
        }
        store.replayFloors = floors; store.replayObstacles = obstacles
        if floors.isEmpty { store.replay.placementStatus = floorMessage }
        #endif
    }
}
