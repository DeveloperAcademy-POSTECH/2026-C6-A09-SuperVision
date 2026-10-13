//
//  LifeSizeReplayView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import SwiftUI
import RealityKit

/// Physical meter coordinates are never scaled to fit the window or enlarged by a gesture.
struct LifeSizeReplayView: View {
    @Bindable var replay: PoseReplaySession
    @Environment(\.dismissWindow) private var dismissWindow
    @State private var skeleton = PoseSkeletonRenderer()
    @State private var stage = Entity()
    @State private var yaw: Float = 0
    @State private var dragStart: Float?

    var body: some View {
        GeometryReader3D { geometry in
            RealityView { content, attachments in
                content.add(stage); stage.addChild(skeleton.root)
                stage.components.set(InputTargetComponent())
                stage.components.set(HoverEffectComponent())
                stage.components.set(CollisionComponent(shapes: [.generateBox(size: [0.8, 2.1, 0.25]).offsetBy(translation: [0,1,0])]))
                if let controls = attachments.entity(for: "transport") { content.add(controls) }
                update(content: content, attachments: attachments, geometry: geometry)
            } update: { content, attachments in
                update(content: content, attachments: attachments, geometry: geometry)
            } attachments: {
                Attachment(id: "transport") {
                    VStack(spacing: 12) {
                        Text(L("관절 기록 · 실제 크기 1:1")).font(.headline)
                        Text(replay.wholeSession ? L("전체") : L("\(replay.selectedRep)회 동작")).accessibilityIdentifier("lifeSizeReplayScope")
                        HStack(spacing: 16) {
                            Button { replay.toggle() } label: {
                                Label(replay.playing ? L("일시정지") : L("재생"), systemImage: replay.playing ? "pause.fill" : "play.fill")
                            }.disabled(!replay.available).accessibilityIdentifier("lifeSizeReplayPlay")
                            Button(L("처음"), systemImage: "backward.end.fill") { replay.restart() }
                                .disabled(!replay.available).accessibilityIdentifier("lifeSizeReplayRestart")
                            Button(L("닫기"), systemImage: "xmark") { dismissWindow(id: "life-size-replay") }
                                .accessibilityIdentifier("closeLifeSizeReplay")
                        }
                        Text("\(replay.position.secondsText) / \(replay.duration.secondsText)")
                            .monospacedDigit().accessibilityIdentifier("lifeSizeReplayTime")
                        Text(L("잡아서 회전 · 시스템 핸들로 이동")).font(.caption)
                        if !replay.available { Text(L("저장된 관절 기록이 없습니다")) }
                    }.padding(20).glassBackgroundEffect().buttonStyle(.bordered).controlSize(.large)
                }
            }
            .frame(width: geometry.size.width, height: geometry.size.height)
            .frame(depth: geometry.size.depth)
            .gesture(DragGesture().targetedToEntity(stage).onChanged { value in
                if dragStart == nil { dragStart = yaw }
                yaw = (dragStart ?? yaw) + Float(value.translation.width) * 0.008
            }.onEnded { _ in dragStart = nil })
        }
        .onAppear { replay.lifeSizeOpen = true }
        .onDisappear { replay.lifeSizeOpen = false; replay.pause() }
    }

    private func update(content: RealityViewContent, attachments: RealityViewAttachments, geometry: GeometryProxy3D) {
        let bounds = content.convert(geometry.frame(in: .global), from: .global, to: .scene)
        if let recording = replay.recording, let sample = recording.sample(at: replay.position) {
            let frame = recording.normalized(sample)
            skeleton.update(frame)
            let framing = replay.framing
            stage.position = [0, -bounds.extents.y / 2 + 0.12, 0]
            skeleton.root.position = [-framing.center.x, 0, -framing.center.z]
            skeleton.root.scale = .one
            stage.orientation = simd_quatf(angle: yaw, axis: [0,1,0])
        } else { skeleton.root.isEnabled = false }
        if replay.available { skeleton.root.isEnabled = true }
        if let controls = attachments.entity(for: "transport") {
            if controls.parent == nil { content.add(controls) }
            controls.scale = SIMD3(repeating: 2)
            controls.position = [0.45, -bounds.extents.y / 2 + 0.65, min(0.5, bounds.extents.z / 3)]
        }
    }
}
