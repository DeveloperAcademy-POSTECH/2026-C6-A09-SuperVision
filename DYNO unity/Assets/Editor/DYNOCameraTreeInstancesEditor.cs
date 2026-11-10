using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(DYNOCameraTreeInstances))]
public sealed class DYNOCameraTreeInstancesEditor : Editor
{
    enum EditMode { Move, Rotate, Scale }
    int selected = -1;
    EditMode mode = EditMode.Move;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var trees = (DYNOCameraTreeInstances)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Scene Tree Editing", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Scene 뷰에서 나무 위의 원을 클릭해 선택한 다음 핸들을 드래그하세요. 변경은 Undo와 씬 저장을 지원합니다.", MessageType.Info);
        mode = (EditMode)GUILayout.Toolbar((int)mode, new[] { "이동", "회전", "크기" });
        int count = trees.instances == null ? 0 : trees.instances.Length;
        EditorGUILayout.LabelField(selected >= 0 && selected < count ? $"선택한 나무: {selected + 1} / {count}" : "Scene 뷰에서 나무를 선택하세요.");
        if (GUILayout.Button("Scene 뷰 새로고침")) SceneView.RepaintAll();
    }

    void OnSceneGUI()
    {
        var trees = (DYNOCameraTreeInstances)target;
        if (trees.instances == null || !trees.mesh) return;
        if (selected >= trees.instances.Length) selected = -1;
        var root = trees.transform;
        Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
        for (int i = 0; i < trees.instances.Length; i++)
        {
            var item = trees.instances[i];
            Vector3 baseWorld = root.TransformPoint(item.position);
            float height = Mathf.Max(0.5f, trees.mesh.bounds.max.y * item.scale + 0.5f);
            Vector3 marker = baseWorld + root.up * height;
            float size = HandleUtility.GetHandleSize(marker) * 0.12f;
            Handles.color = i == selected ? new Color(1f, 0.65f, 0.1f, 1f) : new Color(0.2f, 1f, 0.95f, 1f);
            if (Handles.Button(marker, Quaternion.identity, size, size * 1.4f, Handles.SphereHandleCap))
            {
                selected = i;
                Repaint();
                SceneView.RepaintAll();
            }
            if (i == selected) Handles.Label(marker + root.up * size * 1.7f, $"나무 {i + 1}");
        }
        if (selected < 0) return;
        var t = trees.instances[selected];
        Vector3 worldPosition = root.TransformPoint(t.position);
        EditorGUI.BeginChangeCheck();
        if (mode == EditMode.Move)
        {
            Vector3 moved = Handles.PositionHandle(worldPosition, Quaternion.identity);
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(trees, "Move instanced tree"); t.position = root.InverseTransformPoint(moved); Commit(trees, t); }
        }
        else if (mode == EditMode.Rotate)
        {
            Quaternion worldRotation = root.rotation * Quaternion.Euler(0, t.rotationY, 0);
            Quaternion rotated = Handles.RotationHandle(worldRotation, worldPosition);
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(trees, "Rotate instanced tree"); t.rotationY = (Quaternion.Inverse(root.rotation) * rotated).eulerAngles.y; Commit(trees, t); }
        }
        else
        {
            float handleSize = HandleUtility.GetHandleSize(worldPosition);
            float scale = Handles.ScaleValueHandle(t.scale, worldPosition, root.rotation, handleSize, Handles.ConeHandleCap, 0.05f);
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(trees, "Scale instanced tree"); t.scale = Mathf.Max(0.05f, scale); Commit(trees, t); }
        }
    }
    void Commit(DYNOCameraTreeInstances trees, DYNOCameraTreeInstances.TreeInstance item)
    {
        trees.instances[selected] = item;
        EditorUtility.SetDirty(trees);
        Repaint();
        SceneView.RepaintAll();
    }
}
