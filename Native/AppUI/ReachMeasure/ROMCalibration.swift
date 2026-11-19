import Foundation
import simd

enum ROMHandSide: String, CaseIterable, Identifiable, Hashable, Codable, Sendable {
    case right
    case left

    var id: String { rawValue }
    var title: String { self == .right ? dynoText("오른손", "Right hand") : dynoText("왼손", "Left hand") }
}

enum ROMPlane: String, CaseIterable, Identifiable, Hashable, Codable, Sendable {
    case horizontal
    case coronal
    case sagittal

    var id: String { rawValue }
    var title: String {
        switch self {
        case .horizontal: return dynoText("수평면", "Horizontal plane")
        case .coronal: return dynoText("관상면", "Frontal plane")
        case .sagittal: return dynoText("시상면", "Sagittal plane")
        }
    }
    var axisLabels: (String, String) {
        switch self {
        case .horizontal: return ("X", "Z")
        case .coronal: return ("X", "Y")
        case .sagittal: return ("Y", "Z")
        }
    }

    func project(_ point: SIMD3<Float>) -> SIMD2<Float> {
        switch self {
        case .horizontal: return SIMD2(point.x, point.z)
        case .coronal: return SIMD2(point.x, point.y)
        case .sagittal: return SIMD2(point.y, point.z)
        }
    }

    func point(_ coordinates: SIMD2<Float>, around center: SIMD3<Float>) -> SIMD3<Float> {
        switch self {
        case .horizontal: return center + SIMD3(coordinates.x, 0, coordinates.y)
        case .coronal: return center + SIMD3(coordinates.x, coordinates.y, 0)
        case .sagittal: return center + SIMD3(0, coordinates.x, coordinates.y)
        }
    }
}

/// Frozen, gravity-aligned calibration axes: X right, Y up, Z forward.
/// Hand positions remain relative to the initial head origin and yaw. Current
/// head movement does not recenter these recorded workspace measurements.
struct ROMReferenceFrame: Equatable, Codable, Sendable {
    let headPosition: SIMD3<Float>
    let right: SIMD3<Float>
    let forward: SIMD3<Float>
    let isValid: Bool

    init(headPosition: SIMD3<Float>, headForward: SIMD3<Float>) {
        self.headPosition = headPosition
        let horizontal = SIMD3<Float>(headForward.x, 0, headForward.z)
        let length = simd_length(horizontal)
        isValid = headPosition.romFinite && horizontal.romFinite && length.isFinite && length > 0.0001
        forward = isValid ? horizontal / length : SIMD3(0, 0, -1)
        right = simd_cross(forward, SIMD3(0, 1, 0))
    }

    init(headTransform: simd_float4x4) {
        self.init(headPosition: SIMD3(headTransform.columns.3.x, headTransform.columns.3.y, headTransform.columns.3.z),
                  headForward: -SIMD3(headTransform.columns.2.x, headTransform.columns.2.y, headTransform.columns.2.z))
    }

    func worldToLocal(_ point: SIMD3<Float>) -> SIMD3<Float> {
        guard isValid, point.romFinite else { return SIMD3(repeating: .nan) }
        let offset = point - headPosition
        return SIMD3(simd_dot(offset, right), offset.y, simd_dot(offset, forward))
    }

    func localToWorld(_ point: SIMD3<Float>) -> SIMD3<Float> {
        guard isValid, point.romFinite else { return SIMD3(repeating: .nan) }
        return headPosition + right * point.x + SIMD3(0, point.y, 0) + forward * point.z
    }
}

struct ROMPalmSample: Equatable, Codable, Sendable {
    let timestamp: TimeInterval
    let localPalmCenter: SIMD3<Float>
    let startsNewSegment: Bool

    init(timestamp: TimeInterval, localPalmCenter: SIMD3<Float>, startsNewSegment: Bool = false) {
        self.timestamp = timestamp
        self.localPalmCenter = localPalmCenter
        self.startsNewSegment = startsNewSegment
    }
}

struct ROMCaptureRequirements: Equatable, Codable, Sendable {
    var minimumSampleCount = 12
    var minimumDuration: TimeInterval = 1.5
    var minimumAxisExtent: Float = 0.025
    var maximumSampleGap: TimeInterval = 0.25
}

