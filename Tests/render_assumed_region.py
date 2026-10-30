"""Developer-only orthographic/isometric SVG from the same JSON consumed by Unity."""
from pathlib import Path
import json, math, sys, html
source=Path(sys.argv[1]); output=Path(sys.argv[2])
result=json.loads(source.read_text()); svg=[]
svg.append('<svg xmlns="http://www.w3.org/2000/svg" width="1400" height="1020" viewBox="0 0 1400 1020"><rect width="1400" height="1020" fill="#f7f9fc"/>')
def text(x,y,value,size=16,color='#263447'):
    svg.append(f'<text x="{x}" y="{y}" font-family="Arial,sans-serif" font-size="{size}" fill="{color}">{html.escape(value)}</text>')
def vec(p):return (p['x'],p['y'],p['z'])
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def add(a,b):return tuple(x+y for x,y in zip(a,b))
def mul(a,s):return tuple(x*s for x in a)
def norm(a):return math.sqrt(sum(x*x for x in a))
def project(p,c,cx,cy,kind='iso',scale=360):
    x,y,z=sub(p,c)
    if kind=='front':return (cx+scale*x,cy-scale*y,z)
    if kind=='top':return (cx+scale*x,cy+scale*z,y)
    yaw,pitch=math.radians(32),math.radians(23)
    xx=math.cos(yaw)*x-math.sin(yaw)*z;zz=math.sin(yaw)*x+math.cos(yaw)*z
    return (cx+scale*xx,cy-scale*(math.cos(pitch)*y-math.sin(pitch)*zz),math.sin(pitch)*y+math.cos(pitch)*zz)
def polygon(points,fill,stroke,opacity,width=.7):
    coords=' '.join(f'{p[0]:.2f},{p[1]:.2f}' for p in points)
    svg.append(f'<polygon points="{coords}" fill="{fill}" stroke="{stroke}" fill-opacity="{opacity}" stroke-width="{width}"/>')
text(42,43,'AssumedReachRegion | synthetic developer verification',28)
text(42,74,'Measured protocol proxies (dots), raw radial boundary (wire), contracted candidate surface (fill).',17)
text(42,100,'Engineering assumptions only. No measured shoulder, clinical safety claim, body/obstacle clearance, or global rear closure.',15,'#7b4350')
for column,arm in enumerate(result['arms']):
    r=arm['assumedRegion']; c=vec(r['center']); color='#1b9a9a' if column==0 else '#9b68c9';cx=350+700*column
    svg.append(f'<rect x="{25+700*column}" y="125" width="650" height="545" rx="18" fill="white" stroke="#dce3ec"/>')
    text(55+700*column,160,f"{arm['hand'].upper()} | {r['status']}",22)
    text(55+700*column,188,f"{len(r['boundarySamples'])} proxies / {len(r['nodes'])} nodes / {len(r['triangles'])} angular faces",15)
    nodes=[vec(n['position']) for n in r['nodes']]; faces=[f['indices'] for f in r['triangles']];margin=r['parameters']['inwardMargin']
    for face in faces:
        for i in face:
            p=project(nodes[i],c,cx,414);pc=project(c,c,cx,414)
            svg.append(f'<line x1="{pc[0]}" y1="{pc[1]}" x2="{p[0]:.2f}" y2="{p[1]:.2f}" stroke="{color}" stroke-opacity=".035"/>')
    ordered=sorted(faces,key=lambda f:sum(project(nodes[i],c,cx,414)[2] for i in f)/3)
    for face in ordered:
        polygon([project(nodes[i],c,cx,414) for i in face],'none','#5880ab',0,.65)
    # Subdivide each planar raw patch and radially offset it. The contracted query
    # boundary is r(direction)-margin, not a plane offset by a clinical clearance.
    for face in ordered:
        a,b,d=[nodes[i] for i in face];count=4
        def sample(i,j):
            p=add(a,add(mul(sub(b,a),i/count),mul(sub(d,a),j/count)));delta=sub(p,c);length=norm(delta)
            return project(add(c,mul(delta,max(0,length-margin)/length)),c,cx,414)
        for i in range(count):
            for j in range(count-i):
                polygon([sample(i,j),sample(i+1,j),sample(i,j+1)],color,'none',.15)
                if j<count-i-1:polygon([sample(i+1,j),sample(i+1,j+1),sample(i,j+1)],color,'none',.15)
    for sample in r['boundarySamples']:
        p=project(vec(sample['position']),c,cx,414)
        svg.append(f'<circle cx="{p[0]:.2f}" cy="{p[1]:.2f}" r="1.65" fill="#136452" opacity=".65"/>')
    svg.append(f'<circle cx="{cx}" cy="414" r="5" fill="#d45151"/>')
    text(55+700*column,608,'Fitted geometric center (red), not an anatomical shoulder.',14)
    text(55+700*column,634,f"center = ({c[0]:.3f}, {c[1]:.3f}, {c[2]:.3f}) m; radial margin = {margin:.3f} m",14)
for kind,cx in [('front',350),('top',1050)]:
    svg.append(f'<rect x="{cx-325}" y="690" width="650" height="255" rx="18" fill="white" stroke="#dce3ec"/>')
    text(cx-295,723,f'{kind.upper()} projection | both arms in the common head-fixed frame',17)
    origin=(0,-.24,-.25)
    for arm,color in zip(result['arms'],['#1b9a9a','#9b68c9']):
        r=arm['assumedRegion'];nodes=[vec(n['position']) for n in r['nodes']]
        for f in r['triangles']:
            polygon([project(nodes[i],origin,cx,824,kind,200) for i in f['indices']],color,color,.08,.3)
        cc=project(vec(r['center']),origin,cx,824,kind,200)
        svg.append(f'<circle cx="{cc[0]:.2f}" cy="{cc[1]:.2f}" r="3" fill="#d45151"/>')
text(40,980,'Open/white directions remain unknown. Fit-to-proxy discrepancy is not sensor accuracy. See JSON for exact query geometry.',15)
text(40,1005,'Generated from workspace.json; display projection/tessellation is a development illustration, not a new app screen.',14)
svg.append('</svg>');output.write_text('\n'.join(svg)+'\n')
