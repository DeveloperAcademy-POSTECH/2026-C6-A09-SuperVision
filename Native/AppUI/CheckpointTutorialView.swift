//
//  CheckpointTutorialView.swift
//  SuperVision
//
//  A lightweight, spatial tutorial shown at the first rope checkpoint.
//

import SwiftUI

struct DevelopmentCheckpointTutorialWindow: View {
    @Environment(\.dismissWindow) private var dismissWindow
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var page = 0
    @State private var isVisible = false

    private var pages: [CheckpointTutorialPage] { CheckpointTutorialPage.all }

    var body: some View {
        CheckpointTutorialCard(page: $page, pages: pages, onDismiss: dismiss)
            .frame(width: 750, height: 700)
            .opacity(isVisible ? 1 : 0)
            .scaleEffect(reduceMotion || isVisible ? 1 : 0.96)
            .animation(reduceMotion ? nil : .spring(duration: 0.38, bounce: 0.12), value: isVisible)
            .persistentSystemOverlays(.hidden)
            .onAppear { isVisible = true }
    }

    private func dismiss() {
        AppAudio.shared.playButton()
        isVisible = false
        let delay = reduceMotion ? 0 : 0.16
        DispatchQueue.main.asyncAfter(deadline: .now() + delay) {
            dismissWindow(id: "development-checkpoint-tutorial")
            UserDefaults.standard.set(true, forKey: "DYNO.Development.checkpointTutorialCompleted")
        }
    }
}

/// Title help shares the tutorial artwork without changing checkpoint completion.
struct TitleTutorialView: View {
    @State private var page = 0
    let onDismiss: () -> Void

    var body: some View {
        CheckpointTutorialCard(page: $page, pages: CheckpointTutorialPage.all,
                               onDismiss: { AppAudio.shared.playButton(); onDismiss() },
                               completionTitle: dynoText("닫기", "Close"))
            .frame(width: 750, height: 700)
    }
}

struct CheckpointTutorialPage: Identifiable {
    let id: Int
    let message: String
    let artwork: String

    var artworkDescription: String {
        switch id {
        case 0: dynoText("손목 위에 남은 시간과 일시정지 버튼이 표시됩니다.", "Your wrist shows the time left and a pause button.")
        case 1: dynoText("반대 손으로 타이머 옆 일시정지 버튼을 핀치하는 모습입니다.", "Pinch the pause button next to the timer with your other hand.")
        default: dynoText("별 아이템은 10점을, 시계 아이템은 10초를 더합니다.", "Stars add 10 points. Clocks add 10 seconds.")
        }
    }

    static var all: [Self] { [
        Self(id: 0, message: dynoText("어느 손이든 시계를 보듯 손목을 바라보면,\n남은 시간을 확인할 수 있어요.", "Look at either wrist to see how much time is left."), artwork: "CheckpointTutorialTimer"),
        Self(id: 1, message: dynoText("타이머 옆의 일시정지 버튼을\n핀치하면 게임을 잠시 멈출 수 있어요.", "Pinch the button beside the timer to pause."), artwork: "CheckpointTutorialPinch"),
        Self(id: 2, message: dynoText("체크포인트에 도착했어요.\n편한 속도로 다음 구간을 이어가 보세요.", "You reached a checkpoint.\nTake the next section at your own pace."), artwork: "CheckpointTutorialSummit")
    ] }
}

struct CheckpointTutorialCard: View {
    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @AccessibilityFocusState private var headingFocused: Int?
    @Binding var page: Int
    let pages: [CheckpointTutorialPage]
    let onDismiss: () -> Void
    var completionTitle = dynoText("등반 시작하기", "Start climbing")

