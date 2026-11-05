"""Explicit synthetic fixtures. Never invoked as a measurement fallback."""
from pathlib import Path
import copy,json,math,uuid
ROOT=Path(__file__).resolve().parents[1]
BASE=json.loads((ROOT/'DYNO unity/Assets/Scenes/PersonalizedSyntheticWorkspace.json').read_text())
OUT=ROOT/'DYNO unity/Assets/Resources/GeneratedWorkspaces';OUT.mkdir(parents=True,exist_ok=True)
def pos(v):return dict(zip('xyz',v))
def vec(a,b):return [x-y for x,y in zip(a,b)]
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):return [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]
for name,scale in [('wide',(1,1)),('narrow',(.62,.62)),('asymmetric',(1,.78)),('insufficient',(1,1))]:
 data=copy.deepcopy(BASE);data['generatedAt']='2026-11-05T00:00:00Z';data['isSynthetic']=True
 for h,arm in enumerate(data['arms']):
  c=[-.14 if h==0 else .14,-.08,-.43];r=[v*scale[h] for v in [.46,.49,.35]]
  reg=arm['assumedRegion'];reg['center']=pos(c);reg['centerMethod']='explicitSyntheticEllipsoidFixture';reg['fitDiagnostics']=None
  reg['assumptions']=['Explicit synthetic fixture; no human observations.','Analytic ellipsoid triangulation for engineering tests only.','No clinical maximum or comfort interpretation.','Never substitute for missing measured data.'];reg['parameters']['inwardMargin']=.015;reg['parameters']['maximumAngularGapDegrees']=90
  reg['nodes']=[];reg['boundarySamples']=[];reg['triangles']=[]
  dirs=[[0,-1,0]]
  for e in [-60,-30,0,30,60]:
   for n in range(12):
    a=n*math.pi/6;e1=e*math.pi/180;dirs.append([math.sin(a)*math.cos(e1),math.sin(e1),-math.cos(a)*math.cos(e1)])
  dirs.append([0,1,0])
  for n,d in enumerate(dirs):
   radius=1/math.sqrt(sum((d[k]/r[k])**2 for k in range(3)));p=[c[k]+d[k]*radius for k in range(3)];ids=[f'fixture-{h}-{n}-{j}' for j in range(3)]
   reg['boundarySamples'].append({'observationID':ids[0],'route':['horizontalSweep','frontalArc','sagittalArc'][n%3],'selection':'syntheticFixture','segmentID':0,'time':float(n),'position':pos(p),'startPosition':pos(c),'supportIDs':ids})
   reg['nodes'].append({'position':pos(p),'radius':radius,'observationID':ids[0],'route':['horizontalSweep','frontalArc','sagittalArc'][n%3],'evidence':'syntheticFixture','supportIDs':ids})
  faces=[]
  for j in range(12):faces.append([0,1+j,1+(j+1)%12]);faces.append([61,49+j,49+(j+1)%12])
  for ring in range(4):
   for j in range(12):
    a=1+ring*12+j;b=1+ring*12+(j+1)%12;c1=a+12;d1=b+12;faces.extend([[a,b,c1],[b,d1,c1]])
  for f in faces:
   a,b,c1=[dirs[n] for n in f]
   if dot(cross(vec(b,a),vec(c1,a)),a)<0:f.reverse()
   reg['triangles'].append({'indices':f})
  arm['workspace']=None
  model=arm['boundaryModel'];model['center']=reg['center'];model['centerSource']='explicitSyntheticFixture';model['bins']=[]
  for ei in range(-6,7):
   for ai in ([0] if abs(ei)==6 else range(-12,12)):
    e=ei*math.pi/12;a=ai*math.pi/12;d=[math.sin(a)*math.cos(e),math.sin(e),-math.cos(a)*math.cos(e)]
    radius=1/math.sqrt(sum((d[k]/r[k])**2 for k in range(3)))
    model['bins'].append({'azimuthIndex':ai,'elevationIndex':ei,'direction':pos(d),'radius':radius,'confidence':1,'status':'observed','sampleCount':1})
  model['observedBinCount']=len(model['bins']);model['inferredBinCount']=0
 if name=='insufficient':
  data['arms'][1]['assumedRegion']['status']='insufficient';data['arms'][1]['assumedRegion']['insufficiencyReasons']=['explicit_fixture_missing_support'];data['arms'][1]['assumedRegion']['triangles']=[]
 p=OUT/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=False,separators=(',',':'))+'\n')
 if not p.with_suffix('.json.meta').exists():p.with_suffix('.json.meta').write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nTextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
for p in [OUT,OUT.parent]:
 meta=p.with_name(p.name+'.meta')
 if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
