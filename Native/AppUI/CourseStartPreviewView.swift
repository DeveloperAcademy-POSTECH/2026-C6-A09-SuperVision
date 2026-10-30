import SwiftUI
import Combine

// Separate synthetic-data workflow; enabled only in the dedicated simulator export.
struct CourseStartPreviewView: View {
    @State private var phase = 0
    @State private var countdown = 0
    @State private var count = 0
    @State private var pending = false
    private let timer = Timer.publish(every: 0.1, on: .main, in: .common).autoconnect()
    var body: some View {
        VStack(spacing: 22) {
            Text("코스 시작").font(.largeTitle.bold())
            Label("모의 측정 데이터 · 개발용", systemImage: "testtube.2").foregroundStyle(.orange)
            if ProcessInfo.processInfo.arguments.contains("--course-preview-test") { Text("자동 흐름 검증 실행 중").font(.caption) }
            switch phase {
            case 0:
                Text("측정 결과를 선택하세요")
                Text("개발 중에는 K의 합성 측정 결과로 게임 시작 흐름을 확인할 수 있어요.").foregroundStyle(.secondary)
                Button("모의 측정 결과 사용") { send(1) }.buttonStyle(.borderedProminent).disabled(pending)
            case 5:
                Image(systemName: "checkmark.circle.fill").font(.system(size: 48)).foregroundStyle(.green)
                Text("측정 결과 준비 완료").font(.title2)
                Text("양팔 · 합성 측정 결과\n실제 사용자 측정값이 아닙니다.").multilineTextAlignment(.center)
                Button("게임 시작") { send(2) }.buttonStyle(.borderedProminent).disabled(pending)
                Button("다시 선택") { send(4) }.disabled(pending)
            case 1:
                ProgressView("코스를 준비하고 있어요")
            case 2:
                Text("곧 시작해요").font(.title2)
                Text("\(countdown)").font(.system(size: 90, weight: .bold)).monospacedDigit()
            case 3:
                Text("시작!").font(.largeTitle.bold())
                Text("임시 홀드 \(count)/5 완료")
                Button("테스트 · 다음 홀드 확인") { send(3) }.disabled(pending || count >= 5)
                if count >= 5 { Text("연습 완료").foregroundStyle(.green) }
                Button("처음으로") { send(4) }.disabled(pending)
            default:
                Text("코스를 준비하지 못했어요").foregroundStyle(.red)
                Button("다시 선택") { send(4) }.disabled(pending)
            }
        }
        .padding(36).frame(width: 560, height: 430)
        .task {
            guard ProcessInfo.processInfo.arguments.contains("--course-preview-test") else { return }
            try? await Task.sleep(for: .seconds(3))
            send(1)
            try? await Task.sleep(for: .seconds(3))
            if phase == 5 { send(2) }
            try? await Task.sleep(for: .seconds(6))
            if phase == 3 {
                for _ in 0..<5 { send(3); try? await Task.sleep(for: .seconds(1)) }
                try? await Task.sleep(for: .seconds(2)); send(4)
            }
        }
        .onReceive(timer) { _ in
            let d = UserDefaults.standard
            phase = d.integer(forKey: "RC.CoursePreview.phase")
            countdown = d.integer(forKey: "RC.CoursePreview.countdown")
            count = d.integer(forKey: "RC.CoursePreview.count")
            pending = d.object(forKey: "RC.CoursePreview.command") != nil
        }
    }
    private func send(_ command: Int) {
        pending = true
        UserDefaults.standard.set(command, forKey: "RC.CoursePreview.command")
    }
}