    var body: some View {
        VStack(spacing: 0) {
            TabView(selection: $page) {
                ForEach(pages) { item in
                    tutorialPage(item).tag(item.id)
                }
            }
            .tabViewStyle(.page(indexDisplayMode: .never))
            .frame(maxHeight: .infinity)
            .accessibilityIdentifier("tutorial.pages")

            HStack(spacing: 10) {
                ForEach(pages) { item in
                    Capsule()
                        .fill(item.id == page ? .white : .white.opacity(0.23))
                        .frame(width: item.id == page ? 20 : 8, height: 8)
                        .animation(reduceMotion ? nil : .easeInOut(duration: 0.2), value: page)
                }
            }
            // Expand the invisible accessibility target upward into the
            // content area, keeping the original 8pt visual row and gap.
            .frame(minWidth: 60, minHeight: 60, alignment: .bottom)
            .contentShape(Rectangle())
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(dynoText("튜토리얼 페이지", "Tutorial page"))
            .accessibilityValue("\(page + 1) / \(pages.count)")
            .accessibilityIdentifier("tutorial.pageIndicator")
            .accessibilityAdjustableAction { direction in
                switch direction {
                case .increment: selectPage(page + 1)
                case .decrement: selectPage(page - 1)
                @unknown default: break
                }
            }
            .frame(height: 8, alignment: .bottom)

            Button(action: page == pages.count - 1 ? onDismiss : showLastPage) {
                Text(page == pages.count - 1 ? completionTitle : dynoText("건너뛰기", "Skip"))
                    .font(.title3)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 20)
            }
            .buttonStyle(.bordered)
            .buttonBorderShape(.capsule)
            .controlSize(.large)
            .accessibilityIdentifier("tutorial.continue")
            .accessibilityHint(page == pages.count - 1 ? dynoText("튜토리얼을 닫습니다", "Closes the tutorial") : dynoText("마지막 안내로 이동합니다", "Goes to the last page"))
            .padding(.top, 18)
        }
        .foregroundStyle(.white)
        // Keep the inset inside the glass so both the heading and the button
        // sit 30pt from the visible surface, not from a transparent window edge.
        .padding(30)
        .glassBackgroundEffect(in: RoundedRectangle(cornerRadius: 44, style: .continuous))
        .clipShape(RoundedRectangle(cornerRadius: 44, style: .continuous))
        .onChange(of: page) { _, newPage in headingFocused = newPage }
        .transaction { transaction in
            if reduceMotion { transaction.animation = nil; transaction.disablesAnimations = true }
        }
    }

    private func showLastPage() {
        selectPage(pages.count - 1)
    }

    private func selectPage(_ destination: Int) {
        guard pages.indices.contains(destination) else { return }
        withAnimation(reduceMotion ? nil : .easeInOut(duration: 0.24)) {
            page = destination
        }
    }

    @ViewBuilder
    private func tutorialPage(_ item: CheckpointTutorialPage) -> some View {
        if typeSize.isAccessibilitySize {
            ScrollView {
                pageContents(item)
            }
            .accessibilityIdentifier("tutorial.scroll.\(item.id)")
        } else {
            pageContents(item)
        }
    }

    private func pageContents(_ item: CheckpointTutorialPage) -> some View {
        VStack(spacing: 0) {
            Text(item.message)
                .font(.title)
                .fontWeight(.bold)
                .multilineTextAlignment(.center)
                .lineSpacing(5)
                .frame(maxWidth: .infinity)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
                .accessibilityFocused($headingFocused, equals: item.id)
                .accessibilityIdentifier("tutorial.heading.\(item.id)")

            Spacer(minLength: 0)

            Group {
                if DynoLanguage.isEnglish && item.id == 2 {
                    VStack(alignment: .leading, spacing: 24) {
                        Label("10 points", systemImage: "star.fill")
                        Label("10 seconds", systemImage: "stopwatch.fill")
                    }
                    .font(.system(size: 34, weight: .semibold))
                    .minimumScaleFactor(0.75)
                } else {
                    Image(item.artwork).resizable().renderingMode(.original).scaledToFit()
                }
            }
            .frame(width: 360, height: 330)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(item.artworkDescription)
            .accessibilityIdentifier("tutorial.artwork.\(item.id)")

            // The original SVG contains outlined lettering. Repeat its reward
            // information as scalable text only at accessibility text sizes.
            if typeSize.isAccessibilitySize && item.id == 2 {
                Text(dynoText("별 +10점 · 시계 +10초", "Star +10 points · Clock +10 sec"))
                    .font(.body)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityHidden(true) // Already included in the image description.
            }

            Spacer(minLength: 0)
        }
    }
}

#if DEBUG
#Preview("Checkpoint tutorial") {
    @Previewable @State var page = 0
    CheckpointTutorialCard(page: $page, pages: CheckpointTutorialPage.all, onDismiss: {})
        .frame(width: 750, height: 700)
}

#Preview("Checkpoint tutorial · Largest text") {
    @Previewable @State var page = 0
    CheckpointTutorialCard(page: $page, pages: CheckpointTutorialPage.all, onDismiss: {})
        .frame(width: 750, height: 700)
        .environment(\.dynamicTypeSize, .accessibility5)
}
#endif
