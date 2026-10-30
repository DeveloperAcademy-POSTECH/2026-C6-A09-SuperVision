#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using SuperVision.ReachData;
using UnityEngine;

namespace SuperVision.CourseStart
{
    // Isolated developer preview; never reads or writes real patient measurements.
    public sealed class MockCourseStart : MonoBehaviour
    {
        public enum Phase { Choose, Preparing, Countdown, Playing, Error, Ready }
        public Phase CurrentPhase { get; private set; } = Phase.Choose;
        public int Countdown { get; private set; }
        public int Touched { get; private set; }
        public string Message { get; private set; } = "모의 측정 데이터 · 개발용";
        public int HoldCount => generated == null ? 0 : generated.transform.childCount - 1;
        public TextAsset simulatorFixture;
        public Material previewMaterial;
        public bool autoStartPreview;
        public bool simulatorWorkflow;
#if UNITY_VISIONOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RC_CoursePreviewCommand();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_CoursePreviewPublish(int phase, int countdown, int count);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void RC_CoursePreviewOpen();
#endif
        TextMesh statusText;
        GameObject generated;
        Coroutine run;

        void Start()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (simulatorWorkflow) { RC_CoursePreviewPublish(0,0,0); RC_CoursePreviewOpen(); }
#endif
            if (!autoStartPreview) return;
            var status = new GameObject("SIMULATED preview status");
            statusText = status.AddComponent<TextMesh>(); statusText.anchor = TextAnchor.MiddleCenter;
            statusText.characterSize = .04f; statusText.fontSize = 48;
            status.transform.position = new Vector3(0, 0.25f, 1.4f);
            Begin();
        }
        void Update() {
#if UNITY_VISIONOS && !UNITY_EDITOR
            if (simulatorWorkflow) {
                int command = RC_CoursePreviewCommand();
                if (command == 1) SelectMock();
                if (command == 2) Begin();
                if (command == 3 && generated != null) foreach (var h in generated.GetComponentsInChildren<MockHold>()) { if (!h.touched) { Touch(h); break; } }
                if (command == 4) ResetPreview();
                RC_CoursePreviewPublish((int)CurrentPhase, Countdown, Touched);
            }
#endif
 if (statusText != null) statusText.text = "SIMULATED - DEVELOPMENT\n" + (CurrentPhase == Phase.Countdown ? "START IN " + Countdown : CurrentPhase.ToString().ToUpperInvariant()); }
        public void SelectMock()
        {
            if (CurrentPhase != Phase.Choose && CurrentPhase != Phase.Error) return;
            try { ReadFixture(); CurrentPhase = Phase.Ready; Message = "모의 측정 결과 준비 완료"; }
            catch (Exception e) { CurrentPhase = Phase.Error; Message = e.Message; }
        }
        public void Begin() { if (CurrentPhase != Phase.Ready) return; run = StartCoroutine(Prepare()); }
        IEnumerator Prepare()
        {
            CurrentPhase = Phase.Preparing; Message = "모의 코스를 준비하고 있어요";
            yield return null;
            try { Generate(); }
            catch (Exception e) { CurrentPhase = Phase.Error; Message = "코스를 준비하지 못했어요: " + e.Message; yield break; }
            CurrentPhase = Phase.Countdown;
            for (int i = 3; i > 0; i--) { Countdown = i; yield return new WaitForSecondsRealtime(1); }
            Countdown = 0; CurrentPhase = Phase.Playing; Message = "연습 시작 · 모의 데이터"; run = null;
        }
        Result ReadFixture()
        {
            var fixture = simulatorFixture;
#if UNITY_EDITOR
            if (fixture == null) fixture = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Editor/CourseStart/Fixtures/SyntheticWorkspace.json");
#endif
            if (fixture == null) throw new InvalidOperationException("개발용 측정 데이터를 찾지 못했어요");
            Result result = ReachWorkspaceReader.Read(fixture.text);
            if (!result.isSynthetic || result.arms == null) throw new InvalidOperationException("모의 데이터만 사용할 수 있어요");
            return result;
        }
        void Generate()
        {
            Result result = ReadFixture();
            var candidates = new List<Vector3>();
            foreach (var arm in result.arms)
            {
                if (arm?.workspace?.points == null) continue;
                foreach (var point in arm.workspace.points)
                    if (point?.position != null) candidates.Add(point.position.Vector);
            }
            if (candidates.Count < 5) throw new InvalidOperationException("유효한 후보가 부족해요");
            // Visualisation only: synthetic fixture points mapped into a flat test wall.
            // It is not a registration or reachable-hold calculation.
            if (generated != null) Destroy(generated);
            generated = new GameObject("MOCK course");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "Development wall";
            if (previewMaterial != null) { wall.GetComponent<Renderer>().material = previewMaterial; wall.GetComponent<Renderer>().material.color = Color.gray; }
            wall.transform.SetParent(generated.transform); wall.transform.position = new Vector3(0, 1.1f, 2); wall.transform.localScale = new Vector3(2, 2, .05f);
            if (autoStartPreview || simulatorWorkflow) wall.transform.position = new Vector3(0, 0, 2);
            for (int i = 0; i < 5; i++)
            {
                Vector3 p = candidates[(candidates.Count - 1) * i / 4];
                var hold = GameObject.CreatePrimitive(PrimitiveType.Sphere); hold.name = "Mock hold " + (i + 1);
                if (previewMaterial != null) { hold.GetComponent<Renderer>().material = previewMaterial; hold.GetComponent<Renderer>().material.color = Color.blue; }
                hold.AddComponent<MockHold>().owner = this; hold.transform.SetParent(generated.transform); hold.transform.position = new Vector3(Mathf.Clamp(p.x, -.8f, .8f), Mathf.Clamp(1.1f + p.y, .25f, 1.9f), 1.93f); hold.transform.localScale = Vector3.one * .10f;
                if (autoStartPreview || simulatorWorkflow) hold.transform.position = new Vector3(-.6f + i * .3f, -.2f + (i % 2) * .4f, 1.9f);
            }
            if (simulatorWorkflow && Camera.main != null)
            {
                var head = Camera.main.transform;
                var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (forward.sqrMagnitude > .01f) generated.transform.SetPositionAndRotation(head.position, Quaternion.LookRotation(forward));
            }
        }
        public void Touch(MockHold hold)
        { if (CurrentPhase != Phase.Playing || hold.touched) return; hold.touched = true; Touched++; Message = "연습 · " + Touched + "/5 · 모의 데이터"; }
        public void ResetPreview()
        {
            if(run != null) StopCoroutine(run); run = null;
            if (generated != null) Destroy(generated); generated = null;
            Touched = 0; Countdown = 0; CurrentPhase = Phase.Choose; Message = "모의 측정 데이터 · 개발용";
        }
        void OnGUI()
        {
            const float width=460; GUILayout.BeginArea(new Rect(24,24,width,220), GUI.skin.box);
            GUILayout.Label("MOCK DATA · DEVELOPMENT ONLY"); GUILayout.Label(Message);
            if (CurrentPhase == Phase.Choose || CurrentPhase == Phase.Error) { if (GUILayout.Button("모의 측정 결과 사용", GUILayout.Height(45))) SelectMock(); }
            if (CurrentPhase == Phase.Ready && GUILayout.Button("게임 시작", GUILayout.Height(45))) Begin();
            if (CurrentPhase == Phase.Countdown) GUILayout.Label("START IN " + Countdown);
            if (CurrentPhase == Phase.Playing && GUILayout.Button("다시하기 · Reset", GUILayout.Height(45))) ResetPreview();
            GUILayout.EndArea();
        }
    }
    public sealed class MockHold : MonoBehaviour
    {
        public MockCourseStart owner; public bool touched;
        void OnMouseDown() { if (owner != null) owner.Touch(this); }
    }
}
#endif
