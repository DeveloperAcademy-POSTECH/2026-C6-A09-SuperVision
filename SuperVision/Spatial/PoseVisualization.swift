//
//  PoseVisualization.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI
import RealityKit
import ARKit
import QuartzCore

/// Shared for live world overlays and recorded playback. No dummy-specific entity names.
@MainActor final class PoseSkeletonRenderer {
    let root = Entity()
    private var dots: [JointID:ModelEntity] = [:]
    private var lines: [ModelEntity] = []
    private var bodies: [ModelEntity] = []
    init(overlay: Bool = false) {
        var material = UnlitMaterial(color: .cyan)
        material.readsDepth = !overlay; material.writesDepth = !overlay
        var bodyMaterial = UnlitMaterial(color: .init(white:0.7,alpha:1))
        bodyMaterial.readsDepth = !overlay
        for id in JointID.allCases {
            let model = ModelEntity(mesh:.generateSphere(radius:0.022),materials:[material])
            dots[id] = model; root.addChild(model)
        }
        for _ in JointID.bones {
            let line = ModelEntity(mesh:.generateCylinder(height:1,radius:0.009),materials:[material])
            lines.append(line); root.addChild(line)
            let body = ModelEntity(mesh:.generateCylinder(height:1,radius:0.045),materials:[bodyMaterial])
            bodies.append(body); root.addChild(body)
        }
    }
    func update(_ frame: PoseFrame?, joints: Bool = true, bones: Bool = true, body: Bool = false, centered: Bool = false) {
        guard let frame, frame.renderable else { root.isEnabled = false; return }
        root.isEnabled = true
        func point(_ id: JointID) -> SIMD3<Float>? { frame.point(id).map { $0 - (centered ? SIMD3<Float>(0,0.85,0) : .zero) } }
        for (id,dot) in dots { dot.isEnabled = joints && point(id) != nil; if let p = point(id) { dot.position = p } }
        for (index,pair) in JointID.bones.enumerated() {
            guard let a = point(pair.0), let b = point(pair.1), simd_length(b-a) > 0.001 else {
                lines[index].isEnabled = false; bodies[index].isEnabled = false; continue
            }
            for (entity,visible) in [(lines[index],bones),(bodies[index],body)] {
                entity.isEnabled = visible; entity.position = (a+b)/2; entity.scale.y = simd_length(b-a)
                entity.orientation = simd_quatf(from:[0,1,0],to:simd_normalize(b-a))
            }
        }
    }
}

/// Searching follows the head; after recognition only the patient drives the frame.
@MainActor final class PatientGuideRenderer {
    let root = Entity()
    private let frameRoot = Entity(), directionRoot = Entity(), arrow = Entity()
    private var corners: [(ModelEntity,ModelEntity,Float,Float)] = []
    private var lastGeometry: PatientGuideGeometry?
    private var previousMode = PatientGuideMode.hidden
    private var displayRevision = 0
    private var width: Float = 0, height: Float = 0
    private var lastAttention: PatientGuideAttention?
    init() {
        root.addChild(frameRoot); root.addChild(directionRoot); directionRoot.addChild(arrow)
        let material = UnlitMaterial(color:.green)
        for sx: Float in [-1,1] { for sy: Float in [-1,1] {
            let horizontal = ModelEntity(mesh:.generateBox(size:[1,1,1]),materials:[material])
            let vertical = ModelEntity(mesh:.generateBox(size:[1,1,1]),materials:[material])
            corners.append((horizontal,vertical,sx,sy)); frameRoot.addChild(horizontal); frameRoot.addChild(vertical)
        }}
        for sign: Float in [-1,1] {
            let tip = ModelEntity(mesh:.generateBox(size:[0.035,0.006,0.006]),materials:[material])
            tip.position = [-0.014,sign*0.011,0]
            tip.orientation = simd_quatf(angle:-sign * .pi/4,axis:[0,0,1]); arrow.addChild(tip)
        }
        root.isEnabled=false
    }
    func update(camera: simd_float4x4, frame: PoseFrame?, mode: PatientGuideMode, attention: PatientGuideAttention, delta: Double,
                adjustment: PatientGuideAdjustment? = nil, revision: Int = 0) {
        if displayRevision != revision {
            displayRevision = revision; lastGeometry = nil; previousMode = .hidden
        }
        root.isEnabled = mode != .hidden
        defer { previousMode=mode }
        guard mode != .hidden else { lastGeometry=nil; return }
        let locked = mode == .locked
        let effectiveAttention: PatientGuideAttention = locked ? attention:.aligned
        if lastAttention != effectiveAttention {
            var material = UnlitMaterial(color:effectiveAttention == .aligned ? .systemGreen : (effectiveAttention == .caution ? .systemYellow:.systemRed))
            material.readsDepth=false; material.writesDepth=false
            for (h,v,_,_) in corners { h.model?.materials=[material]; v.model?.materials=[material] }
            for child in arrow.children { (child as? ModelEntity)?.model?.materials=[material] }
            lastAttention=effectiveAttention
        }
        let distance: Float = 1.25
        if !locked {
            frameRoot.transform=Transform(matrix:HeadRecognitionGuide.transform(camera:camera,distance:distance))
            width=HeadRecognitionGuide.halfWidth*distance*2; height=HeadRecognitionGuide.halfHeight*distance*2
            directionRoot.isEnabled=false; lastGeometry=nil
        } else {
            if let geometry=PatientGuideGeometry(frame) { lastGeometry=adjustment?.applying(to:geometry) ?? geometry }
            guard let geometry=lastGeometry else { frameRoot.isEnabled=false; directionRoot.isEnabled=false; return }
            let blend: Float = previousMode == .locked ? 1-exp(-Float(max(0,delta))*12):1
            frameRoot.position += (geometry.center-frameRoot.position)*blend
            frameRoot.orientation=simd_slerp(frameRoot.orientation,geometry.rotation,blend)
            width += (geometry.width-width)*blend; height += (geometry.height-height)*blend
            directionRoot.isEnabled=attention == .outside || attention == .lost
            if directionRoot.isEnabled {
                directionRoot.transform=Transform(matrix:camera)
                let direction=geometry.viewOffset(camera:camera).direction
                let extent=max(0.001,max(abs(direction.x),abs(direction.y)))
                arrow.position=[direction.x/extent*HeadRecognitionGuide.halfWidth*distance*0.94,
                                direction.y/extent*HeadRecognitionGuide.halfHeight*distance*0.94,-distance]
                arrow.orientation=simd_quatf(angle:atan2(direction.y,direction.x),axis:[0,0,1])
            }
        }
        frameRoot.isEnabled=true
        let length = min(width,height)*0.16
        let thickness: Float = locked ? 0.008:0.003
        for (horizontal,vertical,sx,sy) in corners {
            horizontal.scale=[length,thickness,thickness]; vertical.scale=[thickness,length,thickness]
            horizontal.position=[sx*(width/2-length/2),sy*height/2,0]
            vertical.position=[sx*width/2,sy*(height/2-length/2),0]
        }
    }
}

