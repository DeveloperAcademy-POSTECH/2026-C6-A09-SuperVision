using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SuperVision.Climbing;
using SuperVision.ExperimentalClimb;

[InitializeOnLoad]
public static class NewHoldAssetSetup
{
    const string Models="Assets/Models/NewHolds/", Prefabs="Assets/Prefabs/NewHolds/", Key="NewHolds.Check";
    static readonly string[] Names={"Hold06_Cross","Hold07","Hold08","Hold09","Hold10","Hold11","Hold12_Large","Hold13_Large"};
    static int index;
    static double deadline;
    static ExperimentalClimbRun run;
    static NewHoldAssetSetup(){if(SessionState.GetBool(Key,false))Attach();}

    [MenuItem("Tools/SuperVision/Prepare new hold prefabs")]
    public static void Bake()
    {
        foreach(string name in Names)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Models+name+".fbx");
            if (name == "Hold06_Cross" && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
            var root=PrefabUtility.LoadPrefabContents("Assets/Prefabs/Hold_Base.prefab");
            try
            {
                root.name=name;
                var visual=root.transform.Find("Visual");
                var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Hold_Active.mat");
                foreach(Transform child in visual.Cast<Transform>().ToArray())UnityEngine.Object.DestroyImmediate(child.gameObject);
                foreach(var c in visual.GetComponents<Component>())if(c is MeshRenderer || c is MeshFilter)UnityEngine.Object.DestroyImmediate(c);
                visual.localScale=Vector3.one;
                var model=new GameObject("Model");
                model.transform.SetParent(visual,false);
                PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Models+name+".fbx"),model.transform);
                var bounds=BoundsOf(model);
                // Align the thin imported axis with the existing holder's front/back axis.
                if(bounds.size.y<bounds.size.z)model.transform.localRotation=Quaternion.Euler(-90,0,0);
                else model.transform.localRotation=Quaternion.identity;
                model.transform.localRotation = Quaternion.AngleAxis(180, Vector3.forward) * model.transform.localRotation;
                bounds=BoundsOf(model);
                if(bounds.size.z>=Mathf.Min(bounds.size.x,bounds.size.y))throw new Exception("Front axis is not aligned: "+name);
                VerifyBackPlane(model, bounds);
                bool basic=Array.IndexOf(Names,name)>=1 && Array.IndexOf(Names,name)<=5;
                if(basic)model.transform.localScale*=ExperimentalClimbRun.NewBasicHoldSize/Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
                bounds=BoundsOf(model);
                model.transform.position-=new Vector3(bounds.center.x,bounds.center.y,bounds.max.z);
                foreach(var renderer in model.GetComponentsInChildren<Renderer>())renderer.sharedMaterials=Enumerable.Repeat(material,renderer.sharedMaterials.Length).ToArray();
                var hold=new SerializedObject(root.GetComponent<ClimbingHold>());
                hold.FindProperty("useRandomModelVariant").boolValue=false;
                hold.FindProperty("holdId").stringValue=name;
                hold.ApplyModifiedPropertiesWithoutUndo();
                var placement=new SerializedObject(root.GetComponent<HoldPlacementAuthoring>());
                placement.FindProperty("holdId").stringValue=name;placement.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root,Prefabs+name+".prefab");
                Debug.Log("NEW_HOLD_PREPARED "+name+" bounds="+BoundsOf(model));
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        Directory.CreateDirectory("Assets/Resources/NewHoldModels/Basic");
        Directory.CreateDirectory("Assets/Resources/NewHoldModels/Cross");
        AssetDatabase.Refresh();
        foreach (string name in Names.Take(6))
        {
            var root = PrefabUtility.LoadPrefabContents(Prefabs+name+".prefab");
            try
            {
                var visual = root.transform.Find("Visual");
                var model = UnityEngine.Object.Instantiate(visual.gameObject);
                model.name = name;
                model.AddComponent<HoldModelVariant>().cross = name == "Hold06_Cross";
                string group = name == "Hold06_Cross" ? "Cross" : "Basic";
                PrefabUtility.SaveAsPrefabAsset(model,"Assets/Resources/NewHoldModels/"+group+"/"+name+".prefab");
                UnityEngine.Object.DestroyImmediate(model);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
    }
    static void VerifyBackPlane(GameObject model, Bounds bounds)
    {
        float frontArea = 0, backArea = 0;
        float tolerance = bounds.size.z * .025f;
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = filter.transform.TransformPoint(vertices[triangles[i]]);
                var b = filter.transform.TransformPoint(vertices[triangles[i+1]]);
                var c = filter.transform.TransformPoint(vertices[triangles[i+2]]);
                float area = Vector3.Cross(b-a,c-a).magnitude * .5f;
                if (Mathf.Max(a.z,Mathf.Max(b.z,c.z)) < bounds.min.z+tolerance) frontArea += area;
                if (Mathf.Min(a.z,Mathf.Min(b.z,c.z)) > bounds.max.z-tolerance) backArea += area;
            }
        }
        if (backArea <= frontArea)
            throw new Exception("Flat back faces player: " + model.name + " front=" + frontArea + " back=" + backArea);
        Debug.Log("NEW_HOLD_BACK_PLANE_PASS front=" + frontArea + " back=" + backArea);
    }

    static Bounds BoundsOf(GameObject model)
    {
        var renderers=model.GetComponentsInChildren<Renderer>();var b=renderers[0].bounds;
        foreach(var r in renderers.Skip(1))b.Encapsulate(r.bounds);
        return b;
    }
    public static void BakeAndVerify()
    {
        Bake();EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();
        SessionState.SetBool(Key,true);Attach();EditorApplication.isPlaying=true;
    }
    static void Attach(){index=0;deadline=EditorApplication.timeSinceStartup+150;EditorApplication.update+=Tick;}
    static void Tick()
    {
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("New hold effect check timed out");
            if(!EditorApplication.isPlaying)return;
            if(run==null)
            {
                var root=new GameObject("New hold test");var scenery=new GameObject("Moving scenery").transform;scenery.SetParent(root.transform,false);
                run=root.AddComponent<ExperimentalClimbRun>();run.Initialize(AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs+Names[index]+".prefab"),scenery,new FloatingDemoCourse());
                return;
            }
            if(!run.VisualsFitted)return;
            ChalkFeedbackChecks.Verify(run);
            foreach(var hold in run.Holds)
            {
                var feedback=hold.GetComponent<HoldFeedbackController>();
                feedback.SetCourseAccent(Color.cyan,true);feedback.PulseArrival();feedback.SetState(HoldFeedbackState.Completed);feedback.ResetFeedback();
                if(hold.GetComponent<OrientedHoldContact>().LocalBounds.size.sqrMagnitude<=0)throw new Exception("Empty contact");
                if(hold.GetComponentsInChildren<AudioSource>().Length==0)throw new Exception("Audio feedback missing");
            }
            Debug.Log("NEW_HOLD_EFFECT_PASS "+Names[index]);UnityEngine.Object.DestroyImmediate(run.gameObject);run=null;index++;
            if(index==Names.Length){SessionState.EraseBool(Key);Debug.Log("NEW_HOLDS_ALL_PASS 8 prefabs / fitted contacts / shared feedback / chalk / dust / audio sources");EditorApplication.Exit(0);}
        }
        catch(Exception e){Debug.LogException(e);SessionState.EraseBool(Key);EditorApplication.Exit(1);}
    }
}