enum ROMCaptureIssue: String, Codable, Sendable {
    case invalidReference
    case insufficientSamples
    case insufficientDuration
    case insufficientMovement

    var title: String {
        switch self {
        case .invalidReference: return dynoText("기준 좌표 없음", "No reference position")
        case .insufficientSamples: return dynoText("관측 표본 부족", "Too few samples")
        case .insufficientDuration: return dynoText("유효 기록 시간 부족", "Recording too short")
        case .insufficientMovement: return dynoText("두 축의 관측 범위 부족", "Range along two axes is too small")
        }
    }
}

struct ROMPlaneSummary: Equatable, Codable, Sendable {
    let side: ROMHandSide
    let plane: ROMPlane
    let sampleCount: Int
    /// Sum of observed intervals; gaps beyond maximumSampleGap do not count.
    let duration: TimeInterval
    let elapsedDuration: TimeInterval
    let minimum: SIMD3<Float>?
    let maximum: SIMD3<Float>?
    let pathLengthMeters: Double
    /// Angular span of palm positions about the head origin, not a joint angle.
    let observedAngularSpanDegrees: Float?
    let issues: [ROMCaptureIssue]

    var isValid: Bool { issues.isEmpty }
    var invalidReason: String? { isValid ? nil : issues.map(\.title).joined(separator: " · ") }
    var spanMeters: SIMD3<Float>? {
        guard let minimum, let maximum else { return nil }
        return maximum - minimum
    }
    var planarSpanMeters: SIMD2<Float>? { spanMeters.map(plane.project) }
}

/// Stores only actual palm observations accepted by the session controller.
/// Visibility, current tracking and compensation checks belong to that caller.
struct ROMPlaneCapture: Equatable, Codable, Sendable {
    let side: ROMHandSide
    let plane: ROMPlane
    let referenceFrame: ROMReferenceFrame
    let requirements: ROMCaptureRequirements
    private(set) var samples: [ROMPalmSample] = []
    private var breakBeforeNextSample = true

    init(side: ROMHandSide, plane: ROMPlane, referenceFrame: ROMReferenceFrame,
         requirements: ROMCaptureRequirements = .init()) {
        self.side = side
        self.plane = plane
        self.referenceFrame = referenceFrame
        self.requirements = requirements
    }

    @discardableResult
    mutating func append(palmCenterWorld: SIMD3<Float>, timestamp: TimeInterval) -> Bool {
        guard referenceFrame.isValid else { return false }
        return append(localPalmCenter: referenceFrame.worldToLocal(palmCenterWorld), timestamp: timestamp)
    }

    @discardableResult
    mutating func append(localPalmCenter: SIMD3<Float>, timestamp: TimeInterval) -> Bool {
        guard referenceFrame.isValid, localPalmCenter.romFinite, timestamp.isFinite,
              samples.last.map({ timestamp > $0.timestamp }) ?? true else { return false }
        let gap = samples.last.map { timestamp - $0.timestamp > requirements.maximumSampleGap } ?? true
        samples.append(ROMPalmSample(timestamp: timestamp, localPalmCenter: localPalmCenter,
                                     startsNewSegment: breakBeforeNextSample || gap))
        breakBeforeNextSample = false
        return true
    }

    mutating func markTrackingGap() { breakBeforeNextSample = true }

    var summary: ROMPlaneSummary {
        var minimum: SIMD3<Float>?
        var maximum: SIMD3<Float>?
        var duration: TimeInterval = 0
        var length: Double = 0
        for index in samples.indices {
            let sample = samples[index]
            minimum = minimum.map { simd_min($0, sample.localPalmCenter) } ?? sample.localPalmCenter
            maximum = maximum.map { simd_max($0, sample.localPalmCenter) } ?? sample.localPalmCenter
            if index > 0 {
                let interval = sample.timestamp - samples[index - 1].timestamp
                if !sample.startsNewSegment, interval > 0, interval <= requirements.maximumSampleGap {
                    duration += interval
                    let delta = sample.localPalmCenter - samples[index - 1].localPalmCenter
                    length += simd_length(SIMD3<Double>(Double(delta.x), Double(delta.y), Double(delta.z)))
                }
            }
        }
        var issues: [ROMCaptureIssue] = []
        if !referenceFrame.isValid { issues.append(.invalidReference) }
        if samples.count < requirements.minimumSampleCount { issues.append(.insufficientSamples) }
        if duration + 0.000_001 < requirements.minimumDuration { issues.append(.insufficientDuration) }
        if let minimum, let maximum {
            let extent = plane.project(maximum - minimum)
            if !extent.romFinite || extent.x + 0.000_001 < requirements.minimumAxisExtent
                || extent.y + 0.000_001 < requirements.minimumAxisExtent {
                issues.append(.insufficientMovement)
            }
        } else {
            issues.append(.insufficientMovement)
        }
        return ROMPlaneSummary(side: side, plane: plane, sampleCount: samples.count,
                               duration: duration,
                               elapsedDuration: (samples.last?.timestamp ?? 0) - (samples.first?.timestamp ?? 0),
                               minimum: minimum, maximum: maximum, pathLengthMeters: length,
                               observedAngularSpanDegrees: Self.angularSpan(samples.map(\.localPalmCenter), plane: plane),
                               issues: issues)
    }

