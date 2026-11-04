import json,numpy as np,matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
from mpl_toolkits.mplot3d.art3d import Poly3DCollection
s=json.load(open('.local-work/natural-mesh.json'))
v=np.array([[p['x'],p['z'],p['y']] for p in s['vertices']]);t=v.reshape(-1,3,3)
h=np.array([[p['x'],p['z']-.04,p['y']] for p in s['holds']])
n=-np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]);n/=np.maximum(np.linalg.norm(n,axis=1)[:,None],1e-10)
light=np.array([-.4,-.7,.7]);light/=np.linalg.norm(light)
shade=.5+.5*np.maximum(0,n@light); colors=np.clip(shade[:,None]*np.array([.55,.6,.53]),0,1)
fig=plt.figure(figsize=(14,9),facecolor='#eaf0ef')
for i,(elev,az,title) in enumerate([(10,-90,'Front'),(20,-62,'Oblique')]):
 ax=fig.add_subplot(1,2,i+1,projection='3d',computed_zorder=False);ax.set_facecolor('#eaf0ef')
 ax.add_collection3d(Poly3DCollection(t,facecolors=colors,edgecolors='none',antialiased=False,zorder=1))
 ax.scatter(*h.T,c='#ffc83d',s=20,depthshade=False,zorder=2)
 ax.set(xlim=(-3.3,3.3),ylim=(-.3,2.3),zlim=(-.9,5.6));ax.set_box_aspect((6.6,2.6,6.5));ax.view_init(elev,az);ax.set_axis_off();ax.set_title(title,color='#31463c',fontsize=17)
fig.suptitle('DYNO #51 — generated mesh preview',fontsize=23,color='#263a33');fig.text(.5,.06,'Actual mesh geometry • neutral shading • yellow points = hold anchors\nOffline inspection, not a Unity or Vision Pro screenshot',ha='center',color='#455b51',fontsize=12)
plt.savefig('.local-work/natural-cliff-preview.png',dpi=140,bbox_inches='tight')
