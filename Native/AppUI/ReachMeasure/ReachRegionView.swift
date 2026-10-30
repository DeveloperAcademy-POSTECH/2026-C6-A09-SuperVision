import SwiftUI
import simd

struct ReachRegionView: View {
    enum Display: String, CaseIterable { case points = "관찰점", boundary = "추정 영역", space = "3D 공간" }
    enum Viewpoint: String, CaseIterable { case orbit = "입체", front = "정면", top = "위", side = "옆" }
    let report: ReachReport
    @State private var yaw: Double = -0.6
    @State private var pitch: Double = 0.25
    @State private var dragOrigin: CGSize?
    @State private var display = Display.space
    @State private var viewpoint = Viewpoint.orbit
    private var regions: [ReachRegion] { report.regionEstimates ?? [] }
    private var points: [SIMD3<Float>] { report.samples.filter { !$0.environmentConflict }.compactMap(\.headPosition).map(\.vector) }
    private var envelope: ReachEnvelope? { report.spaceEnvelope }
    var body: some View {
        ReachCard {
            VStack(alignment: .leading,spacing: 12) {
                Text("손이 움직인 영역").font(.title2.bold())
                Picker("표시",selection: $display) { ForEach(Display.allCases,id: \.self) { Text($0.rawValue).tag($0) } }.pickerStyle(.segmented)
                Picker("보는 방향",selection: $viewpoint) { ForEach(Viewpoint.allCases,id: \.self) { Text($0.rawValue).tag($0) } }.pickerStyle(.segmented)
                Canvas { context,size in
                    func rotated(_ d: SIMD3<Float>) -> SIMD3<Double> {
                        let x = Double(d.x)*cos(yaw)+Double(d.z)*sin(yaw)
                        let z = -Double(d.x)*sin(yaw)+Double(d.z)*cos(yaw)
                        return [x, Double(d.y)*cos(pitch)-z*sin(pitch),Double(d.y)*sin(pitch)+z*cos(pitch)]
                    }
                    let axis: Float = 0.3
                    let fit = points + [.zero,[axis,0,0],[0,axis,0],[0,0,-axis]]
                    let values = fit.map(rotated)
                    let minX = values.map(\.x).min() ?? 0, maxX = values.map(\.x).max() ?? 0
                    let minY = values.map(\.y).min() ?? 0, maxY = values.map(\.y).max() ?? 0
                    // One scale for all axes: perspective never stretches x/y/z separately.
                    let scale = min((size.width-110)/max(maxX-minX,0.3),(size.height-100)/max(maxY-minY,0.3))
                    func project(_ p: SIMD3<Float>) -> CGPoint {
                        let q = rotated(p)
                        return CGPoint(x: size.width/2+CGFloat(q.x-(minX+maxX)/2)*scale,
                                       y: size.height/2-CGFloat(q.y-(minY+maxY)/2)*scale)
                    }
                    let head = project(.zero)
                    let axes: [(String,SIMD3<Float>,Color)] = [("오른쪽 X",[1,0,0],.red),("위 Y",[0,1,0],.green),("앞 −Z",[0,0,-1],.cyan)]
                    for (name,direction,color) in axes {
                        let end = project(direction*axis)
                        guard hypot(end.x-head.x,end.y-head.y) > 18 else { continue }
                        var line = Path(); line.move(to: head); line.addLine(to: end)
                        context.stroke(line,with: .color(color.opacity(0.8)),lineWidth: 2)
                        for n in 1...3 {
                            let tick = project(direction*Float(n)*0.1)
                            let dx = end.x-head.x, dy = end.y-head.y, length = hypot(dx,dy)
                            var mark = Path(); mark.move(to: CGPoint(x: tick.x-dy/length*3,y: tick.y+dx/length*3))
                            mark.addLine(to: CGPoint(x: tick.x+dy/length*3,y: tick.y-dx/length*3))
                            context.stroke(mark,with: .color(color.opacity(0.7)),lineWidth: 1)
                        }
                        context.draw(Text(name).font(.caption.bold()).foregroundColor(color),at: CGPoint(x: end.x,y: end.y-12))
                    }
                    if display == .boundary {
                        for region in regions {
                            var path = Path()
                            for (i,p) in region.vertices.enumerated() {
                                if i == 0 { path.move(to: project(p.vector)) } else { path.addLine(to: project(p.vector)) }
                            }
                            path.closeSubpath()
                            context.fill(path,with: .color(ReachPalette.color(region.route).opacity(0.13)))
                            context.stroke(path,with: .color(ReachPalette.color(region.route).opacity(0.6)),style: StrokeStyle(lineWidth: 1,dash: [4,4]))
                        }
                    }
                    if display == .space, let envelope {
                        let vertices = envelope.vertices.map(\.vector)
                        let sorted = envelope.triangles.sorted { a,b in
                            a.reduce(0.0) { $0+rotated(vertices[$1]).z } < b.reduce(0.0) { $0+rotated(vertices[$1]).z }
                        }
                        let light = simd_normalize(SIMD3<Double>(-0.3,0.6,1))
                        for face in sorted {
                            let a = vertices[face[0]], b = vertices[face[1]], c = vertices[face[2]]
                            let n = simd_cross(b-a,c-a)
                            guard simd_length(n) > 0.000001 else { continue }
                            let normal = rotated(simd_normalize(n))
                            let brightness = max(0,simd_dot(normal,light))
                            let tint = Color(red: 0.18+brightness*0.16,green: 0.55+brightness*0.25,blue: 0.72+brightness*0.2)
                            var path = Path(); path.move(to: project(a)); path.addLine(to: project(b)); path.addLine(to: project(c)); path.closeSubpath()
                            context.fill(path,with: .color(tint.opacity(normal.z > 0 ? 0.38 : 0.12)))
                        }
                    }
                    let stride = max(1,report.samples.count/1500)
                    for i in Swift.stride(from: 0,to: report.samples.count,by: stride) {
                        let s = report.samples[i]
                        guard !s.environmentConflict, let p = s.headPosition else { continue }
                        let q = project(p.vector)
                        context.fill(Path(ellipseIn: CGRect(x: q.x-2,y: q.y-2,width: 4,height: 4)),with: .color(ReachPalette.color(s.route)))
                    }
                    context.stroke(Path(ellipseIn: CGRect(x: head.x-7,y: head.y-9,width: 14,height: 18)),with: .color(.white),lineWidth: 2)
                    context.draw(Text("시작 머리 · 0").font(.caption).foregroundColor(.white),at: CGPoint(x: head.x,y: head.y+19))
                }.frame(height: 360).background(.black.opacity(0.15),in: .rect(cornerRadius: 16))
                .gesture(DragGesture().onChanged { value in
                    if dragOrigin == nil { dragOrigin = CGSize(width: yaw,height: pitch) }
                    yaw = (dragOrigin?.width ?? 0)+value.translation.width*0.007
                    pitch = min(max((dragOrigin?.height ?? 0)+value.translation.height*0.007,-1.55),1.55)
                }.onEnded { _ in dragOrigin = nil; viewpoint = .orbit })
                HStack(spacing: 18) {
                    Label("오른쪽 X",systemImage: "circle.fill").foregroundStyle(.red)
                    Label("위 Y",systemImage: "circle.fill").foregroundStyle(.green)
                    Label("앞 −Z",systemImage: "circle.fill").foregroundStyle(.cyan)
                    Spacer(); Text("눈금 10 cm")
                }.font(.caption)
                if display == .space && envelope == nil {
                    Text("입체 공간을 만들 관찰이 부족해 점만 표시해요.").font(.caption).foregroundStyle(ReachTheme.muted)
                }
                Text(display == .space ? "관찰 경계를 연결한 추정 공간이에요. 색칠된 내부 전체의 도달은 확인하지 않았어요." : (display == .boundary ? "점은 실제 관찰, 면은 추정이에요. 면 안쪽 전체의 도달은 확인하지 않았어요." : "실제로 관찰한 손 위치예요. 드래그해서 돌려보세요."))
                    .font(.caption).foregroundStyle(ReachTheme.muted)
            }
        }
        .onAppear {
            #if DEBUG
            if report.isDemo && ProcessInfo.processInfo.arguments.contains("--demo-observed-space") {
                display = .space
            }
            #endif
        }
        .onChange(of: viewpoint) { _, value in
            switch value {
            case .front: yaw = 0; pitch = 0
            case .top: yaw = 0; pitch = .pi/2
            case .side: yaw = -.pi/2; pitch = 0
            case .orbit: break
            }
        }
    }
}
