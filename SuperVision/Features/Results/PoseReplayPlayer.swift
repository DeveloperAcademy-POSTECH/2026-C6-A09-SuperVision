//
//  PoseReplayPlayer.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI
import RealityKit
import QuartzCore

struct PoseReplayPlayer: View {
    var recording: PoseRecording?
    var reps: [RepMetrics]
    var selectedRep: Int
    private let framing: (center: SIMD3<Float>, radius: Float)
    init(recording: PoseRecording?, reps: [RepMetrics], selectedRep: Int) {
        self.recording=recording; self.reps=reps; self.selectedRep=selectedRep
        framing=recording?.replayFraming() ?? ([0,0.85,0],1)
    }
    @State private var playing = false
    @State private var position = 0.0
    @State private var wholeSession = true
    @State private var yaw: Double = 0
    @State private var pitch: Double = 0
    @State private var zoom: Double = 1
    private var duration: Double { recording?.duration ?? 0 }
    private var range: ClosedRange<Double> {
        guard !wholeSession, let index = reps.firstIndex(where: { $0.number == selectedRep }) else { return 0...max(0.01,duration) }
        let start = min(duration,reps.prefix(index).reduce(0) { $0+$1.duration })
        return start...max(start+0.01,min(duration,start+reps[index].duration))
    }
    private var available: Bool { recording?.frames.isEmpty == false }
    var body: some View {
        VStack(spacing:12) {
            HStack {
                Text(L("관절 기록 · 3D 재생")).font(AppStyle.semibold(18))
                Spacer()
                Text(wholeSession ? L("전체"):L("\(selectedRep)회 동작"))
                    .font(AppStyle.caption).accessibilityIdentifier("replayScope")
                if !wholeSession {
                    Button(L("전체 보기")) { wholeSession=true; playing=false; position=0 }
                        .accessibilityIdentifier("replayWholeSession")
                }
            }
            ZStack {
                RoundedRectangle(cornerRadius:14).fill(Color(white:0.13))
                if let recording, let frame = recording.sample(at:position) {
                    RecordedPoseView(frame:recording.normalized(frame),joints:true,bones:true,bodyShape:false,
                        framing:framing,yaw:$yaw,pitch:$pitch,zoom:$zoom)
                } else {
                    Text(L("저장된 관절 기록이 없습니다")).font(AppStyle.label).foregroundStyle(.white)
                }
            }.frame(height:300).clipped()
                .accessibilityElement(children:.ignore)
                .accessibilityLabel(L("기록된 환자 관절 3D 모델"))
                .accessibilityIdentifier("recordedPoseViewport")
                .accessibilityValue(String(format:L("회전 %.0f° · 기울기 %.0f° · 확대 %.2f×"),yaw*180 / .pi,pitch*180 / .pi,zoom))
            HStack(spacing:16) {
                Button { if position >= range.upperBound { position=range.lowerBound }; playing.toggle() } label: {
                    Label(playing ? L("일시정지"):L("재생"),systemImage:playing ? "pause.fill":"play.fill")
                }.disabled(!available).accessibilityIdentifier("playReplay")
                if available {
                    Button(L("처음"),systemImage:"backward.end.fill") { playing=false; position=range.lowerBound }
                        .accessibilityIdentifier("restartReplay")
                    Spacer()
                    Menu(L("시점"),systemImage:"view.3d") {
                        Button(L("정면")) { yaw=0; pitch=0 }.accessibilityIdentifier("replayViewFront")
                        Button(L("측면")) { yaw = .pi/2; pitch=0 }.accessibilityIdentifier("replayViewSide")
                        Button(L("후면")) { yaw = .pi; pitch=0 }.accessibilityIdentifier("replayViewBack")
                        Divider()
                        Button(L("시점 초기화")) { yaw=0; pitch=0; zoom=1 }.accessibilityIdentifier("resetReplayView")
                    }.accessibilityIdentifier("replayViewMenu")
                }
            }
            if available {
                Slider(value:Binding(get:{ position },set:{ position=min(range.upperBound,max(range.lowerBound,$0)) }),in:range,onEditingChanged:{ if $0 { playing=false } })
                    .accessibilityLabel(L("관절 기록 탐색")).accessibilityIdentifier("replaySeek")
                HStack {
                    Text("\(position.secondsText) / \(duration.secondsText) · \(playing ? L("재생 중"):L("정지"))")
                        .monospacedDigit().accessibilityIdentifier("replayTransportStatus")
                    Spacer()
                    Text(L("잡아서 회전 · 두 손으로 확대")).foregroundStyle(.secondary)
                }.font(AppStyle.caption)
            }
        }
        .onChange(of:selectedRep) { _,_ in wholeSession=false; playing=false; position=range.lowerBound }
        .onDisappear { playing=false }
        .task(id:playing) {
            guard playing, available else { return }
            var last = CACurrentMediaTime()
            while !Task.isCancelled {
                try? await Task.sleep(for:.milliseconds(33))
                guard !Task.isCancelled else { return }
                let now = CACurrentMediaTime(), next = position+(now-last); last=now
                if next >= range.upperBound { position=range.upperBound; playing=false; return }
                position=next
            }
        }
    }
}

