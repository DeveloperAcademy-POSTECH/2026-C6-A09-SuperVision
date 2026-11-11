//
//  generate-dev-badge.swift
//  SuperVision
//
//  Created by Minjae Kwon on 11/11/26.
//

// Rasterize the code-native development badge for visionOS solid image stacks.
// Usage: swift Tools/generate-dev-badge.swift <output.png>
import AppKit
import ImageIO
import UniformTypeIdentifiers

let output = CommandLine.arguments[1]
let context = CGContext(data: nil, width: 1024, height: 1024, bitsPerComponent: 8,
    bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
    bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
context.translateBy(x: 0, y: 1024)
context.scaleBy(x: 1, y: -1)
let badge = CGPath(roundedRect: CGRect(x: 586, y: 710, width: 240, height: 140),
    cornerWidth: 68, cornerHeight: 68, transform: nil)
context.addPath(badge)
context.setFillColor(CGColor(red: 1, green: 0.8, blue: 0.2, alpha: 1))
context.setStrokeColor(CGColor(red: 0.11, green: 0.15, blue: 0.43, alpha: 1))
context.setLineWidth(8)
context.drawPath(using: .fillStroke)
// Explicit glyph geometry keeps the badge independent of installed fonts.
let glyphs: [[CGPoint]] = [
    [CGPoint(x:683,y:750),CGPoint(x:722,y:750),CGPoint(x:722,y:762),CGPoint(x:697,y:762),CGPoint(x:697,y:774),CGPoint(x:720,y:774),CGPoint(x:720,y:786),CGPoint(x:697,y:786),CGPoint(x:697,y:798),CGPoint(x:722,y:798),CGPoint(x:722,y:810),CGPoint(x:683,y:810)],
    [CGPoint(x:729,y:750),CGPoint(x:744,y:750),CGPoint(x:757,y:792),CGPoint(x:770,y:750),CGPoint(x:785,y:750),CGPoint(x:764,y:810),CGPoint(x:749,y:810)]
]
context.setFillColor(CGColor(red: 0.11, green: 0.15, blue: 0.43, alpha: 1))
let d = CGMutablePath()
d.move(to: CGPoint(x:622,y:750));d.addLine(to: CGPoint(x:647,y:750))
d.addQuadCurve(to: CGPoint(x:647,y:810), control: CGPoint(x:703,y:780))
d.addLine(to: CGPoint(x:622,y:810));d.closeSubpath()
d.move(to: CGPoint(x:636,y:762));d.addLine(to: CGPoint(x:636,y:798));d.addLine(to: CGPoint(x:646,y:798))
d.addQuadCurve(to: CGPoint(x:646,y:762), control: CGPoint(x:676,y:780));d.closeSubpath()
context.addPath(d);context.drawPath(using: .eoFill)
for points in glyphs { context.addLines(between: points); context.closePath(); context.fillPath() }
let destination = CGImageDestinationCreateWithURL(URL(fileURLWithPath: output) as CFURL, UTType.png.identifier as CFString, 1, nil)!
CGImageDestinationAddImage(destination, context.makeImage()!, nil)
precondition(CGImageDestinationFinalize(destination))