    private static func angularSpan(_ points: [SIMD3<Float>], plane: ROMPlane) -> Float? {
        let angles: [Double] = points.compactMap { point in
            let projected = plane.project(point)
            guard simd_length(projected) > 0.0001 else { return nil }
            let angle = atan2(Double(projected.y), Double(projected.x))
            return angle < 0 ? angle + 2 * .pi : angle
        }.sorted()
        guard angles.count >= 2, let first = angles.first, let last = angles.last else { return nil }
        var largestGap = first + 2 * .pi - last
        for index in 1..<angles.count { largestGap = max(largestGap, angles[index] - angles[index - 1]) }
        return Float(max(0, min(360, (2 * .pi - largestGap) * 180 / .pi)))
    }
}

struct ROMEnvelopeParameters: Equatable, Codable, Sendable {
    let center: SIMD3<Float>
    let radii: SIMD3<Float>
    let sourceSampleCount: Int
}

/// Exact extrema construction from Herrera et al., Algorithm 1, DOI
/// 10.1007/s10055-024-01078-w. In particular, depth is centered on the initial
/// head depth (zero in our local frame), never on the midpoint of observed Z.
enum ROMPaperCalibration {
    static func horizontalParameters(from points: [SIMD3<Float>], headDepth: Float = 0) -> ROMEnvelopeParameters? {
        parameters(from: points, headDepth: headDepth, horizontalOnly: true)
    }

    static func frontalSagittalParameters(from points: [SIMD3<Float>], headDepth: Float = 0) -> ROMEnvelopeParameters? {
        parameters(from: points, headDepth: headDepth, horizontalOnly: false)
    }

    private static func parameters(from points: [SIMD3<Float>], headDepth: Float,
                                   horizontalOnly: Bool) -> ROMEnvelopeParameters? {
        guard !points.isEmpty, headDepth.isFinite, points.allSatisfy(\.romFinite) else { return nil }
        var minimum = points[0]
        var maximum = points[0]
        for point in points.dropFirst() {
            minimum = simd_min(minimum, point)
            maximum = simd_max(maximum, point)
        }
        let center = SIMD3<Float>(Float((Double(minimum.x) + Double(maximum.x)) / 2),
                                  Float((Double(minimum.y) + Double(maximum.y)) / 2), headDepth)
        var radii = SIMD3<Float>.zero
        for point in points {
            radii = simd_max(radii, simd_abs(point - center))
        }
        if horizontalOnly { radii.y = 0 }
        guard center.romFinite, radii.romFinite else { return nil }
        return ROMEnvelopeParameters(center: center, radii: radii, sourceSampleCount: points.count)
    }
}

struct ROMEllipse: Equatable, Codable, Sendable {
    let plane: ROMPlane
    let center: SIMD3<Float>
    /// In axisLabels order: XZ, XY or YZ.
    let radii: SIMD2<Float>
    let sourceSampleCount: Int

    var isValid: Bool { center.romFinite && radii.romFinite && radii.x > 0.0001 && radii.y > 0.0001 }

    func point(angleRadians: Float) -> SIMD3<Float> {
        plane.point(SIMD2(radii.x * cos(angleRadians), radii.y * sin(angleRadians)), around: center)
    }

    /// Includes the repeated closing point, so count is the segment count.
    func sampledPoints(count: Int = 96) -> [SIMD3<Float>] {
        guard isValid else { return [] }
        let segments = max(8, count)
        return (0...segments).map { point(angleRadians: 2 * .pi * Float($0) / Float(segments)) }
    }