private struct RecordedPoseView: View {
    var frame: PoseFrame
    var joints: Bool, bones: Bool, bodyShape: Bool
    var framing: (center: SIMD3<Float>, radius: Float)
    @Binding var yaw: Double
    @Binding var pitch: Double
    @Binding var zoom: Double
    @State private var skeleton = PoseSkeletonRenderer()
    @State private var target = Entity()
    @State private var layoutBounds = ModelEntity()
    @State private var dragOrigin: SIMD2<Double>?
    @State private var zoomOrigin: Double?
    var body: some View {
        GeometryReader3D { geometry in
            RealityView { content in
                content.add(target); target.addChild(skeleton.root)
                var layoutMaterial = UnlitMaterial(color:.clear)
                layoutMaterial.blending = .transparent(opacity:0.0)
                layoutMaterial.readsDepth=false; layoutMaterial.writesDepth=false
                layoutBounds.model = ModelComponent(mesh:.generateSphere(radius:framing.radius),materials:[layoutMaterial])
                layoutBounds.components.set(OpacityComponent(opacity:0))
                target.addChild(layoutBounds)
                target.components.set(InputTargetComponent())
                target.components.set(HoverEffectComponent())
                update(bounds:content.convert(geometry.frame(in:.local),from:.local,to:.scene))
            } update: { content in
                update(bounds:content.convert(geometry.frame(in:.local),from:.local,to:.scene))
            }
            .centeredReplayLayout()
        }.frame(depth:0)
        .gesture(DragGesture(minimumDistance:4).targetedToEntity(target).onChanged { value in
            if dragOrigin == nil { dragOrigin=[yaw,pitch] }
            if let start=dragOrigin {
                yaw=start.x+Double(value.translation.width)*0.008
                pitch=min(.pi/3,max(-.pi/3,start.y+Double(value.translation.height)*0.008))
            }
        }.onEnded { _ in dragOrigin=nil })
        .simultaneousGesture(MagnifyGesture().targetedToEntity(target).onChanged { value in
            if zoomOrigin == nil { zoomOrigin=zoom }
            zoom=min(1.6,max(0.65,(zoomOrigin ?? 1)*value.magnification))
        }.onEnded { _ in zoomOrigin=nil })
        .accessibilityLabel(L("저장된 환자 관절 3D 모델"))
    }
    private func update(bounds: BoundingBox) {
        var centered = frame
        centered.joints = frame.joints.map { joint in
            var joint=joint; joint.position=PoseVector(joint.position.simd-framing.center); return joint
        }
        skeleton.update(centered,joints:joints,bones:bones,body:bodyShape)
        let size = min(bounds.extents.x,bounds.extents.y)
        let scale = size*0.29/framing.radius*Float(zoom)
        target.position = .zero
        // Both visible geometry and its input surface stay inside the player's rectangle.
        skeleton.root.position.z = framing.radius*scale+0.002
        target.components.set(CollisionComponent(shapes:[.generateBox(size:[bounds.extents.x*0.94,bounds.extents.y*0.94,0.005])]))
        skeleton.root.scale=SIMD3(repeating:scale)
        // Symmetric invisible layout bounds preserve the orbit pivot without shifting the
        // reconstructed body behind the SwiftUI background when RealityView centers depth.
        layoutBounds.scale=SIMD3(repeating:scale*2.05)
        skeleton.root.orientation=simd_quatf(angle:Float(pitch),axis:[1,0,0])*simd_quatf(angle:Float(yaw),axis:[0,1,0])
    }
}

private extension View {
    @ViewBuilder func centeredReplayLayout() -> some View {
        if #available(visionOS 26.0, *) { realityViewLayoutBehavior(.centered) }
        else { self }
    }
}
