//
//  Patient+Display.swift
//  SuperVision
//
//  Created by Minjae Kwon on 10/13/26.
//

import Foundation

extension Patient {
    @MainActor var displayTitle: String { "\(name)(\(age)/\(T(sex == .male ? "남" : "여")))" }
}
