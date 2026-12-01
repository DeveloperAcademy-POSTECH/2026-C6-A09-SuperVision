import SwiftUI

// Reference proportions: 500×64 menu buttons, 750×660 picker,
// 30pt panel inset, 80pt rows and a 64pt bottom action.
enum ProductionTitleLayout {
    static let windowWidth: CGFloat = 960
    static let titleHeight: CGFloat = 458
    static let menuWidth: CGFloat = 500
    static let menuSpacing: CGFloat = 20
    static let symbolTextSpacing: CGFloat = 12
    static let buttonHeight: CGFloat = 64
    static let panelWidth: CGFloat = 750
    static let panelHeight: CGFloat = 660
    static let panelCornerRadius: CGFloat = 36
    static let rowPadding: CGFloat = 24
    static let rowHeight: CGFloat = 80
    static let rowCornerRadius: CGFloat = 12
}

/// Shared by the production launcher and its isolated visual preview.
struct ProductionMenuActions: View {
    @ScaledMetric(relativeTo: .title3) private var actionHeight = ProductionTitleLayout.buttonHeight
    let measurementDate: Date?
    let canStart: Bool
    let onPlay: () -> Void
    let onMeasure: () -> Void
    let onTutorial: () -> Void
    let onSettings: () -> Void

    var body: some View {
        VStack(spacing: ProductionTitleLayout.menuSpacing) {
            action(DynoLanguage.localized("게임하기"), symbol: "play.fill", perform: onPlay)
                .disabled(!canStart || measurementDate == nil)
                .accessibilityHint(DynoLanguage.localized("최근 유효한 측정으로 게임을 시작합니다"))
            action(DynoLanguage.localized("측정하기"), detail: measurementDate.map(Self.measurementDetail),
                   symbol: "square.and.pencil", perform: onMeasure)
                .disabled(!canStart)
                .accessibilityHint(DynoLanguage.localized("가동범위를 다시 측정합니다. 완료 전까지 기존 측정을 유지합니다"))
            HStack(spacing: ProductionTitleLayout.menuSpacing) {
                Spacer()
                icon(DynoLanguage.localized("튜토리얼"), symbol: "questionmark.circle.fill", perform: onTutorial)
                icon(DynoLanguage.localized("설정"), symbol: "gear", perform: onSettings)
            }
        }
    }

    private static func measurementDetail(_ date: Date) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: DynoLanguage.code)
        formatter.dateFormat = DynoLanguage.isEnglish ? "MMM d" : "MM.dd"
        return DynoLanguage.formatted("(%1$@ 측정 사용중)", formatter.string(from: date))
    }

    private func action(_ title: String, detail: String? = nil, symbol: String,
                        perform: @escaping () -> Void) -> some View {
        Button(action: perform) {
            HStack(spacing: ProductionTitleLayout.symbolTextSpacing) {
                Image(systemName: symbol)
                    .accessibilityHidden(true)
                Text("\(Text(title).bold())\(detail.map { " " + $0 } ?? "")")
                    .multilineTextAlignment(.leading)
            }
                .font(.title3)
                .padding(.horizontal, 24)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        }
        .buttonStyle(.bordered)
        .buttonBorderShape(.capsule)
        .controlSize(.large)
        .frame(height: max(ProductionTitleLayout.buttonHeight, actionHeight))
        .glassBackgroundEffect(in: .capsule)
        .contentShape(.hoverEffect, Capsule())
    }

    private func icon(_ title: String, symbol: String, perform: @escaping () -> Void) -> some View {
        Button(action: perform) {
            Image(systemName: symbol)
                .font(.system(size: 32))
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .buttonStyle(.bordered)
        .buttonBorderShape(.circle)
        .frame(width: ProductionTitleLayout.buttonHeight, height: ProductionTitleLayout.buttonHeight)
        .glassBackgroundEffect(in: .circle)
        .contentShape(.hoverEffect, Circle())
        .accessibilityLabel(title)
    }
}

struct SavedMeasurementRow: Identifiable {
    let id: String
    let title: String
    let accessibilityDetail: String
    let isRecent: Bool

