//
//  PatientViews.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/12/26.
//

import SwiftUI
import Charts

struct PatientListView: View {
    @Bindable var store: ClinicalStore
    var onAdd: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 30) {
            PanelHeading(title: L("환자 명단")) {
                HStack(spacing: 16) {
                    HStack(spacing: 10) {
                        Image(systemName: "magnifyingglass").foregroundStyle(AppStyle.muted)
                        TextField(L("환자 이름을 검색해보세요"), text: $store.search)
                            .font(AppStyle.label).textFieldStyle(.plain).accessibilityIdentifier("patientSearch")
                        if !store.search.isEmpty {
                            Button { store.search = "" } label: { Image(systemName: "xmark.circle.fill").frame(width: 32, height: 32) }
                                .buttonStyle(.borderless).frame(minWidth: 44, minHeight: 60)
                                .accessibilityLabel(L("검색 지우기")).accessibilityIdentifier("clearPatientSearch")
                        }
                    }.padding(.horizontal, 16).frame(width: 320, height: 60)
                        .background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12))
                    Button(action: onAdd) {
                        HStack(spacing: 8) { Image(systemName: "plus"); Text(L("추가하기")) }
                            .fixedSize(horizontal: true, vertical: false)
                    }.primaryAction().fixedSize(horizontal: true, vertical: false)
                        .disabled(store.availabilityMessage != nil).accessibilityIdentifier("addPatient")
                }
            }
            VStack(spacing: 8) {
                HStack {
                    Text(L("총 \(store.filteredPatients.count)명")).font(AppStyle.semibold(18))
                    Spacer()
                    Menu {
                        Button(L("최신순")) { store.newestFirst = true }
                        Button(L("이름순")) { store.newestFirst = false }
                    } label: {
                        HStack(spacing: 8) {
                            Text(store.newestFirst ? L("최신순") : L("이름순"))
                            Image(systemName: "chevron.down").font(.system(size: 14))
                        }.font(AppStyle.label).foregroundStyle(AppStyle.muted)
                            .padding(.horizontal, 12).frame(minHeight: 60)
                    }.buttonStyle(.borderless).accessibilityIdentifier("patientSort")
                }.frame(height: 60)
                if let message = store.availabilityMessage {
                    VStack(spacing: 16) {
                        Text(L("실제 기능 미연결")).font(AppStyle.title)
                        Text(T(message)).font(AppStyle.body).multilineTextAlignment(.center)
                        #if DEBUG
                        Button(L("더미 데이터 켜기")) { store.setDummyEnabled(true) }.primaryAction().accessibilityIdentifier("enableDummyFromMain")
                        #endif
                    }.frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    ScrollView {
                        LazyVStack(spacing: 0) {
                            ForEach(store.filteredPatients) { patient in
                                Button { store.selectPatient(patient) } label: {
                                    HStack {
                                        Text(patient.displayTitle).font(AppStyle.body).foregroundStyle(.black)
                                        Spacer()
                                        Text(patient.therapist).font(AppStyle.regular(16)).foregroundStyle(.white)
                                            .padding(.horizontal, 10).padding(.vertical, 6)
                                            .background(Color(white: 0.65), in: RoundedRectangle(cornerRadius: 6))
                                    }.padding(.horizontal, 10).frame(height: 84)
                                        .contentShape(RoundedRectangle(cornerRadius: 12))
                                }.buttonStyle(.plain).hoverEffect(.highlight).accessibilityIdentifier("patient-\(patient.name)")
                                Rectangle().fill(AppStyle.separator).frame(height: 1).accessibilityHidden(true)
                            }
                        }
                    }.accessibilityIdentifier("patientListScroll")
                        .overlay(alignment: .top) { Rectangle().fill(AppStyle.separator).frame(height: 1).allowsHitTesting(false) }
                        .overlay {
                            if store.filteredPatients.isEmpty { Text(L("검색 결과가 없습니다.")).font(AppStyle.body).foregroundStyle(AppStyle.muted).allowsHitTesting(false) }
                        }
                }
            }
        }
    }
}

