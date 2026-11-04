import SwiftUI
import RealityKit
import QuartzCore
import simd

// QA-only alternate renderer. It consumes the SAME read-only display packet as Unity.
// It never sets a start, moves the measurement clock, or marks a motion completed.
enum PreviewConfiguration {
    static var nativeSpatial: Bool {
        #if REACH_NATIVE_SPATIAL_PREVIEW
        true
        #else
        false
        #endif
    }
}

@MainActor struct NativeReachPanel: View {
    let snapshot: ReachSpatialProgressSnapshot?
    private var isChecked: Bool { ["startRecognized","movementCompleted","completed"].contains(snapshot?.state ?? "") }
    private var fill: CGFloat { isChecked ? 1 : CGFloat(min(1,max(0,snapshot?.motionProgress ?? 0))) }
    var body: some View {
        ZStack(alignment: .topLeading) {
            VStack(spacing:0) {
                Spacer(minLength:0)
                ZStack(alignment:.top) {
                    Color("ReachGuideLime").opacity(0.22)
                    Image("ReachBallGlow").resizable().frame(width:500,height:91).opacity(0.2)
                }.frame(width:500,height:250*fill).clipped()
            }.frame(width:500,height:250).clipShape(.rect(cornerRadius:36))
            HStack(spacing: 0) {
                Text("\((snapshot?.stage ?? 0)+1)").foregroundStyle(Color("ReachGuideLime"))
                Text("/3").foregroundStyle(.white.opacity(0.5))
            }
            .font(.system(size: 17, weight: .semibold)).padding(.horizontal, 16).padding(.vertical, 6)
            .background(.gray.opacity(0.6), in: .capsule).padding(20)
            .opacity(isChecked ? 0 : 1)
            if isChecked {
                Image(systemName:"checkmark.circle.fill").font(.system(size:32,weight:.bold))
                    .frame(width:500,height:250).foregroundStyle(.white.opacity(0.96))
            } else { Text(snapshot?.instruction ?? "")
                .font(.system(size: 24, weight: .semibold)).multilineTextAlignment(.center)
                .foregroundStyle(.white.opacity(0.96)).padding(.horizontal, 24)
                .frame(width: 500,height: 250) }
            Text("Swift 비교용 · 합성 손 입력 · 실측 아님")
                .font(.system(size: 12)).foregroundStyle(.yellow)
                .frame(width: 500).offset(y: 218)
        }
        .frame(width: 500,height: 250)
        .glassBackgroundEffect(in: .rect(cornerRadius: 36))
        .allowsHitTesting(false)
    }
}

