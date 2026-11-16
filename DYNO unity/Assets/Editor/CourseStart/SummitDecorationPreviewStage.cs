#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SuperVision.ExperimentalClimb;

public sealed class SummitDecorationPreviewStage : PreviewSceneStage
{
    [SerializeField] Transform root,marker;
    [SerializeField] Mesh previewMesh;
    [SerializeField] Material previewMaterial;
    [SerializeField] MeshCollider surface;
    [SerializeField] bool animate=true;
    [SerializeField] SceneView configuredView;
    [SerializeField] bool previousLighting,previousSkybox;
    [SerializeField] int previousVisibleLayers,previousLockedLayers;
    [SerializeField] PivotRotation previousPivotRotation;
    const int PreviewLayer=30;
    double lastTick;
    public Transform Marker=>marker;
    public bool Animate {get=>animate;set=>animate=value;}
    public Transform Target(int index)=>marker==null?null:index==0?marker:marker.Find(SummitDecorationPlacementSettings.Paths[index]);
    protected override GUIContent CreateHeaderContent()=>new GUIContent("정상 깃발·캐릭터 배치 미리보기");
    protected override bool OnOpenStage()
    {
        if(!base.OnOpenStage())return false;
        previousPivotRotation=Tools.pivotRotation;
        root=new GameObject("정상 배치 미리보기").transform;SceneManager.MoveGameObjectToScene(root.gameObject,scene);
        var route=new FloatingDemoCourse(mainCourse:true,finalIsland:true);
        float deck=route[route.Count-1].position.y+.33f;
        var landing=new Vector3(route.TranslationFor(route.Count-1).x,deck,route[route.Count-1].position.z+.52f);
        previewMesh=route.BuildIslands(deck);
        var rock=new GameObject("정상 바위 (고정)");rock.transform.SetParent(root,false);rock.transform.localPosition=-landing;
        rock.AddComponent<MeshFilter>().sharedMesh=previewMesh;
        previewMaterial=new Material(Resources.Load<Shader>("CliffSurface"));
        previewMaterial.SetTexture("_BaseMap",Resources.Load<Texture2D>("FloatingRocks/Stone"));
        previewMaterial.SetFloat("_TextureTiling",1);previewMaterial.SetFloat("_NormalStrength",0);
        previewMaterial.SetFloat("_TerrainColors",1);previewMaterial.SetFloat("_Reveal",1.1f);
        previewMaterial.SetFloat("_RevealTopY",deck);previewMaterial.SetFloat("_RevealBottomY",0);
        previewMaterial.SetFloat("_ZWrite",1);previewMaterial.renderQueue=2000;
        rock.AddComponent<MeshRenderer>().sharedMaterial=previewMaterial;
        surface=rock.AddComponent<MeshCollider>();surface.sharedMesh=previewMesh;rock.hideFlags=HideFlags.NotEditable;
        ReloadSaved();EditorApplication.update+=Tick;Selection.selectionChanged+=SelectAssetRoot;
        return true;
    }
    public void ReloadSaved()
    {
        if(marker!=null){Selection.objects=new Object[0];DestroyImmediate(marker.gameObject);}
        marker=SummitFlagMarker.PlaceOnFinalSummit(root,Vector3.zero).transform;
        marker.name="깃발 + 캐릭터 전체 (함께 이동)";
        foreach(var item in root.GetComponentsInChildren<Transform>(true))item.gameObject.layer=PreviewLayer;
        foreach(var animator in marker.GetComponentsInChildren<Animator>())animator.enabled=false;
    }
    protected override void OnCloseStage()
    {
        EditorApplication.update-=Tick;Selection.selectionChanged-=SelectAssetRoot;
        if(Selection.activeGameObject!=null && Selection.activeGameObject.scene==scene)Selection.objects=new Object[0];
        if(configuredView!=null)
        {
            Tools.visibleLayers=previousVisibleLayers;Tools.lockedLayers=previousLockedLayers;
            configuredView.sceneLighting=previousLighting;configuredView.sceneViewState.showSkybox=previousSkybox;
        }
        Tools.pivotRotation=previousPivotRotation;
        base.OnCloseStage();
        if(previewMesh!=null)DestroyImmediate(previewMesh);
        if(previewMaterial!=null)DestroyImmediate(previewMaterial);
    }
    public void FrameView()
    {
        var view=SceneView.lastActiveSceneView;if(view==null)view=EditorWindow.GetWindow<SceneView>();
        if(configuredView==null)
        {
            configuredView=view;previousLighting=view.sceneLighting;previousSkybox=view.sceneViewState.showSkybox;
            previousVisibleLayers=Tools.visibleLayers;previousLockedLayers=Tools.lockedLayers;
        }
        Tools.visibleLayers=1<<PreviewLayer;Tools.lockedLayers&=~(1<<PreviewLayer);
        view.sceneLighting=false;view.sceneViewState.showSkybox=false;
        var bounds=new Bounds(marker.position,Vector3.one*.4f);
        foreach(var renderer in marker.GetComponentsInChildren<Renderer>())bounds.Encapsulate(renderer.bounds);
        view.LookAt(bounds.center,Quaternion.LookRotation(new Vector3(0,-.55f,1),Vector3.up),Mathf.Max(1,bounds.size.magnitude*.8f),false,true);
        Select(0);view.Repaint();
    }
    public void Select(int index)
    {
        var target=Target(index);if(target==null)return;
        Selection.activeGameObject=target.gameObject;Tools.current=Tool.Move;Tools.pivotRotation=PivotRotation.Global;
    }
    void SelectAssetRoot()
    {
        if(marker==null)return;
        var mapped=new List<Object>();bool changed=false;
        foreach(var selected in Selection.objects)
        {
            var go=selected as GameObject;
            if(go==null){mapped.Add(selected);continue;}
            Transform target=go.transform;
            for(int i=1;i<SummitDecorationPlacementSettings.Paths.Length;i++)
            {
                var candidate=Target(i);
                if(candidate!=null && target!=candidate && target.IsChildOf(candidate)){target=candidate;changed=true;break;}
            }
            if(!mapped.Contains(target.gameObject))mapped.Add(target.gameObject);
        }
        if(changed)Selection.objects=mapped.ToArray();
    }
    void Tick()
    {
        if(marker==null)return;
        double now=EditorApplication.timeSinceStartup;if(now-lastTick<1d/30)return;lastTick=now;
        SummitFlagMarker.FaceCharactersTowardLanding(marker,Vector3.zero);
        if(!animate){SceneView.RepaintAll();return;}
        foreach(var animator in marker.GetComponentsInChildren<Animator>())
        {
            if(animator.runtimeAnimatorController==null)continue;
            foreach(var clip in animator.runtimeAnimatorController.animationClips)
                if(clip!=null && clip.length>0)clip.SampleAnimation(animator.gameObject,(float)(now%clip.length));
        }
        SceneView.RepaintAll();
    }
    public bool PutOnSurface(Transform target)
    {
        if(target==null || surface==null)return false;
        Physics.SyncTransforms();var point=target.position;
        if(!surface.Raycast(new Ray(new Vector3(point.x,3,point.z),Vector3.down),out var hit,6))return false;
        Undo.RecordObject(target,"정상 장식 지면에 놓기");point.y=hit.point.y;target.position=point;return true;
    }
}
#endif