/// Live adapters use the same guide, renderer and store as the simulator, without a dummy body.
struct LivePatientTrackingView: View {
    var store: ClinicalStore
    @State private var skeleton = PoseSkeletonRenderer(overlay:true)
    @State private var guide = PatientGuideRenderer()
    // PoseFrame and DeviceAnchor are ARKit world coordinates. A plain root inherits
    // immersive SwiftUI placement/recentering; a world anchor keeps both overlays
    // in the same origin as the capture-time camera pose, including Crown recenter.
    @State private var worldOrigin = AnchorEntity(world: matrix_identity_float4x4)
    var body: some View {
        RealityView { content in
            worldOrigin.addChild(skeleton.root)
            worldOrigin.addChild(guide.root)
            content.add(worldOrigin)
        }
            .task {
                let fallback = store.hasSpatialPoseSource ? nil : SpatialTrackingRuntime()
                if let fallback {
                    do { try await fallback.start() } catch { store.viewpointLost(); return }
                }
                store.setLiveSpaceActive(true)
                defer {
                    fallback?.stop(); store.setLiveSpaceActive(false)
                    store.spatialCamera = nil; store.replayFloors = []; store.replayObstacles = []
                }
                var last = CACurrentMediaTime()
                while !Task.isCancelled {
                    let time = CACurrentMediaTime(), delta = time-last; last = time
                    if let fallback { await fallback.update(store: store) }
                    else { store.updateLiveReplayEnvironment() }
                    let fallbackAnchor = fallback?.world.queryDeviceAnchor(atTimestamp: time)
                    let viewpoint = store.liveViewpoint() ?? (fallbackAnchor?.isTracked == true ? fallbackAnchor?.originFromAnchorTransform : nil)
                    if let viewpoint {
                        store.spatialCamera = viewpoint
                        store.updateViewpoint(viewpoint,delta:delta)
                        guide.update(camera:viewpoint,frame:store.poseOverlayReady ? store.latestPose:nil,mode:store.patientGuideMode,attention:store.guideAttention,delta:delta,adjustment:store.guideDisplayAdjustment,revision:store.guideDisplayRevision)
                        skeleton.update(store.patientOverlayVisible && store.poseOverlayReady ? store.latestPose : nil)
                    } else {
                        guide.root.isEnabled = false; skeleton.root.isEnabled = false
                        store.spatialCamera = nil; store.viewpointLost()
                    }
                    try? await Task.sleep(for:.milliseconds(20))
                }
            }
            .onDisappear { store.viewpointLost() }
    }
}
