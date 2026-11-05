//
//  GestureReachPlugin.swift
//  
//
//  Created by 김한슬 on 10/20/26.
//


import Foundation
import SwiftUI

// Unity -> Swift 연결 확인
@_cdecl("RC_Ping")
public func rcPing() -> Int32 {
    return 12345
}

// C#에서 Swift 함수를 호출한 뒤 SwiftUI의 창 열기 동작을 요청
@_cdecl("RC_OpenRehabSettings")
public func rcOpenRehabSettings() {
    Task { @MainActor in
        print("[SwiftUIBridge] Open window requested")

        let openWindow = EnvironmentValues().openWindow
        openWindow(id: "rehab-settings", value: "rehab-settings")
    }
}
