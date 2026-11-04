//
//  MinimapProgressCallout.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/4/26.
//

import SwiftUI
import CoreText

/// Native presentation prototype. Host must align its local plane with the Unity minimap.
/// No eye data is exposed to the application and no hover callback changes game state.
struct MinimapProgressCallout: View {
    var progress: Double
    /// Arrow projection in this view's local point coordinates; supplied by the future spatial host.
    var arrowPoint: CGPoint
    var mapSize = CGSize(width: 240, height: 280)
    var verificationSurface = false
    var symbolName = "figure.climbing" // Candidate: designer's private-use glyph still needs comparison.
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private var percent: Int {
        guard progress.isFinite else { return 0 }
        return Int((min(1, max(0, progress)) * 100).rounded(.down))
    }

    var body: some View {
        let labelPoint = CGPoint(x: mapSize.width + 72, y: mapSize.height * 0.45)
        ZStack(alignment: .topLeading) {
            // Keep a stable activation region covering both map and detail while the detail is hidden.
            Rectangle()
                .fill(verificationSurface ? Color.green.opacity(0.3) : Color.clear)
                .frame(width: mapSize.width, height: mapSize.height)
                .contentShape(.hoverEffect, Rectangle())
                .hoverEffect { effect, active, _ in effect.opacity(active ? 1 : 0.99) }
                .accessibilityHidden(true)

            ZStack(alignment: .topLeading) {
                Path { path in
                    path.move(to: arrowPoint)
                    path.addLine(to: CGPoint(x: mapSize.width + 8, y: labelPoint.y))
                    path.addLine(to: CGPoint(x: labelPoint.x - 48, y: labelPoint.y))
                }
                .stroke(Color(red: 0.78, green: 0.96, blue: 0.38), style: StrokeStyle(lineWidth: 1.5, lineCap: .round, lineJoin: .round))
                HStack(spacing: 6) {
                    Image(systemName: symbolName).font(.system(size: 23))
                    Text("\(percent)%")
                        .font(.custom(MinimapFont.name, size: 26))
                        .monospacedDigit()
                }
                .foregroundStyle(.white)
                .padding(.horizontal, 10).padding(.vertical, 8)
                .background(.ultraThinMaterial, in: RoundedRectangle(cornerRadius: 12))
                .position(labelPoint)
            }
            .hoverEffect { effect, active, _ in
                effect.animation(.easeInOut(duration: reduceMotion ? 0.1 : 0.2).delay(active ? 0.3 : 0.45)) {
                    $0.opacity(active ? 1 : 0)
                }
            }
        }
        .frame(width: mapSize.width + 144, height: mapSize.height)
        .contentShape(.hoverEffect, Rectangle())
        .hoverEffectGroup()
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("등반 진행률")
        .accessibilityValue("\(percent)퍼센트")
    }
}

private enum MinimapFont {
    static let name: String = {
        guard let url = Bundle.main.url(forResource: "Montserrat-SemiBold", withExtension: "ttf", subdirectory: "MinimapFonts") else {
            assertionFailure("Montserrat font resource missing")
            return "Montserrat-SemiBold"
        }
        CTFontManagerRegisterFontsForURL(url as CFURL, .process, nil)
        return "Montserrat-SemiBold"
    }()
}

#Preview("시스템 호버 · 공간 연결 전") {
    ZStack(alignment: .leading) {
        RoundedRectangle(cornerRadius: 20)
            .fill(.green.opacity(0.15))
            .frame(width: 240, height: 280)
            .overlay(Text("미니맵 영역\n(배치 확인용)").multilineTextAlignment(.center))
        MinimapProgressCallout(progress: 0.39, arrowPoint: CGPoint(x: 120, y: 180), verificationSurface: true)
    }.padding(40)
}
