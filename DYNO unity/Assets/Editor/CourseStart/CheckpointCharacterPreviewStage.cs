#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SuperVision.ExperimentalClimb;

public sealed class CheckpointCharacterPreviewStage : PreviewSceneStage
{
    [SerializeField] Transform character;
    [SerializeField] Mesh previewMesh;
    [SerializeField] Material previewMaterial;
    [SerializeField] MeshCollider surface;
    [SerializeField] bool animate=true;
    [SerializeField] SceneView configuredView;
    [SerializeField] bool previousLighting,previousSkybox;
    const int PreviewLayer=30;
    [SerializeField] int previousVisibleLayers,previousLockedLayers;
    [SerializeField] PivotRotation previousPivotRotation;
    double lastTick;
    [SerializeField] bool secondCheckpoint=true;
    public bool SecondCheckpoint {get=>secondCheckpoint;set=>secondCheckpoint=value;}
    public string CharacterLabel=>secondCheckpoint?"Cha12":"Cha07";
    public Transform Character=>character;
    public bool Animate {get=>animate;set=>animate=value;}
    protected override GUIContent CreateHeaderContent()=>new GUIContent(CharacterLabel+" 배치 미리보기");
    protected override bool OnOpenStage()
    {
        if(!base.OnOpenStage())return false;
        previousPivotRotation=Tools.pivotRotation;
        // Some terrain detail batches still draw across preview-stage boundaries.
        // A temporary view-layer mask isolates the preview and is restored on close.
        var root=new GameObject(CharacterLabel+" 배치 미리보기");SceneManager.MoveGameObjectToScene(root,scene);
        var route=new FloatingDemoCourse(mainCourse:secondCheckpoint);
        float deck=secondCheckpoint?route[route.Count-1].position.y+.33f:route.Bounds.max.y+.45f;
        var landing=secondCheckpoint
            ?new Vector3(route.TranslationFor(route.Count-1).x,deck,route[route.Count-1].position.z+.52f)
            :new Vector3(0,deck,FloatingDemoCourse.Depth+.6f);
        previewMesh=route.BuildIslands(deck);
        var rock=new GameObject("바위 (고정)");rock.transform.SetParent(root.transform,false);rock.transform.localPosition=-landing;
        rock.AddComponent<MeshFilter>().sharedMesh=previewMesh;
        previewMaterial=new Material(Resources.Load<Shader>("CliffSurface"));
        previewMaterial.SetTexture("_BaseMap",Resources.Load<Texture2D>(secondCheckpoint?"FloatingRocks/Stone":"FloatingRocks/TutorialStone"));
        previewMaterial.SetFloat("_UseRockUV",secondCheckpoint?0:1);
        previewMaterial.SetFloat("_TerrainColors",1);previewMaterial.SetFloat("_Reveal",1.1f);
        previewMaterial.SetFloat("_RevealTopY",deck);previewMaterial.SetFloat("_RevealBottomY",0);
        previewMaterial.SetFloat("_ZWrite",1);previewMaterial.renderQueue=2000;
        rock.AddComponent<MeshRenderer>().sharedMaterial=previewMaterial;
        surface=rock.AddComponent<MeshCollider>();surface.sharedMesh=previewMesh;rock.hideFlags=HideFlags.NotEditable;
        character=CheckpointCharacterMarker.Place(root.transform,Vector3.zero,secondCheckpoint).transform;
        character.name=CharacterLabel+" - 이것을 드래그하세요";
        foreach(var item in root.GetComponentsInChildren<Transform>(true))item.gameObject.layer=PreviewLayer;
        foreach(var animator in character.GetComponentsInChildren<Animator>())animator.enabled=false;
        EditorApplication.update+=Tick;
        Selection.selectionChanged+=KeepCharacterSelected;
        return true;
    }
    protected override void OnCloseStage()
    {
        EditorApplication.update-=Tick;
        Selection.selectionChanged-=KeepCharacterSelected;
        if(Selection.activeGameObject!=null && Selection.activeGameObject.scene==scene)Selection.activeGameObject=null;
        if(configuredView!=null){Tools.visibleLayers=previousVisibleLayers;Tools.lockedLayers=previousLockedLayers;}
        Tools.pivotRotation=previousPivotRotation;
        if(configuredView!=null){configuredView.sceneLighting=previousLighting;configuredView.sceneViewState.showSkybox=previousSkybox;}
        base.OnCloseStage();
        if(previewMesh!=null)DestroyImmediate(previewMesh);
        if(previewMaterial!=null)DestroyImmediate(previewMaterial);
    }
    public void FrameView()
    {
        var view=SceneView.lastActiveSceneView;if(view==null)view=EditorWindow.GetWindow<SceneView>();
        if(configuredView==null){configuredView=view;previousLighting=view.sceneLighting;previousSkybox=view.sceneViewState.showSkybox;previousVisibleLayers=Tools.visibleLayers;previousLockedLayers=Tools.lockedLayers;}
        Tools.visibleLayers=1<<PreviewLayer;Tools.lockedLayers&=~(1<<PreviewLayer);
        view.sceneLighting=false;view.sceneViewState.showSkybox=false;
        var pivot=new Vector3(-.6f,.08f,.65f);
        var direction=pivot-new Vector3(0,1.35f,-.4f);
        view.LookAt(pivot,Quaternion.LookRotation(direction,Vector3.up),1.05f,false,true);
        Selection.activeGameObject=character.gameObject;Tools.current=Tool.Move;Tools.pivotRotation=PivotRotation.Global;view.Repaint();
    }
    void Tick()
    {
        if(character==null)return;
        double now=EditorApplication.timeSinceStartup;if(now-lastTick<1d/30)return;lastTick=now;
        var p=character.localPosition;
        character.localRotation=Quaternion.LookRotation(new Vector3(-p.x,0,-p.z).sqrMagnitude>.00001f?new Vector3(-p.x,0,-p.z):Vector3.back,Vector3.up);
        if(!animate)return;
        foreach(var animator in character.GetComponentsInChildren<Animator>())
            foreach(var clip in animator.runtimeAnimatorController.animationClips)
                clip.SampleAnimation(animator.gameObject,(float)(EditorApplication.timeSinceStartup%clip.length));
        SceneView.RepaintAll();
    }
    void KeepCharacterSelected()
    {
        var selected=Selection.activeTransform;
        if(character!=null && selected!=null && selected!=character && selected.IsChildOf(character))
            Selection.activeGameObject=character.gameObject;
    }
    public void SelectCharacter()
    {
        Selection.activeGameObject=character.gameObject;Tools.current=Tool.Move;Tools.pivotRotation=PivotRotation.Global;
    }
    public bool TryGetSurface(Vector3 position,out float y)
    {
        Physics.SyncTransforms();
        if(surface!=null && surface.Raycast(new Ray(new Vector3(position.x,3,position.z),Vector3.down),out var hit,6)){y=hit.point.y;return true;}
        y=0;return false;
    }
}
#endif
