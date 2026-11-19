//
//  DevelopmentTitleReturn.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/1/26.
//
import Foundation
import Combine

// App-owned lifetime: closing a result window must not cancel the space dismissal.
@MainActor
final class DevelopmentTitleReturn: ObservableObject {
    static let shared = DevelopmentTitleReturn()
    @Published private(set) var isPending = false
    @Published private(set) var errorMessage: String?
    private let defaults: UserDefaults

    init(defaults: UserDefaults = .standard) { self.defaults = defaults }

    func clearError() { if !isPending { errorMessage = nil } }

    func perform(timeout: Duration = .seconds(5), completion: @escaping @MainActor () async -> Void) async {
        guard !isPending else { return }
        isPending = true
        errorMessage = nil
        let request = UUID().uuidString
        defaults.removeObject(forKey: "DYNO.Development.command")
        defaults.set(request, forKey: "DYNO.Development.titleReturnRequest")
        defer {
            if defaults.string(forKey: "DYNO.Development.titleReturnRequest") == request {
                defaults.removeObject(forKey: "DYNO.Development.titleReturnRequest")
            }
            isPending = false
        }
        let clock = ContinuousClock()
        let deadline = clock.now.advanced(by: timeout)
        while !Task.isCancelled {
            // A stored Title phase (or an older acknowledgment) cannot complete this request.
            if defaults.string(forKey: "DYNO.Development.titleReturnAcknowledged") == request {
                await completion()
                return
            }
            if clock.now >= deadline { break }
            do { try await Task.sleep(for: .milliseconds(50)) }
            catch { break }
        }
        errorMessage = dynoText("종료 확인이 지연되고 있습니다. 타이틀로 버튼을 눌러 다시 시도해 주세요.", "Closing is taking a little longer. Tap Back to Title to try again.")
    }
}