    static func title(for date: Date) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: DynoLanguage.code)
        formatter.setLocalizedDateFormatFromTemplate("yMMMdjm")
        return formatter.string(from: date) + DynoLanguage.localized(" 측정값")
    }
}

enum MeasurementDeletionScope { case selected, listed }

struct SavedMeasurementPicker: View {
    @ScaledMetric(relativeTo: .title3) private var rowHeight = ProductionTitleLayout.rowHeight
    @ScaledMetric(relativeTo: .title3) private var actionHeight = ProductionTitleLayout.buttonHeight
    let rows: [SavedMeasurementRow]
    @Binding var selection: String?
    @Binding var managementActionsPresented: Bool
    @State private var requestedDeletion: MeasurementDeletionScope?
    var isLoading = false
    var error: String?
    let onBack: () -> Void
    let onLoad: () -> Void
    let onDelete: (MeasurementDeletionScope) -> Void
    let onRetry: () -> Void
    private let accent = Color(.sRGB, red: 184.0 / 255, green: 1, blue: 0, opacity: 1) // #B8FF00
    private let badgeBackground = Color(.sRGB, red: 47.0 / 255, green: 48.0 / 255, blue: 48.0 / 255, opacity: 1) // #2F3030

    var body: some View {
        VStack(spacing: 0) {
            ZStack {
                Text(DynoLanguage.localized("가동범위를 선택해주세요."))
                    .font(.title.weight(.semibold))
                    .padding(.horizontal, 68)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityAddTraits(.isHeader)
                HStack {
                    Button(action: onBack) {
                        Image(systemName: "chevron.backward").frame(width: 60, height: 60)
                    }
                        .accessibilityLabel(DynoLanguage.localized("뒤로"))
                    Spacer()
                    Button { managementActionsPresented = true } label: {
                        Image(systemName: "ellipsis").frame(width: 60, height: 60)
                    }
                    .accessibilityLabel(DynoLanguage.localized("측정 데이터 관리"))
                    .popover(isPresented: $managementActionsPresented, arrowEdge: .top) {
                        VStack(alignment: .leading, spacing: 0) {
                            Button(role: .destructive) {
                                requestedDeletion = .selected
                                managementActionsPresented = false
                            } label: {
                                Label(DynoLanguage.localized("선택한 기록 삭제"), systemImage: "trash")
                                    .padding(16)
                            }
                            .disabled(selection == nil || isLoading || error != nil)
                            Divider()
                            Button(role: .destructive) {
                                requestedDeletion = .listed
                                managementActionsPresented = false
                            } label: {
                                Label(DynoLanguage.localized("목록의 기록 모두 삭제"), systemImage: "trash")
                                    .padding(16)
                            }
                            .disabled(rows.isEmpty || isLoading || error != nil)
                        }
                        .font(.title3)
                        .buttonStyle(.plain)
                        .foregroundStyle(.red)
                        .padding(8)
                        .fixedSize()
                        .onDisappear {
                            // Present the confirmation only after the menu closes.
                            guard let scope = requestedDeletion else { return }
                            requestedDeletion = nil
                            onDelete(scope)
                        }
                    }
                }
                .font(.title3)
                .buttonStyle(ReferenceCircleButtonStyle())
            }
            .frame(minHeight: 60)
            .padding(.bottom, 40)

            if isLoading {
                Spacer()
                ProgressView(DynoLanguage.localized("측정 데이터를 확인하고 있어요"))
                Spacer()
            } else if let error {
                Spacer()
                Text(error).multilineTextAlignment(.center).foregroundStyle(.secondary)
                Button(DynoLanguage.localized("다시 시도"), action: onRetry).font(.title3).padding(.top, 16)
                Spacer()
            } else if rows.isEmpty {
                Spacer()
                Text(DynoLanguage.localized("불러올 측정 데이터가 없어요"))
                    .font(.title3)
                Text(DynoLanguage.localized("새 게임에서 가동범위를 먼저 측정해주세요."))
                    .foregroundStyle(.secondary).padding(.top, 12)
                Spacer()
            } else {
                ScrollView {
                    VStack(spacing: 16) {
                        ForEach(rows) { row in
                            measurementButton(row)
                        }
                    }
                }
            }

            Button(action: onLoad) {
                Text(DynoLanguage.localized("불러오기"))
                    .font(.title3.bold())
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            .buttonStyle(.bordered)
            .buttonBorderShape(.capsule)
            .controlSize(.large)
            .frame(height: max(ProductionTitleLayout.buttonHeight, actionHeight))
            .disabled(selection == nil || isLoading || error != nil)
            .padding(.top, 24)
        }
        .padding(30)
        .frame(width: ProductionTitleLayout.panelWidth, height: ProductionTitleLayout.panelHeight)
        .glassBackgroundEffect(in: .rect(cornerRadius: ProductionTitleLayout.panelCornerRadius))
    }

    private func measurementButton(_ row: SavedMeasurementRow) -> some View {
        let selected = selection == row.id
        let height: CGFloat = max(ProductionTitleLayout.rowHeight, rowHeight)
        let borderColor: Color = selected ? accent.opacity(0.5) : .clear
        return Button { selection = row.id } label: {
            // Keep system-bordered chrome while placing the visible
            // label with exactly 24pt insets, independent of its defaults.
            Color.clear.frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .buttonStyle(.bordered)
        .buttonBorderShape(.roundedRectangle(radius: ProductionTitleLayout.rowCornerRadius))
        .controlSize(.large)
        .frame(height: height)
        .overlay {
            measurementLabel(row)
        }
        .overlay {
            RoundedRectangle(cornerRadius: ProductionTitleLayout.rowCornerRadius)
                .strokeBorder(borderColor, lineWidth: 2)
                .allowsHitTesting(false)
        }
        .accessibilityLabel(row.title + (row.isRecent ? DynoLanguage.localized(", 최근 사용") : ""))
        .accessibilityHint(row.accessibilityDetail + DynoLanguage.localized(" · 선택 후 아래 불러오기 버튼을 눌러주세요"))
        .accessibilityAddTraits(selected ? [.isSelected] : [])
    }

    private func measurementLabel(_ row: SavedMeasurementRow) -> some View {
        HStack(spacing: 16) {
            Text(row.title).font(.title3.weight(.semibold))
            Spacer(minLength: 0)
            if row.isRecent {
                Text(DynoLanguage.localized("최근 사용"))
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(accent)
                    .padding(.horizontal, 10).padding(.vertical, 6)
                    .background(badgeBackground, in: .rect(cornerRadius: 8))
            }
        }
        .foregroundStyle(selection == row.id ? accent : .primary)
        .padding(ProductionTitleLayout.rowPadding)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

private struct ReferenceCircleButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .foregroundStyle(.white)
            .background(.white.opacity(configuration.isPressed ? 0.22 : 0.10), in: .circle)
            .contentShape(.hoverEffect, Circle())
            .hoverEffect()
    }
}

/// Shared by the real title and isolated QA so previews show the actual dialog.
struct MeasurementDeletionConfirmation: ViewModifier {
    @Binding var isPresented: Bool
    var scope: MeasurementDeletionScope = .selected
    var count: Int = 0
    let onDelete: () -> Void

    func body(content: Content) -> some View {
        content.alert(scope == .listed ? DynoLanguage.localized("목록의 측정 데이터를 모두 삭제할까요?") : DynoLanguage.localized("측정 데이터를 삭제할까요?"), isPresented: $isPresented) {
            Button(DynoLanguage.localized("취소"), role: .cancel) {}
            Button(DynoLanguage.localized("삭제"), role: .destructive, action: onDelete)
        } message: {
            Text(scope == .listed
                 ? DynoLanguage.formatted("목록에 있는 측정 기록 %1$@개가 삭제되며 복구할 수 없어요.", "\(count)")
                 : DynoLanguage.localized("선택한 측정 기록이 삭제되며 복구할 수 없어요."))
        }
    }
}
