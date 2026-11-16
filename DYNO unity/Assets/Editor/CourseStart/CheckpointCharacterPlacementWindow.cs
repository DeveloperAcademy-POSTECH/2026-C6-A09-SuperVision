#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.ExperimentalClimb;

public sealed class CheckpointCharacterPlacementWindow : EditorWindow
{
    public const string SettingsPath="Assets/Resources/CheckpointCharacterPlacement.asset";
    [SerializeField] int checkpoint;
    [SerializeField] Vector3 firstDraft,secondDraft;
    [SerializeField] bool hasFirstDraft,hasSecondDraft;
    string message="";
    string Label=>checkpoint==0?"Cha07":"Cha12";
    [MenuItem("Tools/SuperVision/Cha07 배치 편집")]
    public static void Open()=>OpenTarget(0);
    [MenuItem("Tools/SuperVision/Cha12 배치 편집")]
    public static void OpenCha12()=>OpenTarget(1);
    static void OpenTarget(int target)
    {
        var window=GetWindow<CheckpointCharacterPlacementWindow>("체크포인트 배치");
        window.titleContent=new GUIContent("체크포인트 배치");
        window.CaptureDraft();window.checkpoint=target;
        window.minSize=new Vector2(340,370);
        var main=EditorGUIUtility.GetMainWindowPosition();
        window.position=new Rect(main.xMax-370,main.y+80,350,410);
        window.Show();
        if(!EditorApplication.isPlayingOrWillChangePlaymode)window.OpenPreview();
    }
    void OnEnable(){EditorApplication.playModeStateChanged+=PlayStateChanged;}
    void OnDisable()
    {
        EditorApplication.playModeStateChanged-=PlayStateChanged;
        CaptureDraft();
        if(StageUtility.GetCurrentStage() is CheckpointCharacterPreviewStage)StageUtility.GoToMainStage();
    }
    void CaptureDraft()
    {
        var stage=StageUtility.GetCurrentStage() as CheckpointCharacterPreviewStage;
        if(stage==null || stage.Character==null)return;
        if(stage.SecondCheckpoint){secondDraft=stage.Character.localPosition;hasSecondDraft=true;}
        else{firstDraft=stage.Character.localPosition;hasFirstDraft=true;}
    }
    void PlayStateChanged(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.ExitingEditMode && StageUtility.GetCurrentStage() is CheckpointCharacterPreviewStage){CaptureDraft();StageUtility.GoToMainStage();}
    }
    void OpenPreview()
    {
        var stage=StageUtility.GetCurrentStage() as CheckpointCharacterPreviewStage;
        bool second=checkpoint==1;
        if(stage!=null && stage.SecondCheckpoint!=second){CaptureDraft();StageUtility.GoToMainStage();stage=null;}
        if(stage==null)
        {
            stage=CreateInstance<CheckpointCharacterPreviewStage>();stage.SecondCheckpoint=second;
            StageUtility.GoToStage(stage,true);
            if(stage.Character!=null && (second?hasSecondDraft:hasFirstDraft))stage.Character.localPosition=second?secondDraft:firstDraft;
        }
        if(stage.Character!=null){stage.FrameView();message="Scene 창의 화살표를 드래그한 뒤 ‘위치 저장’을 누르세요.";}
    }
    public static void SaveOffset(Vector3 offset)=>SaveOffset(true,offset);
    public static void SaveOffset(bool secondCheckpoint,Vector3 offset)
    {
        if(!Finite(offset.x)||!Finite(offset.y)||!Finite(offset.z))throw new ArgumentException("위치에는 유효한 숫자를 입력하세요.");
        var settings=AssetDatabase.LoadAssetAtPath<CheckpointCharacterPlacementSettings>(SettingsPath);
        if(settings==null)
        {
            settings=CreateInstance<CheckpointCharacterPlacementSettings>();
            settings.firstOffset=CheckpointCharacterMarker.GetSavedOffset(false);
            settings.secondOffset=CheckpointCharacterMarker.GetSavedOffset(true);
            settings.secondYawOffsetDegrees=CheckpointCharacterMarker.GetSavedYawOffset(true);
            if(secondCheckpoint)settings.secondOffset=offset;else settings.firstOffset=offset;
            AssetDatabase.CreateAsset(settings,SettingsPath);
        }
        else
        {
            Undo.RecordObject(settings,(secondCheckpoint?"Cha12":"Cha07")+" 위치 저장");
            if(secondCheckpoint)settings.secondOffset=offset;else settings.firstOffset=offset;
            EditorUtility.SetDirty(settings);
        }
        AssetDatabase.SaveAssetIfDirty(settings);
    }
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    void OnGUI()
    {
        EditorGUILayout.LabelField("체크포인트 캐릭터 위치 편집",EditorStyles.boldLabel);
        if(EditorApplication.isPlayingOrWillChangePlaymode){EditorGUILayout.HelpBox("상단 ▶를 꺼서 Play 모드를 종료하세요.",MessageType.Info);return;}
        EditorGUI.BeginChangeCheck();
        int target=EditorGUILayout.Popup("편집할 캐릭터",checkpoint,new[]{"첫 번째 체크포인트 · Cha07","두 번째 체크포인트 · Cha12"});
        if(EditorGUI.EndChangeCheck()){CaptureDraft();checkpoint=target;OpenPreview();GUIUtility.ExitGUI();}
        EditorGUILayout.HelpBox("Play 없이 조절합니다.\n① 캐릭터 선택 → ② 화살표 드래그 → ③ 위치 저장\n크기와 저장된 회전 보정값은 유지합니다.",MessageType.Info);
        var stage=StageUtility.GetCurrentStage() as CheckpointCharacterPreviewStage;
        if(stage==null || stage.Character==null){if(GUILayout.Button("바위와 "+Label+" 미리보기 열기",GUILayout.Height(35)))OpenPreview();return;}
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button(Label+" 선택"))stage.SelectCharacter();
            if(GUILayout.Button("시점 맞추기"))stage.FrameView();
        }
        stage.Animate=EditorGUILayout.Toggle("애니메이션 보기",stage.Animate);
        EditorGUI.BeginChangeCheck();var position=EditorGUILayout.Vector3Field("위치 (m)",stage.Character.localPosition);
        if(EditorGUI.EndChangeCheck()){Undo.RecordObject(stage.Character,Label+" 이동");stage.Character.localPosition=position;SceneView.RepaintAll();}
        EditorGUILayout.LabelField("X 좌우 · Y 높이 · Z 앞뒤  /  0.1 = 10cm",EditorStyles.miniLabel);
        if(GUILayout.Button("바위 위에 놓기"))
        {
            if(stage.TryGetSurface(position,out float height)){Undo.RecordObject(stage.Character,Label+" 지면에 놓기");position.y=height;stage.Character.localPosition=position;message="바위 표면 높이에 맞췄습니다.";}
            else message="이 위치에는 바위가 없습니다. 바위 안쪽으로 옮겨주세요.";
        }
        if(GUILayout.Button("저장된 위치로 되돌리기"))
        {
            Undo.RecordObject(stage.Character,Label+" 저장 위치 복원");
            stage.Character.localPosition=CheckpointCharacterMarker.GetSavedOffset(checkpoint==1);CaptureDraft();message="저장된 위치를 불러왔습니다.";
        }
        EditorGUILayout.Space();
        if(GUILayout.Button(Label+" 위치 저장",GUILayout.Height(36)))
        {
            SaveOffset(stage.SecondCheckpoint,stage.Character.localPosition);CaptureDraft();message=Label+" 위치를 저장했습니다. 다음 게임 실행과 새 빌드에 적용됩니다.";
            ShowNotification(new GUIContent(Label+" 위치 저장 완료"));
        }
        if(!string.IsNullOrEmpty(message))EditorGUILayout.HelpBox(message,MessageType.None);
        if(GUILayout.Button("미리보기 닫고 숲 씬으로 돌아가기")){CaptureDraft();StageUtility.GoToMainStage();}
    }
    void OnInspectorUpdate(){Repaint();}
}
#endif
