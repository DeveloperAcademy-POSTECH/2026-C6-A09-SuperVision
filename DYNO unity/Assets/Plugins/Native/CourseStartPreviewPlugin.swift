import Foundation
import SwiftUI

@_cdecl("RC_CoursePreviewCommand")
public func coursePreviewCommand() -> Int32 {
#if targetEnvironment(simulator)
    let d = UserDefaults.standard
    let command = d.integer(forKey: "RC.CoursePreview.command")
    d.removeObject(forKey: "RC.CoursePreview.command")
    return Int32(command)
#else
    return 0
#endif
}

@_cdecl("RC_CoursePreviewPublish")
public func coursePreviewPublish(_ phase: Int32, _ countdown: Int32, _ count: Int32) {
#if targetEnvironment(simulator)
    let d = UserDefaults.standard
    d.set(Int(phase), forKey: "RC.CoursePreview.phase")
    d.set(Int(countdown), forKey: "RC.CoursePreview.countdown")
    d.set(Int(count), forKey: "RC.CoursePreview.count")
#endif
}

@_cdecl("RC_CoursePreviewOpen")
public func coursePreviewOpen() {
#if targetEnvironment(simulator)
    UserDefaults.standard.removeObject(forKey: "RC.CoursePreview.command")
    DispatchQueue.main.async { EnvironmentValues().openWindow(id: "rehab-settings") }
#endif
}