    func containsProjected(localPoint: SIMD3<Float>, tolerance: Float = 0.00001) -> Bool {
        guard isValid, localPoint.romFinite else { return false }
        let normalized = plane.project(localPoint - center) / radii
        return simd_length_squared(normalized) <= 1 + max(0, tolerance)
    }
}

struct ROMVolumeBounds: Equatable, Codable, Sendable {
    let minimum: SIMD3<Float>
    let maximum: SIMD3<Float>
    var min: SIMD3<Float> { minimum }
    var max: SIMD3<Float> { maximum }
    var size: SIMD3<Float> { maximum - minimum }
}

struct ROMSideCalibration: Equatable, Codable, Sendable {
    let side: ROMHandSide
    let basePalmCenterLocal: SIMD3<Float>?
    let captures: [ROMPlaneCapture]
    let horizontalParameters: ROMEnvelopeParameters?
    let combinedFSParameters: ROMEnvelopeParameters?
    let horizontalEllipse: ROMEllipse?
    let coronalEllipse: ROMEllipse?
    let sagittalEllipse: ROMEllipse?
    private let cachedVolumeBounds: ROMVolumeBounds?

    init(side: ROMHandSide, basePalmCenterLocal: SIMD3<Float>?, captures: [ROMPlaneCapture],
         referenceFrame: ROMReferenceFrame? = nil) {
        self.side = side
        self.basePalmCenterLocal = basePalmCenterLocal.flatMap { $0.romFinite ? $0 : nil }
        self.captures = ROMPlane.allCases.compactMap { plane in captures.last { $0.side == side && $0.plane == plane } }
        let expectedFrame = referenceFrame ?? self.captures.first?.referenceFrame
        let framesMatch = expectedFrame?.isValid == true && self.captures.allSatisfy { $0.referenceFrame == expectedFrame }
        let horizontal = self.captures.first { $0.plane == .horizontal }
        let coronal = self.captures.first { $0.plane == .coronal }
        let sagittal = self.captures.first { $0.plane == .sagittal }
        if framesMatch, let horizontal, horizontal.summary.isValid {
            horizontalParameters = ROMPaperCalibration.horizontalParameters(from: horizontal.samples.map(\.localPalmCenter))
        } else {
            horizontalParameters = nil
        }
        if framesMatch, let coronal, let sagittal, coronal.summary.isValid, sagittal.summary.isValid {
            combinedFSParameters = ROMPaperCalibration.frontalSagittalParameters(
                from: (coronal.samples + sagittal.samples).map(\.localPalmCenter))
        } else {
            combinedFSParameters = nil
        }
        horizontalEllipse = horizontalParameters.map {
            ROMEllipse(plane: .horizontal, center: $0.center, radii: SIMD2($0.radii.x, $0.radii.z), sourceSampleCount: $0.sourceSampleCount)
        }
        coronalEllipse = combinedFSParameters.map {
            ROMEllipse(plane: .coronal, center: $0.center, radii: SIMD2($0.radii.x, $0.radii.y), sourceSampleCount: $0.sourceSampleCount)
        }
        sagittalEllipse = combinedFSParameters.map {
            ROMEllipse(plane: .sagittal, center: $0.center, radii: SIMD2($0.radii.y, $0.radii.z), sourceSampleCount: $0.sourceSampleCount)
        }
        var observedMinimumY: Float?
        for capture in self.captures where capture.plane != .horizontal {
            for sample in capture.samples {
                observedMinimumY = observedMinimumY.map { min($0, sample.localPalmCenter.y) } ?? sample.localPalmCenter.y
            }
        }
        cachedVolumeBounds = Self.makeVolumeBounds(horizontal: horizontalParameters, fs: combinedFSParameters,
                                                    baseMinimumY: self.basePalmCenterLocal?.y,
                                                    observedMinimumY: observedMinimumY)
    }

    var summaries: [ROMPlaneSummary] { captures.map(\.summary) }
    var hasValidVolume: Bool { cachedVolumeBounds != nil }
    func capture(for plane: ROMPlane) -> ROMPlaneCapture? { captures.first { $0.plane == plane } }
    func ellipse(for plane: ROMPlane) -> ROMEllipse? {
        switch plane {
        case .horizontal: return horizontalEllipse
        case .coronal: return coronalEllipse
        case .sagittal: return sagittalEllipse
        }
    }

