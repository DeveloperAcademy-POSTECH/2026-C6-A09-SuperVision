//
//  MeasurementResultView.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI
import Charts
import RealityKit

struct MeasurementResultView: View {
    var store: ClinicalStore
    var session: MeasurementSession
    @State private var selectedRep = 5
    private var metric: RepMetrics? { session.reps.first { $0.number == selectedRep } ?? session.reps.last }
    private var exportText: String { L("\(session.isDummy ? L("[더미 데이터] ") : "")\(store.selectedPatient?.name ?? "") · \(AppStyle.date(session.date))\n총 \(session.elapsed.secondsText) · \(session.reps.count)회\n\(session.conditions.note)") }
    var body: some View {
        VStack(alignment: .leading, spacing: 40) {
            VStack(alignment: .leading, spacing: 12) {
                PanelHeading(title: L("\(AppStyle.date(session.date)) 측정"), back: { store.backToPatient() }) {
                    HStack(spacing: 20) {
                        ShareLink(item: exportText) {
                            Image(systemName: "square.and.arrow.up").font(.system(size: 20)).foregroundStyle(AppStyle.muted)
                                .frame(width: 32, height: 32)
                        }.buttonStyle(.bordered).buttonBorderShape(.circle).frame(minWidth: 60, minHeight: 60)
                        Button(L("측정 다시하기")) { store.beginMeasurement() }.primaryAction().accessibilityIdentifier("remeasure")
                    }
                }
                if session.finishedManually == true {
                    Text(L("수동 종료 · 완료된 기립 \(session.reps.count)/5회"))
                        .font(AppStyle.caption).accessibilityIdentifier("manualMeasurementResult")
                }
                HStack(spacing: 11) {
                    if session.conditionsConfirmed == false { conditionChip(L("측정 조건 미입력")) }
                    else {
                        conditionChip(L("\(T(session.conditions.arm.rawValue)) 상지 지지"))
                        conditionChip(L("치료사 \(T(session.conditions.therapist.rawValue)) 지지"))
                        conditionChip(L("보조 기구 \(T(session.conditions.device.rawValue))"))
                    }
                }
            }
            ScrollView {
                VStack(alignment: .leading, spacing: 40) {
                    HStack(alignment: .top, spacing: 20) {
                        summary.frame(width: 254)
                        VStack(spacing: 12) {
                            replay
                            ScrollView(.horizontal, showsIndicators: false) {
                                HStack(spacing: 14) {
                                    ForEach(session.reps) { rep in
                                        Button { selectedRep = rep.number } label: {
                                            VStack(spacing: 4) {
                                                Text("\(rep.number)").font(AppStyle.semibold(24)).frame(width:90,height:69)
                                                    .background(selectedRep == rep.number ? Color.cyan.opacity(0.2) : AppStyle.field,in:RoundedRectangle(cornerRadius:12))
                                                Text(L("\(rep.number)회차")).font(AppStyle.regular(16)).foregroundStyle(.primary)
                                            }
                                        }.buttonStyle(.borderless).hoverEffect(.highlight).accessibilityIdentifier("resultRep-\(rep.number)")
                                    }
                                }
                            }
                        }.frame(width: 506)
                    }
                    if let m = metric {
                        VStack(alignment: .leading, spacing: 16) {
                            Text(L("회차별 동작 분석")).font(AppStyle.medium(20))
                            HStack(spacing: 12) {
                                metricTile(L("\(selectedRep)회차 체간 기울기"), m.trunkTiltAvailable == false ? L("측정 미제공") : String(format: "%.1f°", m.trunkTilt))
                                metricTile(L("무릎 신전 속도"), String(format: "%.0f°/s", m.kneeVelocity))
                                metricTile("Peak timing", String(format: "%.2fs", m.peakTiming))
                                metricTile(L("기립 후 안정화"), m.stabilizationAvailable == false ? L("측정 미제공") : m.stabilization.secondsText)
                            }
                        }
                    }
                    if session.reps.isEmpty { Text(L("완료된 기립 회차가 없습니다. 관절 기록을 확인해주세요.")) }
                    else { resultCharts }
                    if !session.conditions.note.isEmpty {
                        VStack(alignment: .leading, spacing: 12) { Text(L("코멘트")).font(AppStyle.semibold(17)); Text(session.conditions.note) }
                    }
                }.padding(.bottom, 12)
            }.accessibilityIdentifier("resultScroll")
        }
        .onAppear { selectedRep = session.reps.last?.number ?? 1 }
        .onChange(of: session.id) { _, _ in selectedRep = session.reps.last?.number ?? 1 }
    }
    private func conditionChip(_ title: String) -> some View {
        Text(T(title)).font(AppStyle.regular(16)).padding(.horizontal, 12).padding(.vertical, 8).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 8))
    }
    private var summary: some View {
        VStack(spacing: 12) {
            summaryTile(L("총 소요 시간")) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(session.elapsed.secondsText).font(AppStyle.semibold(26))
                    if let previous = store.previousSession, session.completedFiveRepetitions && previous.completedFiveRepetitions && session.finishedManually != true && previous.finishedManually != true {
                        Text(String(format: L("이전 대비 %+.1fs"), session.elapsed - previous.elapsed)).font(AppStyle.medium(18)).foregroundStyle(.gray)
                    }
                }
            }
            summaryTile(L("세션 시행 횟수/평균 시간")) {
                HStack(spacing: 8) { Text(session.finishedManually == true ? "\(session.reps.count)/5" : "\(session.reps.count)/\(session.reps.count)").font(AppStyle.semibold(26)); Text(session.reps.isEmpty ? L("측정 미제공") : L("평균 \(session.average.secondsText)")).font(AppStyle.medium(18)).foregroundStyle(.gray) }
            }
            VStack(alignment: .leading, spacing: 6) {
                if let previous = store.previousSession, session.completedFiveRepetitions && previous.completedFiveRepetitions && session.finishedManually != true && previous.finishedManually != true {
                    if previous.reps.allSatisfy({ $0.trunkTiltAvailable != false }) && session.reps.allSatisfy({ $0.trunkTiltAvailable != false }) {
                        comparison(L("체간 보상 ↓"), previous.averageTilt, session.averageTilt, unit: "°")
                    }
                    comparison(L("무릎 신전 ↑"), previous.averageVelocity, session.averageVelocity, unit: "°/s")
                    if previous.reps.allSatisfy({ $0.stabilizationAvailable != false }) && session.reps.allSatisfy({ $0.stabilizationAvailable != false }) {
                        comparison(L("안정화 ↑"), previous.averageStabilization, session.averageStabilization, unit: "초")
                    }
                } else { Text(L("비교할 이전 기록이 없습니다.")).font(AppStyle.regular(16)) }
            }.padding(16).frame(width: 254, height: 104).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12))
        }
    }
    private func comparison(_ title: String, _ before: Double, _ after: Double, unit: String) -> some View {
        HStack { Text(T(title)).font(AppStyle.semibold(18)); Spacer(); Text(String(format: "%.1f → %.1f", before, after) + unit).font(AppStyle.medium(18)) }
    }
    private func summaryTile<C: View>(_ title: String, @ViewBuilder content: () -> C) -> some View {
        VStack(alignment: .leading, spacing: 4) { Text(T(title)).font(AppStyle.semibold(18)); content() }
            .frame(maxWidth: .infinity, alignment: .leading).padding(16).frame(height: 104).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12))
    }
    private func metricTile(_ title: String, _ value: String) -> some View {
        VStack(alignment: .leading, spacing: 8) { Text(T(title)).font(AppStyle.regular(16)).foregroundStyle(.gray); Text(value).font(AppStyle.semibold(18)) }
            .frame(maxWidth: .infinity, alignment: .leading).padding(12).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12))
    }
    private var replay: some View {
        PoseReplayPlayer(replay:store.replay,selectedRep:selectedRep).id(session.id)
    }
    private var resultCharts: some View {
        VStack(alignment: .leading, spacing: 20) {
            Text(L("동작 추이와 이전 기록 비교")).font(AppStyle.semibold(18))
            Text(L("몸통 좌우 기울기 (Trunk Lateral Tilt)")).font(AppStyle.semibold(18))
            Chart(session.reps.filter { $0.trunkTiltAvailable != false }) { rep in
                LineMark(x: .value(L("회차"), rep.number), y: .value(L("기울기 °"), rep.trunkTilt))
                PointMark(x: .value(L("회차"), rep.number), y: .value(L("기울기 °"), rep.trunkTilt)).symbolSize(rep.number == selectedRep ? 40 : 20)
            }.foregroundStyle(.pink).frame(height: 130).chartXAxis { AxisMarks(values: session.reps.map(\.number)) }
            Text(L("무릎 신전 속도 (°/s)")).font(AppStyle.semibold(18))
            Chart(session.reps) { rep in BarMark(x: .value(L("회차"), rep.number), y: .value(L("속도"), rep.kneeVelocity)) }.foregroundStyle(.pink.opacity(0.5)).frame(height: 130)
            Text(L("과거 기록과 비교 · 평균 기울기 (°)")).font(AppStyle.semibold(18))
            Chart(Array(store.patientSessions.filter { $0.date <= session.date && $0.completedFiveRepetitions && $0.reps.allSatisfy { $0.trunkTiltAvailable != false } }.prefix(6).reversed())) { item in
                LineMark(x: .value(L("측정일"), item.date), y: .value(L("기울기"), item.averageTilt))
                PointMark(x: .value(L("측정일"), item.date), y: .value(L("기울기"), item.averageTilt))
            }.foregroundStyle(.pink).frame(height: 130)
        }.frame(width: 344)
    }
}
