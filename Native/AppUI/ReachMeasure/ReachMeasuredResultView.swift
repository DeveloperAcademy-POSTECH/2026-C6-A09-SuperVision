import SwiftUI

enum ReachResultActionState: Equatable {
    case ready
    case loading(String)
    case blocked(String)

    var canContinue: Bool {
        if case .ready = self { return true }
        return false
    }

    var loadingMessage: String? {
        if case let .loading(message) = self { return message }
        return nil
    }

    var blockedMessage: String? {
        if case let .blocked(message) = self { return message }
        return nil
    }
}

struct ReachMeasuredResultView: View {
    @Environment(\.dynamicTypeSize) private var typeSize
    let record: ReachRawRecord
    let result: ReachWorkspaceResult
    let buttonTitle: String
    let actionState: ReachResultActionState
    let launchError: String?
    let onRetrySave: (() -> Void)?
    let onContinue: () -> Void
    @State private var review = ReachPathReview.shared

    private var bilateral: Bool { result.measurementProtocol == .bilateralContinuousV1 }
    private var labels: [String] {
        bilateral ? ["왼손이 올라간 높이", "오른손이 올라간 높이"] : ["좌우 이동 폭", "옆으로 올린 높이", "앞으로 올린 높이"]
    }
    private let colors = [Color(red: 0.55, green: 0.91, blue: 0.95),
                          Color(red: 1, green: 0.57, blue: 0.54),
                          Color(red: 0.77, green: 0.65, blue: 0.99)]

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            Text(bilateral ? "양손이 움직인 자리" : (result.measuredHand.map { "이번에 \($0.title)이 움직인 자리" } ?? "측정한 손이 움직인 자리"))
                .font(.title2.bold())
                .accessibilityAddTraits(.isHeader)
            VStack(spacing: 4) {
                ForEach(labels.indices, id: \.self) { index in
                    let cm = review.result.flatMap { $0.paths.indices.contains(index) ? $0.paths[index].centimeters : nil }
                    Button {
                        review.selection = index
                    } label: {
                        HStack(spacing: 12) {
                            Circle().fill(colors[index]).frame(width: 13, height: 13).accessibilityHidden(true)
                            Text(labels[index])
                            Spacer(minLength: 8)
                            Text(cm.map { "\($0) cm" } ?? "기록 없음").monospacedDigit().bold()
                        }
                        .padding(.horizontal, 16)
                        .frame(minHeight: 60)
                        .background(.white.opacity(review.selection == index ? 0.21 : 0), in: .capsule)
                        .contentShape(.interaction, Capsule())
                        .contentShape(.hoverEffect, Capsule())
                    }
                    .buttonStyle(.plain).hoverEffect(.highlight).disabled(cm == nil)
                    .accessibilityLabel(labels[index])
                    .accessibilityValue(cm.map { "\($0)센티미터" } ?? "기록 없음")
                    .accessibilityAddTraits(review.selection == index ? .isSelected : [])
                }
            }
            if !review.inOriginalSpace && !review.wasRenderedInOriginalSpace {
                Text("공간 좌표를 다시 확인할 수 없어 가동범위 수치만 표시합니다.")
                    .font(.footnote)
            }
            Button(action: onContinue) {
                HStack(spacing: 8) {
                    if actionState.loadingMessage != nil { ProgressView().controlSize(.small) }
                    Text(actionState.loadingMessage == nil ? buttonTitle : "준비 중…")
                }
                .font(.title3.bold())
                .frame(maxWidth: .infinity)
            }
            .buttonStyle(.bordered)
            .buttonBorderShape(.capsule)
            .controlSize(.large)
            .disabled(!actionState.canContinue)
            .accessibilityIdentifier("reach.finish-measurement")
            if let message = actionState.loadingMessage {
                Label(message, systemImage: "arrow.triangle.2.circlepath")
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            if let message = actionState.blockedMessage {
                VStack(alignment: .leading, spacing: 8) {
                    Label(message, systemImage: "externaldrive.badge.exclamationmark")
                        .font(.footnote)
                    if let onRetrySave {
                        Button("저장 다시 시도", action: onRetrySave)
                            .buttonStyle(.bordered)
                    }
                }
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            }
            if let launchError {
                VStack(alignment: .leading, spacing: 6) {
                    Label("게임을 시작하지 못했어요", systemImage: "exclamationmark.triangle")
                        .font(.footnote.weight(.semibold))
                    Text(launchError).font(.footnote)
                    Text("측정 결과는 저장되어 있어요. 준비가 되면 다시 게임 시작하기를 눌러주세요.")
                        .font(.caption2)
                }
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(24)
        .frame(width: typeSize.isAccessibilitySize ? 600 : 360)
        .fixedSize(horizontal: false, vertical: true)
        .glassBackgroundEffect()
        .onAppear {
            if review.result?.key != record.attemptID + "/" + result.generatedAt {
                review.prepare(record: record, result: result, inOriginalSpace: false)
            }
        }
    }
}