struct PatientDetailView: View {
    @Bindable var store: ClinicalStore
    var body: some View {
        if let patient = store.selectedPatient {
            VStack(alignment: .leading, spacing: 30) {
                PanelHeading(title: patient.displayTitle, back: { store.openPatients() }) {
                    Button(L("측정 시작")) { store.beginMeasurement() }.primaryAction().accessibilityIdentifier("beginMeasurement")
                }
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        HStack(alignment: .top, spacing: 30) {
                            VStack(alignment: .leading, spacing: 12) {
                                Text(L("생년월일  \(AppStyle.date(patient.birthDate))"))
                                Text(L("입원일  \(AppStyle.date(patient.admissionDate))"))
                                Text(L("배정 치료사  \(patient.therapist)"))
                                Text(patient.clinicalNotes).font(AppStyle.regular(20)).foregroundStyle(.gray)
                            }.font(AppStyle.medium(20)).frame(maxWidth: .infinity, alignment: .leading)
                            if !store.patientSessions.isEmpty {
                                VStack(alignment: .leading, spacing: 12) {
                                    Text(L("총 소요 시간 추이")).font(AppStyle.medium(16)).foregroundStyle(.gray)
                                    Chart(store.patientSessions.reversed()) { session in
                                        LineMark(x: .value(L("측정일"), session.date), y: .value(L("시간"), session.elapsed))
                                        PointMark(x: .value(L("측정일"), session.date), y: .value(L("시간"), session.elapsed))
                                    }.foregroundStyle(.pink).frame(height: 110)
                                }.frame(width: 240)
                            }
                        }.frame(height: 188, alignment: .top).padding(.bottom, 40)
                        Rectangle().fill(AppStyle.field).frame(height: 1)
                        if store.patientSessions.isEmpty { Text(L("아직 측정 기록이 없습니다.")).padding(.vertical, 30).foregroundStyle(.gray) }
                        ForEach(store.patientSessions) { session in
                            Button { store.openSession(session) } label: {
                                Text(L("\(AppStyle.date(session.date)) 측정")).font(AppStyle.regular(20))
                                    .frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 10).frame(height: 87).contentShape(Rectangle())
                            }.buttonStyle(.borderless).hoverEffect(.highlight).accessibilityIdentifier("history-\(session.id)")
                            Rectangle().fill(AppStyle.field).frame(height: 1)
                        }
                    }
                }
            }
        }
    }
}

struct AddPatientView: View {
    var store: ClinicalStore
    @State private var name = ""
    @State private var sex: PatientSex = .male
    @State private var birthDate = Calendar.current.date(from: DateComponents(year: 1958, month: 3, day: 15)) ?? .distantPast
    @State private var admissionDate = Date()
    @State private var therapist = ""
    @State private var notes = ""
    private var valid: Bool { !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !therapist.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
    var body: some View {
        VStack(alignment: .leading, spacing: 30) {
            PanelHeading(title: L("환자 추가하기"), back: { store.openPatients() }) {
                Button(L("확인")) {
                    let patient = Patient(name: name.trimmingCharacters(in: .whitespacesAndNewlines), sex: sex, birthDate: birthDate,
                        admissionDate: admissionDate, therapist: therapist.trimmingCharacters(in: .whitespacesAndNewlines), clinicalNotes: notes)
                    if store.addPatient(patient) { store.selectPatient(patient) }
                }.disabled(!valid).primaryAction().accessibilityIdentifier("saveNewPatient")
            }
            ScrollView {
                VStack(alignment: .leading, spacing: 30) {
                    FormField(title: L("환자 이름")) {
                        TextField(L("이름 입력해주세요."), text: $name).textFieldStyle(.plain).padding(.horizontal, 16).frame(height: 60).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12)).accessibilityIdentifier("newPatientName")
                    }
                    OptionPicker(title: "성별", selection: $sex).frame(width: 414)
                    dateField("생년월일", value: $birthDate)
                    dateField("입원일", value: $admissionDate)
                    FormField(title: L("담당 치료사")) {
                        TextField(L("담당 치료사 이름을 입력해주세요."), text: $therapist).textFieldStyle(.plain).padding(.horizontal, 16).frame(height: 60).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12)).accessibilityIdentifier("newTherapistName")
                    }
                    FormField(title: L("진료·평가 기록")) {
                        TextEditor(text: $notes).scrollContentBackground(.hidden).padding(12).frame(height: 150).background(AppStyle.field, in: RoundedRectangle(cornerRadius: 12)).accessibilityIdentifier("newClinicalNotes")
                    }
                }.font(AppStyle.regular(20)).padding(.bottom, 10)
            }.accessibilityIdentifier("addPatientScroll")
        }
    }
    private func dateField(_ title: String, value: Binding<Date>) -> some View {
        NativeDateField(title: title, value: value)
    }
}

private struct NativeDateField: View {
    var title: String
    @Binding var value: Date
    var body: some View {
        DatePicker(T(title), selection: $value, in: ...Date(), displayedComponents: .date)
            .datePickerStyle(.compact).font(AppStyle.body).environment(\.locale, AppLanguageSettings.shared.language.locale)
            .frame(minHeight: 60).accessibilityIdentifier("date-\(title)")
    }
}
