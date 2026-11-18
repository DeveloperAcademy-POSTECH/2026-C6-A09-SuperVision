#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_VISIONOS
using System.Collections.Generic;
using SuperVision.Climbing;
using UnityEngine;

namespace SuperVision.ExperimentalClimb
{
    public sealed class CrossHoldJumps : MonoBehaviour
    {
        readonly List<int> candidates = new List<int>();
        ExperimentalClimbRun run;
        ClimbPrototypeSettings settings;
        SummitTopOut action;
        int selected;
        public SummitTopOut ActiveAction => action;
        public int SelectedIndex => action==null ? -1 : selected;
        bool engaged;
        Transform gauge;
        Material gaugeMaterial;

        public void Initialize(ExperimentalClimbRun owner, ClimbPrototypeSettings gripSettings)
        {
            run = owner;
            settings = JsonUtility.FromJson<ClimbPrototypeSettings>(JsonUtility.ToJson(gripSettings));
            settings.contactPadding = ExperimentalClimbRun.CrossContactPadding;
            settings.maximumGripSlack = ExperimentalClimbRun.CrossGripSlack;
            for (int i = 0; i < run.Count; i++)
            {
                if (!run.Holds[i].IsCrossHold) continue;
                candidates.Add(i);
                run.Holds[i].GetComponent<HoldFeedbackController>().ExternalContactAudio=true;
                run.Holds[i].GetComponent<HoldFeedbackController>()
                    .SetCourseAccent(FloatingDemoCourse.HoldLime);
            }
            if (candidates.Count == 0) return;
            var observer=gameObject.AddComponent<CrossHoldAudioObserver>();observer.Run=run;
            gauge = GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
            Destroy(gauge.GetComponent<Collider>());
            gauge.SetParent(run.MovingRoot, false);
            gauge.localScale = Vector3.one * .145f;
            gaugeMaterial = new Material(Resources.Load<Shader>("JumpCharge"));
            gauge.GetComponent<Renderer>().sharedMaterial = gaugeMaterial;
            gauge.gameObject.SetActive(false);
        }

        public bool Step(ClimbHandFrame left, ClimbHandFrame right, double now, float headHeight, float dt)
        {
            if (run.Rope != null || run.Summit != null) return false;
            if (action == null)
            {
                foreach (int i in candidates)
                {
                    if (!Fresh(left,now) || !Fresh(right,now) ||
                        run.Distance(i,left.contact) > settings.contactPadding ||
                        run.Distance(i,right.contact) > settings.contactPadding) continue;
                    if (AvailableJump(headHeight)<=.05f) continue;
                    selected = i;
                    var center = run.transform.InverseTransformPoint(run.Holds[i].transform.position);
                    action = new SummitTopOut(center,center+Vector3.right*.001f,Vector3.zero,
                        settings,new PrototypeGripProvider(settings));
                    action.SurfaceDistance = point => run.Distance(selected,point);
                    var hold=run.Holds[i];
                    var sound=hold.GetComponent<BilateralHoldAudio>()??hold.gameObject.AddComponent<BilateralHoldAudio>();
                    action.JumpLaunched+=sound.PlayLaunch;
                    action.JumpEnabled = true;
                    action.JumpOnly = true;
                    action.LaunchPastHolds = true;
                    break;
                }
            }
            if (action == null) return false;
            action.HeadHeight = headHeight;
            action.EstimatedShoulderDrop = run.estimatedShoulderDrop;
            action.MinimumPull = -run.Motor.Height;
            action.MaximumJumpHeight = AvailableJump(headHeight);
            action.Step(left,right,now,dt);
            bool both = action.Grips.Held(0) >= 0 && action.Grips.Held(1) >= 0;
            bool owns = both || action.GaugeVisible || action.Phase == SummitTopOut.Stage.Jumping;
            if (owns)
            {
                if (!engaged) run.Motor.Suspend();
                engaged = true;
                run.MovingRoot.localPosition = Vector3.down*run.Motor.Height+action.Offset;
            }
            gauge.position = run.Holds[selected].transform.position+run.transform.up*.19f-run.transform.forward*.03f;
            gauge.rotation = run.Holds[selected].transform.rotation;
            gauge.gameObject.SetActive(action.GaugeVisible);
            gaugeMaterial.SetFloat("_Charge",action.ChargeSeconds);
            if ((engaged && !owns) || (!owns && (!Fresh(left,now) || !Fresh(right,now) ||
                 run.Distance(selected,left.contact)>settings.maximumGripSlack ||
                 run.Distance(selected,right.contact)>settings.maximumGripSlack)) || action.Completed)
            {
                bool wasEngaged = engaged;
                Suspend();
                return wasEngaged;
            }
            return owns;
        }

        float AvailableJump(float headHeight) => Mathf.Max(0,
            CrossHoldPlacement.Ceiling((FloatingDemoCourse)run.Layout)-run.Motor.Height-headHeight-SummitTopOut.JumpOvershoot);

        static bool Fresh(ClimbHandFrame frame, double now) =>
            frame.tracked && now >= frame.sourceTime && now-frame.sourceTime <= .12;

        public void Suspend()
        {
            if (engaged)
            {
                run.Motor.ResumeFromLauncher(run.Motor.Height-action.Offset.y);
                run.MovingRoot.localPosition = Vector3.down*run.Motor.Height;
            }
            action = null;
            engaged = false;
            if (gauge != null) gauge.gameObject.SetActive(false);
        }
        void OnDestroy() { if (gaugeMaterial != null) Destroy(gaugeMaterial); }
    }
}
#endif
