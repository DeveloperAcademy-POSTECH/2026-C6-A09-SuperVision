import Foundation
@main struct PlotGeometryChecks {
 static func main() {
  let a = GameResultPoint(x: -0.3, y: -0.4, z: -0.7), b = GameResultPoint(x: 0.4, y: 0.2, z: -0.2)
  let geometry = GameMovementPlotGeometry(points: [a,b])
  let front = geometry.project(a,yaw:0,pitch:0), side = geometry.project(a,yaw:Double.pi/2,pitch:0)
  precondition(abs(front.x - (a.x-geometry.center.x)/geometry.radius) < 0.00001)
  precondition(abs(side.x - (a.z-geometry.center.z)/geometry.radius) < 0.00001)
  precondition(abs(front.y - geometry.project(a,yaw:0,pitch:0.6).y) > 0.01)
  let scale = geometry.radius
  for angle in [-Double.pi, 0, Double.pi/2] {
   let p = geometry.project(b,yaw:angle,pitch:0.4)
   precondition(p.x.isFinite && p.y.isFinite && abs(p.x) <= 1 && abs(p.y) <= 1)
   precondition(geometry.radius == scale)
  }
  let marks = GameMovementPlotGeometry.marks([a,a,b, .init(x:.nan,y:0,z:0)])
  precondition(marks.count == 2 && marks[0].count == 2 && marks[0].position == a)
  precondition(marks[1].count == 1 && marks[1].position == b)
  let empty = GameMovementPlotGeometry(points: [])
  precondition(empty.radius.isFinite && empty.radius > 0)
  print("PASS: shared XYZ bounds, yaw/pitch rotation, stable metre scale, occupied cells only, visit counts, finite/empty input")
 }
}
