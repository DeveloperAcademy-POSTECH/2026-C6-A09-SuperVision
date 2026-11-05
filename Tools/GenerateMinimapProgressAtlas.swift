//
//  GenerateMinimapProgressAtlas.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/4/26.
//
// Generates the Unity progress label from the supplied Montserrat font and Apple SF Symbol.
// Run on macOS: swift Tools/GenerateMinimapProgressAtlas.swift <font.ttf> <output.png>
import AppKit
import CoreText
let fontURL = URL(fileURLWithPath: CommandLine.arguments[1])
CTFontManagerRegisterFontsForURL(fontURL as CFURL, .process, nil)
guard let font = NSFont(name: "Montserrat-SemiBold", size: 56),
      let icon = NSImage(systemSymbolName: "figure.climbing", accessibilityDescription: nil) else { fatalError("Font or symbol unavailable") }
let columns = 6, rows = 17, w = 256, h = 112
let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: columns*w, pixelsHigh: rows*h, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
NSGraphicsContext.saveGraphicsState()
NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
for value in 0...100 {
    let x = (value % columns)*w, y = (rows-1-value/columns)*h
    NSColor(calibratedWhite: 0.12, alpha: 0.92).setFill()
    NSBezierPath(roundedRect: NSRect(x:x+2,y:y+2,width:w-4,height:h-4),xRadius:22,yRadius:22).fill()
    let label = "\(value)%" as NSString
    label.draw(at:NSPoint(x:x+79,y:y+24),withAttributes:[.font:font,.foregroundColor:NSColor.white])
    let whiteIcon = icon.withSymbolConfiguration(NSImage.SymbolConfiguration(pointSize: 64, weight: .regular))!
    whiteIcon.size = NSSize(width: 64, height: 80)
    whiteIcon.lockFocus()
    NSColor.white.set()
    NSRect(origin:.zero,size:whiteIcon.size).fill(using:.sourceIn)
    whiteIcon.unlockFocus()
    whiteIcon.draw(in:NSRect(x:x+20,y:y+27,width:46,height:58))
}
NSGraphicsContext.restoreGraphicsState()
try bitmap.representation(using:.png,properties:[:])!.write(to: URL(fileURLWithPath:CommandLine.arguments[2]))
