import Foundation
import AVFoundation
import AppKit

@main struct InspectVideo {
    static func main() async throws {
        let input=URL(fileURLWithPath:CommandLine.arguments[1]),output=URL(fileURLWithPath:CommandLine.arguments[2],isDirectory:true)
        try FileManager.default.createDirectory(at:output,withIntermediateDirectories:true)
        let asset=AVURLAsset(url:input),duration=try await asset.load(.duration)
        let tracks=try await asset.loadTracks(withMediaType:.video)
        let size=try await tracks.first!.load(.naturalSize)
        let metadata:[String:Any] = ["durationSeconds":duration.seconds,"width":size.width,"height":size.height,"source":"actual visionOS Simulator capture; QA app, real ContentView, synthetic sensors, not Unity player"]
        try JSONSerialization.data(withJSONObject:metadata,options:[.prettyPrinted,.sortedKeys]).write(to:output.appendingPathComponent("video-metadata.json"))
        let generator=AVAssetImageGenerator(asset:asset);generator.appliesPreferredTrackTransform=true
        for (name,seconds) in [("welcome",3.0),("selection",6.0),("reference",9.0),("left-measuring",23.0),("right-measuring",61.0),("result",duration.seconds-3)] {
            let frame=try await generator.image(at:CMTime(seconds:seconds,preferredTimescale:600))
            let rep=NSBitmapImageRep(cgImage:frame.image)
            try rep.representation(using:.png,properties:[:])!.write(to:output.appendingPathComponent(name+".png"))
        }
        let export=AVAssetExportSession(asset:asset,presetName:AVAssetExportPreset1920x1080)!
        try await export.export(to:output.appendingPathComponent("reach-flow-simulator-1080p.mp4"),as:.mp4)
        print(String(data:try JSONSerialization.data(withJSONObject:metadata),encoding:.utf8)!)
    }
}
