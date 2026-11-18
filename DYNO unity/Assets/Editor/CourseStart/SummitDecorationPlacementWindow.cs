#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.ExperimentalClimb;

public sealed class SummitDecorationPlacementWindow : EditorWindow
{
    public const string SettingsPath="Assets/Resources/SummitDecorationPlacement.asset";
    static readonly string[] Labels={"깃발 + 캐릭터 전체", "깃발", "Cha06 · 주황 삼각", "Cha05 · 초록 홀드", "Cha10 · 분홍 캐릭터", "Cha04 · 청록 달"};
    [SerializeField] int selected;
    [SerializeField] SummitDecorationPlacementSettings.Pose[] draft;
    string message="";
    Vector2 scroll;
    [MenuItem("Tools/SuperVision/현재 정상 배치 저장")]
    public static void SaveCurrent()
    {
        var window=GetWindow<SummitDecorationPlacementWindow>("정상 배치");
        // Capture the live preview first. During script reload OnDisable captures
        // the same poses in the serialized draft before closing the preview stage.
        window.CaptureDraft();
        if(window.draft==null || window.draft.Length!=SummitDecorationPlacementSettings.Paths.Length)
        {
            EditorUtility.DisplayDialog("정상 배치 저장", "먼저 정상 배치 미리보기를 열고 배치해주세요.", "확인");
            return;
        }
        try
        {
            Save(window.draft);
            window.message="전체 배치를 저장했습니다. 다음 게임 실행과 새 빌드에 적용됩니다.";
            window.ShowNotification(new GUIContent("정상 배치 저장 완료"));
            window.Repaint();
            Debug.Log("SUMMIT_PLACEMENT_SAVED: "+SettingsPath);
        }
        catch(ArgumentException error){EditorUtility.DisplayDialog("정상 배치 저장 실패",error.Message,"확인");}
    }
    [MenuItem("Tools/SuperVision/정상 깃발·캐릭터 배치 편집")]
    public static void Open()
    {
        var window=GetWindow<SummitDecorationPlacementWindow>("정상 배치");
        window.titleContent=new GUIContent("정상 배치");window.minSize=new Vector2(380,500);
        var main=EditorGUIUtility.GetMainWindowPosition();window.position=new Rect(main.xMax-410,main.y+80,390,610);
        window.Show();if(!EditorApplication.isPlayingOrWillChangePlaymode)window.OpenPreview();
    }
    void OnEnable(){EditorApplication.playModeStateChanged+=PlayStateChanged;}
    void OnDisable()
    {
        EditorApplication.playModeStateChanged-=PlayStateChanged;CaptureDraft();
        if(StageUtility.GetCurrentStage() is SummitDecorationPreviewStage)StageUtility.GoToMainStage();
    }
    void CaptureDraft()
    {
        var stage=StageUtility.GetCurrentStage() as SummitDecorationPreviewStage;
        if(stage!=null && stage.Marker!=null)draft=SummitDecorationPlacementSettings.Capture(stage.Marker);
    }
    void PlayStateChanged(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.ExitingEditMode && StageUtility.GetCurrentStage() is SummitDecorationPreviewStage)
        {CaptureDraft();StageUtility.GoToMainStage();}
    }
    void OpenPreview()
    {
        var stage=StageUtility.GetCurrentStage() as SummitDecorationPreviewStage;
        if(stage==null)
        {
            stage=CreateInstance<SummitDecorationPreviewStage>();StageUtility.GoToStage(stage,true);
            if(stage.Marker!=null && draft!=null)SummitDecorationPlacementSettings.Apply(stage.Marker,Vector3.zero,draft);
        }
        if(stage.Marker!=null){stage.FrameView();stage.Select(selected);message="모델을 선택해 옮기고 ‘전체 배치 저장’을 누르세요.";}
    }
    public static void Save(SummitDecorationPlacementSettings.Pose[] poses)
    {
        if(poses==null || poses.Length!=SummitDecorationPlacementSettings.Paths.Length)throw new ArgumentException("정상 장식 5개와 전체 그룹이 필요합니다.");
        for(int i=0;i<poses.Length;i++)
        {
            var pose=poses[i];
            if(pose.path!=SummitDecorationPlacementSettings.Paths[i] || !Finite(pose.position) || !Finite(pose.scale) || pose.scale.x<=0 || pose.scale.y<=0 || pose.scale.z<=0
                || !Finite(new Vector3(pose.rotation.x,pose.rotation.y,pose.rotation.z)) || float.IsNaN(pose.rotation.w) || float.IsInfinity(pose.rotation.w)
                || Mathf.Abs(Quaternion.Dot(pose.rotation,pose.rotation)-1)>.001f)
                throw new ArgumentException("위치·회전에는 유효한 숫자, 크기에는 0보다 큰 값을 입력하세요.");
        }
        var settings=AssetDatabase.LoadAssetAtPath<SummitDecorationPlacementSettings>(SettingsPath);
        if(settings==null){settings=CreateInstance<SummitDecorationPlacementSettings>();settings.poses=(SummitDecorationPlacementSettings.Pose[])poses.Clone();AssetDatabase.CreateAsset(settings,SettingsPath);}
        else{Undo.RecordObject(settings,"정상 배치 저장");settings.poses=(SummitDecorationPlacementSettings.Pose[])poses.Clone();EditorUtility.SetDirty(settings);}
        AssetDatabase.SaveAssetIfDirty(settings);
    }
    static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);
    void OnGUI()
    {
        EditorGUILayout.LabelField("정상 깃발·캐릭터 함께 편집",EditorStyles.boldLabel);
        if(EditorApplication.isPlayingOrWillChangePlaymode){EditorGUILayout.HelpBox("Play 모드를 종료하면 편집할 수 있습니다.",MessageType.Info);return;}
        EditorGUILayout.HelpBox("① 아래 목록 또는 Scene에서 모델 선택\n② 위치·크기 조절 → ③ 전체 배치 저장\n캐릭터는 사용자 착지 지점을 향해 자동 회전합니다. 깃발과 전체 그룹의 회전은 직접 조절할 수 있습니다.",MessageType.Info);
        var stage=StageUtility.GetCurrentStage() as SummitDecorationPreviewStage;
        if(stage==null || stage.Marker==null){if(GUILayout.Button("정상 바위와 장식 미리보기 열기",GUILayout.Height(35)))OpenPreview();return;}
        var active=Selection.activeTransform;
        for(int i=0;i<Labels.Length;i++)if(active==stage.Target(i)){selected=i;break;}
        EditorGUI.BeginChangeCheck();var choice=EditorGUILayout.Popup("편집할 대상",selected,Labels);
        if(EditorGUI.EndChangeCheck()){selected=choice;stage.Select(selected);GUIUtility.ExitGUI();}
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button("선택한 대상 보기")){stage.Select(selected);SceneView.lastActiveSceneView?.FrameSelected();}
            if(GUILayout.Button("전체 시점 맞추기"))stage.FrameView();
        }
        stage.Animate=EditorGUILayout.Toggle("애니메이션 보기",stage.Animate);
        scroll=EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("정상의 모든 장식",EditorStyles.boldLabel);
        for(int i=0;i<Labels.Length;i++)
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button((i==selected?"● ":"")+Labels[i])){selected=i;stage.Select(i);}
                if(GUILayout.Button("지면",GUILayout.Width(45)))
                {message=stage.PutOnSurface(stage.Target(i))?"바위 표면에 맞췄습니다.":"이 위치에는 바위 표면이 없습니다.";}
            }
        }
        EditorGUILayout.Space();EditorGUILayout.LabelField(Labels[selected]+" · 로컬 좌표",EditorStyles.boldLabel);
        var target=stage.Target(selected);
        if(target!=null)
        {
            EditorGUI.BeginChangeCheck();
            var p=EditorGUILayout.Vector3Field("위치 (m)",target.localPosition);
            Vector3 r;
            using(new EditorGUI.DisabledScope(selected>=2))
                r=EditorGUILayout.Vector3Field(selected>=2?"회전 (자동)":"회전 (도)",target.localEulerAngles);
            var s=EditorGUILayout.Vector3Field("크기",target.localScale);
            if(EditorGUI.EndChangeCheck()){Undo.RecordObject(target,"정상 장식 조절");target.localPosition=p;target.localRotation=Quaternion.Euler(r);target.localScale=s;SceneView.RepaintAll();}
        }
        EditorGUILayout.LabelField("W 이동 · E 회전 · R 크기  /  0.1m = 10cm",EditorStyles.miniLabel);
        EditorGUILayout.EndScrollView();EditorGUILayout.Space();
        if(GUILayout.Button("전체 배치 저장",GUILayout.Height(36)))
        {
            try{SummitFlagMarker.FaceCharactersTowardLanding(stage.Marker,Vector3.zero);Save(SummitDecorationPlacementSettings.Capture(stage.Marker));CaptureDraft();message="전체 배치를 저장했습니다. 다음 게임 실행과 새 빌드에 적용됩니다.";ShowNotification(new GUIContent("정상 배치 저장 완료"));}
            catch(ArgumentException error){message=error.Message;}
        }
        if(GUILayout.Button("전체를 저장된 배치로 되돌리기")){stage.ReloadSaved();CaptureDraft();stage.Select(selected);message="저장된 전체 배치를 불러왔습니다.";}
        if(!string.IsNullOrEmpty(message))EditorGUILayout.HelpBox(message,MessageType.None);
        if(GUILayout.Button("미리보기 닫고 숲 씬으로 돌아가기")){CaptureDraft();StageUtility.GoToMainStage();}
    }
    void OnInspectorUpdate(){Repaint();}
}
#endif
