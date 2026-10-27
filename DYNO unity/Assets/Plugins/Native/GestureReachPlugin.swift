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

// 결과:
// -1 = 손 추적 불가
//  0 = 목표 범위 밖
//  1 = 목표 범위 안에서 유지 중
//  2 = 목표 완료

@_cdecl("RC_EvaluateReach")
public func rcEvaluateReach(
    _ handX: Float,
    _ handY: Float,
    _ handZ: Float,
    _ targetX: Float,
    _ targetY: Float,
    _ targetZ: Float,
    _ reachRadius: Float,
    _ dwellSeconds: Float,
    _ deltaSeconds: Float,
    _ tracked: Int32,
    _ elapsedPointer: UnsafeMutablePointer<Float>?
) -> Int32 {

    guard let elapsedPointer else {
        return -2
    }

    // 손 추적이 끊기면 유지 시간 초기화
    guard tracked != 0 else {
        elapsedPointer.pointee = 0
        return -1
    }

    let dx = handX - targetX
    let dy = handY - targetY
    let dz = handZ - targetZ

    let distanceSquared =
        dx * dx + dy * dy + dz * dz

    let radius = max(0, reachRadius)
    let radiusSquared = radius * radius

    // 홀드 도달 범위 밖
    if distanceSquared > radiusSquared {
        elapsedPointer.pointee = 0
        return 0
    }

    // 프레임이 잠깐 멈춰도 한 번에
    // 지나치게 긴 시간이 누적되지 않도록 제한
    let dt = max(0, min(deltaSeconds, 0.05))

    elapsedPointer.pointee += dt

    let requiredTime = max(0.01, dwellSeconds)

    if elapsedPointer.pointee >= requiredTime {
        return 2
    }

    return 1
}

// C#에서 Swift 함수를 호출한 뒤 SwiftUI의 창 열기 동작을 요청
@_cdecl("RC_OpenRehabSettings")
public func rcOpenRehabSettings() {
    Task { @MainActor in
        print("[SwiftUIBridge] Open window requested")

        let openWindow = EnvironmentValues().openWindow
        openWindow(id: "rehab-settings")
    }
}
