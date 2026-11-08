using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    public sealed class CourseLabelMaterial : MonoBehaviour
    {
        public Material Owned;
        void OnDestroy() { if(Owned!=null) Destroy(Owned); }
    }
}
