import SwiftUI

struct TrackingGapSummary: View {
    let gaps: [TrackingGap]
    var body: some View {
        if !gaps.isEmpty {
            ReachCard {
                VStack(alignment: .leading, spacing: 12) {
                    Label("추적 미확인 구간", systemImage: "exclamationmark.circle")
                        .font(.headline).foregroundStyle(ReachTheme.amber)
                    Text("이 부분은 추적이 끊겨 확인하지 못함").font(.callout)
                    ForEach(ReachRoute.allCases) { route in
                        let values = gaps.filter { $0.route == route }
                        if !values.isEmpty {
                            HStack {
                                Text(route.title)
                                Spacer()
                                Text("\(values.count)회 · \(values.reduce(0) { $0+$1.duration }, specifier: "%.1f")초")
                                    .monospacedDigit()
                            }.font(.callout)
                        }
                    }
                    DisclosureGroup("누락 시점 보기") {
                        VStack(alignment: .leading, spacing: 10) {
                            Text("시간은 측정 시작 후 경과 시간이에요. 누락된 공간 위치는 알 수 없어요.")
                            ForEach(gaps) { gap in
                                Text("\(gap.route.title) · \(gap.startTime, specifier: "%.1f")–\(gap.endTime, specifier: "%.1f")초 · \(gap.reasons.map(\.title).joined(separator: ", "))")
                            }
                        }.font(.caption).foregroundStyle(ReachTheme.muted).padding(.top, 8)
                    }
                }
            }
        }
    }
}
