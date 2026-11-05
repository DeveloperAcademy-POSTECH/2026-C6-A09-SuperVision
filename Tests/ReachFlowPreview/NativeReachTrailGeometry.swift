import Foundation
import simd

// Display-only mesh builder. Input points already exclude invalid hand observations.
struct NativeReachTrailGeometry {
    var vertices:[SIMD3<Float>]=[]
    var indices:[UInt32]=[]
    var dashes=0
    static func make(points:[ReachDisplayPoint],segments:[Int],spacing:Float=0.022,
                     fraction:Float=0.5,thickness:Float=0.002,limit:Int=2048)->Self {
        var result=Self()
        guard points.count==segments.count,points.count>1,limit>0 else {return result}
        func point(_ i:Int)->SIMD3<Float> {[points[i].x,points[i].y,points[i].z]}
        var total:Float=0
        for i in 1..<points.count where segments[i]==segments[i-1] {
            let length=simd_distance(point(i-1),point(i));if length.isFinite {total+=length}
        }
        let period=max(max(0.001,spacing),total/Float(max(1,limit-points.count-1)))
        let dash=period*min(0.95,max(0.05,fraction));var along:Float=0
        for i in 1..<points.count {
            guard segments[i]==segments[i-1] else {along=0;continue}
            let a=point(i-1),delta=point(i)-a,distance=simd_length(delta)
            guard distance.isFinite,distance>0.00001 else {continue}
            let direction=delta/distance
            let first=Int(floor(along/period)),last=Int(floor((along+distance)/period))
            for slot in first...last where result.dashes<limit {
                let begin=max(along,Float(slot)*period),end=min(along+distance,Float(slot)*period+dash)
                if end-begin>0.00001 {
                    result.append(a+direction*(begin-along),a+direction*(end-along),width:max(0.0001,thickness))
                }
            }
            along+=distance
        }
        return result
    }
    private mutating func append(_ a:SIMD3<Float>,_ b:SIMD3<Float>,width:Float) {
        let direction=simd_normalize(b-a)
        let u=simd_normalize(simd_cross(direction,abs(direction.y)<0.9 ? [0,1,0]:[1,0,0]))*width*0.5
        let v=simd_normalize(simd_cross(direction,u))*width*0.5
        for side in [u,v] {
            let n=UInt32(vertices.count);vertices += [a-side,a+side,b+side,b-side]
            indices += [n,n+1,n+2,n,n+2,n+3]
        }
        dashes+=1
    }
}
