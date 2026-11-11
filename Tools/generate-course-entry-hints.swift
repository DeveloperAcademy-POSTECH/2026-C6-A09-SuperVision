//
//  generate-course-entry-hints.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/12/26.
//

import AppKit

// Deterministic text assets, matching the existing CourseHints card dimensions.
let root = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
let hints = [
    ("jump", "게이지가 가득 차면 아래로 당겨 점프!"),
    ("diorama-touch", "디오라마를 터치하세요")
]
for (name, text) in hints {
    let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 1750, pixelsHigh: 280,
        bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
        colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
    NSColor.black.withAlphaComponent(0.85).setFill()
    NSBezierPath(roundedRect: NSRect(x: 6, y: 8, width: 1738, height: 264), xRadius: 70, yRadius: 70).fill()
    var fontSize: CGFloat = 100
    var attributes: [NSAttributedString.Key: Any] = [:]
    var size = CGSize.zero
    repeat {
        attributes = [.font: NSFont.systemFont(ofSize: fontSize, weight: .semibold), .foregroundColor: NSColor.white]
        size = (text as NSString).size(withAttributes: attributes)
        fontSize -= 1
    } while size.width > 1590
    (text as NSString).draw(at: CGPoint(x: (1750-size.width)/2, y: (280-size.height)/2), withAttributes: attributes)
    NSGraphicsContext.restoreGraphicsState()
    let path = root.appendingPathComponent("DYNO unity/Assets/Resources/CourseHints/\(name).png")
    try bitmap.representation(using: .png, properties: [:])!.write(to: path)
    print("Rendered \(path.lastPathComponent): \(text)")
}
