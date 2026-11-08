#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using UnityEngine;
namespace SuperVision.ExperimentalClimb {
    // Temporary test overlay. It observes the same decisions used by the motor.
    public sealed class HoldContactDiagnostic : MonoBehaviour {
        public ExperimentalClimbRun Run;
        TextMesh label;
        float next;
        void LateUpdate() {
            if(Run==null||Run.Motor==null)return;
            if(label==null) {
                var root=new GameObject("Hold contact test status");root.transform.SetParent(transform,false);
                label=root.AddComponent<TextMesh>();label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                root.GetComponent<MeshRenderer>().material=label.font.material;
                label.fontSize=48;label.characterSize=.0026f;label.anchor=TextAnchor.MiddleCenter;label.color=Color.white;
            }
            var camera=Camera.main;if(camera==null)return;
            label.gameObject.SetActive(!Run.IsPaused&&!Run.IsCompleted);
            label.transform.position=camera.transform.TransformPoint(new Vector3(0,-.18f,.7f));
            label.transform.rotation=camera.transform.rotation;
            if(Time.unscaledTime<next)return;next=Time.unscaledTime+.1f;
            label.text="HOLD TEST 127.3\n"+Describe(0)+"\n"+Describe(1);
        }
        string Describe(int hand) {
            var provider=Run.Motor.Grips as PrototypeGripProvider;
            string state=provider?.Status(hand)??"WAIT";
            float distance=provider?.NearestDistance(hand)??float.PositiveInfinity;
            string cm=float.IsInfinity(distance)?"":$"  {distance*100:F1}cm";
            return (hand==0?"L":"R")+(Run.AffectedHand==hand?" affected: ":" healthy: ")+state+cm;
        }
    }
}
#endif