    /// Stored once because surface reconstruction queries membership thousands
    /// of times. No observation scans or angle sorting belong in that hot path.
    var volumeBounds: ROMVolumeBounds? { cachedVolumeBounds }

    private static func makeVolumeBounds(horizontal: ROMEnvelopeParameters?, fs: ROMEnvelopeParameters?,
                                          baseMinimumY: Float?, observedMinimumY: Float?) -> ROMVolumeBounds? {
        guard let horizontal, let fs,
              horizontal.center.romFinite, horizontal.radii.romFinite,
              fs.center.romFinite, fs.radii.romFinite,
              horizontal.radii.x > 0.0001, horizontal.radii.z > 0.0001,
              fs.radii.x > 0.0001, fs.radii.y > 0.0001, fs.radii.z > 0.0001 else { return nil }
        guard let lowerY = baseMinimumY ?? observedMinimumY, lowerY.isFinite,
              lowerY < fs.center.y + fs.radii.y else { return nil }
        let hasLowerSection = lowerY < fs.center.y
        return ROMVolumeBounds(
            minimum: SIMD3(hasLowerSection ? min(horizontal.center.x - horizontal.radii.x, fs.center.x - fs.radii.x) : fs.center.x - fs.radii.x,
                           lowerY,
                           hasLowerSection ? min(horizontal.center.z - horizontal.radii.z, fs.center.z - fs.radii.z) : fs.center.z - fs.radii.z),
            maximum: SIMD3(hasLowerSection ? max(horizontal.center.x + horizontal.radii.x, fs.center.x + fs.radii.x) : fs.center.x + fs.radii.x,
                           fs.center.y + fs.radii.y,
                           hasLowerSection ? max(horizontal.center.z + horizontal.radii.z, fs.center.z + fs.radii.z) : fs.center.z + fs.radii.z))
    }

    /// Explicit app reconstruction, not an additional equation claimed by the
    /// paper: lower H ellipse extrusion, upper FS ellipsoid, with a base floor.
    /// Algorithm 1's three ellipse outlines remain the primary measured output.
    func contains(localPoint: SIMD3<Float>) -> Bool {
        guard localPoint.romFinite, let bounds = volumeBounds,
              let fs = combinedFSParameters, let horizontalEllipse,
              localPoint.y >= bounds.minimum.y - 0.00001,
              localPoint.y <= bounds.maximum.y + 0.00001 else { return false }
        if localPoint.y <= fs.center.y { return horizontalEllipse.containsProjected(localPoint: localPoint) }
        let normalized = (localPoint - fs.center) / fs.radii
        return normalized.romFinite && simd_length_squared(normalized) <= 1.00001
    }
}

struct ROMCalibrationResult: Equatable, Codable, Sendable {
    let referenceFrame: ROMReferenceFrame
    let basePalmCentersLocal: [ROMHandSide: SIMD3<Float>]
    let captures: [ROMPlaneCapture]
    let sides: [ROMSideCalibration]

    init(referenceFrame: ROMReferenceFrame, basePalmCentersLocal: [ROMHandSide: SIMD3<Float>],
         captures: [ROMPlaneCapture]) {
        self.referenceFrame = referenceFrame
        self.basePalmCentersLocal = basePalmCentersLocal.filter { $0.value.romFinite }
        self.captures = captures
        self.sides = ROMHandSide.allCases.compactMap { side in
            guard basePalmCentersLocal[side] != nil || captures.contains(where: { $0.side == side }) else { return nil }
            return ROMSideCalibration(side: side, basePalmCenterLocal: basePalmCentersLocal[side],
                                      captures: captures, referenceFrame: referenceFrame)
        }
    }

    var isComplete: Bool { !sides.isEmpty && sides.allSatisfy(\.hasValidVolume) }
    func side(_ side: ROMHandSide) -> ROMSideCalibration? { sides.first { $0.side == side } }
}

typealias ROMCalibrationSummary = ROMCalibrationResult

private extension SIMD3 where Scalar == Float {
    var romFinite: Bool { x.isFinite && y.isFinite && z.isFinite }
}

private extension SIMD2 where Scalar == Float {
    var romFinite: Bool { x.isFinite && y.isFinite }
}
