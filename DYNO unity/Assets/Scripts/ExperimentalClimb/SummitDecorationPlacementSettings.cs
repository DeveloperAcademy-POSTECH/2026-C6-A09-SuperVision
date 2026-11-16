#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System;
using UnityEngine;
namespace SuperVision.ExperimentalClimb
{
    // Local poses of the flag and companion roots; animation stays on their children.
    public sealed class SummitDecorationPlacementSettings : ScriptableObject
    {
        [Serializable]
        public struct Pose
        {
            public string path;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
            public Pose(string path,Transform target)
            {
                this.path=path;position=target.localPosition;rotation=target.localRotation;scale=target.localScale;
            }
        }
        public Pose[] poses=Array.Empty<Pose>();
        public static readonly string[] Paths={"", "Summit flag", "SummitCharacters/Orange_Wedge", "SummitCharacters/Green_Pockets", "SummitCharacters/Peach_Knob", "SummitCharacters/Teal_Crescent"};
        public static Pose[] Capture(Transform marker)
        {
            var result=new Pose[Paths.Length];
            for(int i=0;i<Paths.Length;i++)
            {
                var target=i==0?marker:marker.Find(Paths[i]);
                if(target==null)throw new InvalidOperationException("Summit decoration missing: "+Paths[i]);
                result[i]=new Pose(Paths[i],target);
            }
            return result;
        }
        public static void Apply(Transform marker,Vector3 landing,Pose[] saved)
        {
            if(saved==null)return;
            foreach(var pose in saved)
            {
                // Only authored decoration roots may be changed, never animation bones.
                if(Array.IndexOf(Paths,pose.path)<0)continue;
                var target=string.IsNullOrEmpty(pose.path)?marker:marker.Find(pose.path);
                if(target==null)continue;
                target.localPosition=pose.position+(string.IsNullOrEmpty(pose.path)?landing:Vector3.zero);
                target.localRotation=pose.rotation;target.localScale=pose.scale;
            }
        }
    }
}
#endif
