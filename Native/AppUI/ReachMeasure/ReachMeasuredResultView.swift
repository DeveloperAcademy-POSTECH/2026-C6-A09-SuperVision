import SwiftUI

struct ReachMeasuredResultView: View {
    let record: ReachRawRecord
    let result: ReachWorkspaceResult
    let buttonTitle: String
    let launchError: String?
    let onContinue: () -> Void
    @State private var review = ReachPathReview.shared

    private let labels = ["좌우 이동 폭", "옆으로 올린 높이", "앞으로 올린 높이"]
    private let colors = [Color(red: 0.55, green: 0.91, blue: 0.95),
                          Color(red: 1, green: 0.57, blue: 0.54),
                          Color(red: 0.77, green: 0.65, blue: 0.99)]

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            Text("이번에 \(result.affectedSide == .left ? "왼손" : "오른손")이 움직인 자리")
                .font(.title2.bold())
                .accessibilityAddTraits(.isHeader)
            VStack(spacing: 4) {
                ForEach(labels.indices, id: \.self) { index in
                    let cm = review.result?.paths[index].centimeters
                    Button {
                        review.selection = index
                    } label: {
                        HStack(spacing: 12) {
                            Circle().fill(colors[index]).frame(width: 13, height: 13)
                            Text(labels[index])
                            Spacer(minLength: 8)
                            Text(cm.map { "\($0) cm" } ?? "기록 없음").monospacedDigit().bold()
                        }
                        .padding(.horizontal, 16)
                        .frame(minHeight: 44)
                        .background(.white.opacity(review.selection == index ? 0.21 : 0), in: .capsule)
                        .contentShape(.interaction, Capsule())
                        .contentShape(.hoverEffect, Capsule())
                    }
                    .buttonStyle(.plain).hoverEffect(.highlight).disabled(cm == nil)
                    .accessibilityAddTraits(review.selection == index ? .isSelected : [])
                }
            }
            if !review.inOriginalSpace {
                Text("원래 측정 공간을 벗어나 수치만 표시합니다.").font(.footnote)
            }
            Button(action: onContinue) {
                Text(buttonTitle).font(.title3.bold()).frame(maxWidth: .infinity)
            }
            .buttonStyle(.bordered).buttonBorderShape(.capsule).controlSize(.large)
            .accessibilityIdentifier("reach.finish-measurement")
            if let launchError {
                Text(launchError).font(.footnote).foregroundStyle(.secondary)
            }
        }
        .padding(24)
        .frame(width: 360)
        .fixedSize(horizontal: false, vertical: true)
        .glassBackgroundEffect(in: .rect(cornerRadius: 32))
        .onAppear {
            if review.result?.key != record.attemptID + "/" + result.generatedAt {
                review.prepare(record: record, result: result, inOriginalSpace: false)
            }
        }
    }
}
