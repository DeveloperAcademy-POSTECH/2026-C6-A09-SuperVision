import Foundation
import simd
@main struct NativeTrailGeometryChecks {
 static func main() {
  var count=0
  func check(_ ok:Bool,_ label:String){precondition(ok,label);count+=1;print("PASS",label)}
  let input:[ReachDisplayPoint]=[.init([0,0,-1]),.init([0.1,0,-1]),.init([10,0,-1]),.init([10.1,0,-1])]
  let mesh=NativeReachTrailGeometry.make(points:input,segments:[0,0,1,1])
  check(mesh.dashes>0 && mesh.dashes<30,"tracking gap is not bridged")
  check(mesh.vertices.allSatisfy {$0.x<0.11 || $0.x>9.99},"no mesh vertices in unobserved gap")
  check(mesh.vertices.allSatisfy {abs($0.z+1)<0.01},"native forward z never receives Unity reflection")
  check(mesh.indices.allSatisfy {Int($0)<mesh.vertices.count},"triangle indices reference valid vertices")
  check(mesh.vertices.count==mesh.dashes*8 && mesh.indices.count==mesh.dashes*12,"bounded cross-strip geometry")
  let coarse=NativeReachTrailGeometry.make(points:input,segments:[0,0,1,1],spacing:0.05)
  check(coarse.dashes<mesh.dashes,"spacing parameter changes dash density")
  let long=NativeReachTrailGeometry.make(points:[.init([0,0,-1]),.init([10000,0,-1])],segments:[0,0])
  check(long.dashes<=2048,"long traces stay within entity/mesh budget")
  check(NativeReachTrailGeometry.make(points:[],segments:[]).dashes==0,"new motion has no old trail geometry")
  check(NativeReachTrailGeometry.make(points:input,segments:[0]).vertices.isEmpty,"mismatched segmentation is rejected")
  let broken=NativeReachTrailGeometry.make(points:[.init([0,0,-1]),.init([.nan,0,-1]),.init([0.1,0,-1])],segments:[0,0,0])
  check(broken.vertices.isEmpty,"invalid coordinates cannot create geometry")
  print("NATIVE TRAIL CHECKS:",count)
 }
}
