#if UNITY_EDITOR
using SuperVision.Climbing;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(HoldPlacementAuthoring))]
public sealed class HoldPlacementAuthoringEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();

        HoldPlacementAuthoring placement = (HoldPlacementAuthoring)target;
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("Build / Update Hold"))
                placement.BuildOrUpdate();
            if (GUILayout.Button("Fit Sphere Collider To Visual"))
                placement.FitColliderToVisual();
        }

        EditorGUILayout.HelpBox(
            "Assign the model child to Visual, choose its hand and profile, then build. " +
            "Models, materials, and colors can later be swapped through Visual and the shared profile.",
            MessageType.Info);
    }
}
#endif
