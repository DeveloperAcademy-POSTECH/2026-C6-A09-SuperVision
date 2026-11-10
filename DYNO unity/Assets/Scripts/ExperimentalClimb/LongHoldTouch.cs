#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
using SuperVision.Climbing;

namespace SuperVision.ExperimentalClimb
{
    public sealed class LongHoldTouch : MonoBehaviour
    {
        static readonly int[] TouchIDs={ Shader.PropertyToID("_LeftTouch"),Shader.PropertyToID("_RightTouch") };
        WideHoldSurface surface;
        ParticleSystem dust;
        HoldFeedbackController dustSource;
        Transform scenery;
        MeshRenderer[] renderers;
        Material[][] materials;
        public void Initialize(WideHoldSurface hold, HoldFeedbackController source, Transform movingFrame)
        {
            surface=hold;
            scenery=movingFrame;
            renderers=hold.GetComponentsInChildren<MeshRenderer>(true);
            materials=new Material[renderers.Length][];
            for(int i=0;i<renderers.Length;i++) materials[i]=renderers[i].sharedMaterials;
            dustSource=source;
        }
        public void Show(int hand,Vector3 contact)
        {
            var point=surface.SurfacePoint(contact);
            var origin=point-transform.forward*.012f;
            if(dust==null) dust=dustSource.CreateTouchDust(transform,scenery);
            if(!dust.isPlaying) dust.Play();
            HoldFeedbackController.EmitChalk(dust,scenery,origin,48);
            for(int i=0;i<renderers.Length;i++)
            {
                var relative=point-renderers[i].transform.position;
                var stamp=new Vector4(relative.x,relative.y,relative.z,Time.timeSinceLevelLoad);
                foreach(var material in materials[i])
                    if(material!=null && material.HasProperty(TouchIDs[hand])) material.SetVector(TouchIDs[hand],stamp);
            }
        }
    }
}
#endif
