import json,sys,numpy as np
s=json.load(open(sys.argv[1] if len(sys.argv)>1 else '.local-work/natural-mesh.json'));v=np.array([[p['x'],p['y'],p['z']] for p in s['vertices']]).reshape(-1,3,3);a=v[:,0];e1=v[:,1]-a;e2=v[:,2]-a
fail=[];count=0
for h,p in enumerate(s['holds']):
 target=np.array([p['x'],p['y'],p['z']-.08])
 for dx in [-.15,0,.15]:
  for dy in [-.15,.15,.35]:
   eye=np.array([dx,p['y']+dy,0]);d=target-eye
   cross=np.cross(np.broadcast_to(d,e2.shape),e2);det=np.einsum('ij,ij->i',e1,cross);valid=abs(det)>1e-9;inv=np.divide(1,det,out=np.zeros_like(det),where=valid)
   sv=eye-a;u=np.einsum('ij,ij->i',sv,cross)*inv;q=np.cross(sv,e1);w=q@d*inv;t=np.einsum('ij,ij->i',e2,q)*inv
   hit=valid&(u>=0)&(w>=0)&(u+w<=1)&(t>0)&(t<1)
   count+=1
   if hit.any():fail.append((h,dx,dy))
print('View ray samples:',count,'occluded:',len(fail));print(fail[:15])

if fail: raise SystemExit(1)
