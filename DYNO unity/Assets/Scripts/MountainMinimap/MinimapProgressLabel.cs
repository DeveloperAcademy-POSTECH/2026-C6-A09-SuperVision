using UnityEngine;
namespace SuperVision.MountainMinimap {
    public sealed class MinimapProgressLabel : MonoBehaviour {
        Material cardMaterial;
        Mesh cardMesh;
        Renderer cardRenderer;
        Vector3 center;
        int previous=-1;
        public Bounds LocalBounds { get; private set; }
        public void Initialize(Bounds rock, float dioramaCenterZ) {
            var shader=Resources.Load<Shader>("MinimapCallout");
            cardMaterial=new Material(shader) { mainTexture=Resources.Load<Texture2D>("MinimapProgressAtlas") };
            // +Z is toward the viewer, so -X is the viewer's right.
            const float width=.68f,height=width*112f/256f;
            // Place the card edge beside the rock, at the whole diorama's central depth.
            center=new Vector3(rock.min.x-width/2-.08f,rock.center.y,dioramaCenterZ);
            cardMesh=new Mesh { name="Montserrat progress label" };
            cardMesh.vertices=new[]{center+new Vector3(width/2,-height/2,0),center+new Vector3(-width/2,-height/2,0),center+new Vector3(-width/2,height/2,0),center+new Vector3(width/2,height/2,0)};
            cardMesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            cardMesh.triangles=new[]{0,1,2,0,2,3};cardMesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh=cardMesh;
            cardRenderer=gameObject.AddComponent<MeshRenderer>();cardRenderer.sharedMaterial=cardMaterial;
            cardRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            LocalBounds=new Bounds(center,new Vector3(width,height,.08f));
            SetProgress(0);SetAlpha(0);
        }
        public void SetProgress(float value) {
            int percent=Mathf.Clamp(Mathf.FloorToInt(value*100+.0001f),0,100);
            if(percent==previous)return;previous=percent;
            float x=percent%6/6f,y=(16-percent/6)/17f;
            // Small inset avoids sampling neighboring tiles.
            float ix=1f/1536,iy=1f/1904;
            cardMesh.uv=new[]{new Vector2(x+ix,y+iy),new Vector2(x+1f/6-ix,y+iy),new Vector2(x+1f/6-ix,y+1f/17-iy),new Vector2(x+ix,y+1f/17-iy)};
        }
        public void SetAlpha(float alpha) {
            cardRenderer.enabled=alpha>.001f;
            cardMaterial.SetColor("_Color",new Color(1,1,1,alpha));
        }
        void OnDestroy() { Destroy(cardMesh);Destroy(cardMaterial); }
    }
}
