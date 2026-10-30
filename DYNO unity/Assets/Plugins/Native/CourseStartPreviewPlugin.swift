import Foundation
import SwiftUI

@_cdecl("RC_CoursePreviewCommand")
public func coursePreviewCommand() -> Int32 {
    guard Bundle.main.object(forInfoDictionaryKey: "CourseStartPreview") as? Bool == true else { return 0 }
    let d = UserDefaults.standard
    let command = d.integer(forKey: "RC.CoursePreview.command")
    d.removeObject(forKey: "RC.CoursePreview.command")
    return Int32(command)

}

@_cdecl("RC_CoursePreviewPublish")
public func coursePreviewPublish(_ phase: Int32, _ countdown: Int32, _ count: Int32) {
    guard Bundle.main.object(forInfoDictionaryKey: "CourseStartPreview") as? Bool == true else { return }
    let d = UserDefaults.standard
    d.set(Int(phase), forKey: "RC.CoursePreview.phase")
    d.set(Int(countdown), forKey: "RC.CoursePreview.countdown")
    d.set(Int(count), forKey: "RC.CoursePreview.count")

}

@_cdecl("RC_CoursePreviewOpen")
public func coursePreviewOpen() {
    guard Bundle.main.object(forInfoDictionaryKey: "CourseStartPreview") as? Bool == true else { return }
    UserDefaults.standard.removeObject(forKey: "RC.CoursePreview.command")
    DispatchQueue.main.async { EnvironmentValues().openWindow(id: "rehab-settings") }

}