@MainActor final class NativeReachScene {
    let root = Entity()
    let ball = ModelEntity(mesh: .generateSphere(radius: 0.06),
                           materials: [SimpleMaterial(color: .red, roughness: 0.18, isMetallic: false)])
    private let startMarker = ModelEntity()
    let trail = ModelEntity()
    var packet: UnityDisplayFrame?
    private var lastTrailKey = ""
    private var nextTrailUpdate = 0.0
    private var trailMaterial = UnlitMaterial(color: .white)
    private(set) var dashCount = 0
    private(set) var panelWidth: Float = 0
    init() {
        root.name="Swift measurement visuals";ball.name="Direction guide, not observed hand"
        var lime=UnlitMaterial(color: .init(red:184.0/255.0,green:1,blue:0,alpha:1))
        lime.blending = .transparent(opacity: .init(floatLiteral:0.5))
        startMarker.model=ModelComponent(mesh:.generateSphere(radius:0.045),materials:[lime])
        root.addChild(startMarker);startMarker.isEnabled=false
        root.addChild(ball);root.addChild(trail);ball.isEnabled=false;trail.isEnabled=false
        let light=DirectionalLight();light.light.intensity=2500
        light.orientation=simd_quatf(angle:-.pi/4,axis:[1,0,0])*simd_quatf(angle:-.pi/4,axis:[0,1,0])
        root.addChild(light)
    }
    func apply(_ frame: UnityDisplayFrame?, panel: Entity?) {
        packet=frame
        guard let frame else {ball.isEnabled=false;startMarker.isEnabled=false;trail.isEnabled=false;panel?.isEnabled=false;return}
        let visible=frame.spatialProgress?.visible == true
        ball.isEnabled=visible && frame.hasGuidanceBall
        startMarker.isEnabled=visible && frame.showStartMarker && frame.start != nil
        if let start=frame.start {startMarker.position=Self.point(start)}
        if let p=frame.guidanceBall {ball.position=Self.point(p)} // Native -z is forward: no Unity z reflection.
        if let panel, let snapshot=frame.spatialProgress {
            panel.isEnabled=visible
            let up=Self.point(snapshot.up)
            panel.position=frame.hasGuidanceBall ? ball.position+up*0.23 : Self.point(snapshot.anchor)
            let right=Self.point(snapshot.right),forward=Self.point(snapshot.forward)
            panel.orientation=simd_quatf(simd_float3x3(columns:(right,up,-forward)))
            // Attachment point-to-metre conversion is measured, not assumed.
            let localWidth=panel.visualBounds(relativeTo:panel).extents.x
            if localWidth.isFinite && localWidth>0.00001 {panel.scale=SIMD3(repeating:0.42/localWidth)}
            panelWidth=panel.visualBounds(relativeTo:root).extents.x
        } else {panel?.isEnabled=false}
        if !frame.showTrail || frame.trailKey.isEmpty {
            trail.isEnabled=false;trail.model=nil;dashCount=0;lastTrailKey="";return
        }
        let now=CACurrentMediaTime(),reset=frame.trailKey != lastTrailKey
        if reset {trail.model=nil;trail.isEnabled=false;dashCount=0}
        guard reset || now>=nextTrailUpdate else {return}
        nextTrailUpdate=now+0.1;lastTrailKey=frame.trailKey
        let geometry=NativeReachTrailGeometry.make(points:frame.trail,segments:frame.trailSegments)
        dashCount=geometry.dashes
        guard !geometry.vertices.isEmpty else {trail.isEnabled=false;trail.model=nil;return}
        var mesh=MeshDescriptor(name:"Observed white dashed trail")
        mesh.positions=MeshBuffers.Positions(geometry.vertices)
        mesh.primitives = .triangles(geometry.indices)
        do {
            trail.model=ModelComponent(mesh:try MeshResource.generate(from:[mesh]),materials:[trailMaterial])
            trail.isEnabled=true
        } catch {trail.isEnabled=false;dashCount=0}
    }
    static func point(_ p: ReachDisplayPoint)->SIMD3<Float> {[p.x,p.y,p.z]}
}

@MainActor struct NativeReachSpace: View {
    let driver: PreviewDriver
    @State private var scene=NativeReachScene()
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissImmersiveSpace) private var dismissSpace
    var body: some View {
        RealityView { content,attachments in
            content.add(scene.root)
            if let panel=attachments.entity(for:"instruction") {scene.root.addChild(panel)}
            scene.apply(driver.displayFrame,panel:attachments.entity(for:"instruction"))
        } update: { _,attachments in
            scene.apply(driver.displayFrame,panel:attachments.entity(for:"instruction"))
        } attachments: {
            Attachment(id:"instruction") {NativeReachPanel(snapshot:driver.displayFrame?.spatialProgress)}
        }
        .task {
            driver.activate()
            var seenSpace=false
            while !Task.isCancelled {
                if driver.session.spaceIsOpen {seenSpace=true}
                if driver.session.spatialGuidanceRequested && driver.session.active && !driver.nativeWindowHidden {
                    driver.nativeWindowHidden=true;dismissWindow(id:"reach-preview")
                }
                if seenSpace && !driver.session.spaceIsOpen {
                    if driver.nativeWindowHidden {driver.nativeWindowHidden=false;if driver.session.phase != .completed || !driver.measurement.savedRecordCommitVerified {openWindow(id:"reach-preview")}}
                    await dismissSpace();return
                }
                driver.nativeSpatialDiagnostics=["dashCount":Double(scene.dashCount),"panelWidthMetres":Double(scene.panelWidth),"ballVisible":scene.ball.isEnabled ? 1:0]
                try? await Task.sleep(for:.milliseconds(33))
            }
        }
        .onDisappear {
            if driver.session.spaceIsOpen && driver.session.active {driver.session.spaceClosed()}
            if driver.nativeWindowHidden {driver.nativeWindowHidden=false;if driver.session.phase != .completed || !driver.measurement.savedRecordCommitVerified {openWindow(id:"reach-preview")}}
        }
    }
}
