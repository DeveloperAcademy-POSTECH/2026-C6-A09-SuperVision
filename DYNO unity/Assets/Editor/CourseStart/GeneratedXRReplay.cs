#if UNITY_EDITOR
using System;
using System.Linq;
using SuperVision.ExperimentalClimb;
using UnityEngine;

// Sensor trajectory only: never writes motor height, challenge completion, or grip state.
public sealed class GeneratedXRReplay
{
    readonly ExperimentalClimbRun run;
    readonly PersonalizedCourse plan;
    readonly CourseStep[] route;
    readonly Action<ClimbHandFrame, ClimbHandFrame> submit;
    readonly Vector3[] hands = { new Vector3(-.3f, -.5f, .08f), new Vector3(.3f, -.5f, .08f) };
    int index, phase, retries;
    float wait;
    public int Steps => index;
    public int RouteLength => route.Length;

    public GeneratedXRReplay(ExperimentalClimbRun run, Action<ClimbHandFrame, ClimbHandFrame> submit)
    {
        this.run = run; this.submit = submit;
        plan = run.Layout as PersonalizedCourse ?? throw new ArgumentException("Generated course required");
        if (!plan.Generated) throw new ArgumentException("Current generated planner required");
        route = plan.PrimaryRoute.ToArray();
    }

    public void Tick(float elapsed, double now)
    {
        float dt = Mathf.Min(elapsed, .04f);
        if (index >= route.Length)
        {
            var summit = run.AvailableSummit;
            if (summit != null && summit.Phase != SummitTopOut.Stage.Automatic && !summit.Completed)
            {
                if (summit.Grips.Held(0) >= 0 && summit.Grips.Held(1) >= 0)
                    for (int h = 0; h < 2; h++) hands[h] += Vector3.down * .3f * dt;
                else
                    for (int h = 0; h < 2; h++) hands[h] = Vector3.MoveTowards(hands[h], summit.Point(h == 0 ? .2f : .8f), .8f * dt);
            }
            Publish(now); return;
        }
        var step = route[index]; int hand = step.Hand;
        if (hand < 0 || hand > 1) throw new Exception("Generated route lacks a hand assignment");
        int other = 1 - hand;
        hands[other] = Vector3.MoveTowards(hands[other], new Vector3(other == 0 ? -.3f : .3f, -.5f, -.3f), 1f * dt);
        var contact = plan.positions[step.Hold] - Vector3.up * run.Motor.Height;
        if (phase == 0)
        {
            contact.z -= .35f;
            hands[hand] = Vector3.MoveTowards(hands[hand], contact, 1f * dt);
            if (Vector3.Distance(hands[hand], contact) < .001f) phase = 1;
        }
        else if (phase == 1)
        {
            hands[hand] = Vector3.MoveTowards(hands[hand], contact, 1f * dt);
            if (run.Motor.Grips.Held(hand) == step.Hold) { phase = 2; wait = 0; }
            else if (Vector3.Distance(hands[hand], contact) < .001f)
            {
                wait += dt;
                if (wait > 1 && retries++ < 3) { phase = 0; wait = 0; }
                if (wait > 4) throw new Exception($"XR route cannot acquire step={index} hold={step.Hold} hand={hand} held={run.Motor.Grips.Held(hand)} release={run.Motor.Grips.LastRelease(hand)} distance={run.Distance(step.Hold,hands[hand])}");
            }
        }
        else if (phase == 2)
        {
            if (run.Motor.Grips.Held(hand) != step.Hold) { phase = 0; wait = 0; }
            else
            {
                wait += dt;
                float remaining = Mathf.Max(0, step.DepartureHeight - run.Motor.Height);
                // Tiny remaining strokes can fall below the real motor's minimum pull
                // speed after world/local float rounding. At the final hold, keep a
                // normal physical stroke; the real motor clamps it to the goal itself.
                if (wait > .1f) hands[hand] += Vector3.down *
                    (index + 1 == route.Length ? .45f * dt : Mathf.Min(.45f * dt, remaining));
                bool reached = index + 1 == route.Length ? run.Motor.Completed : run.Motor.Height >= step.DepartureHeight - .0002f;
                // Same fitted-contact tolerance as GeneratedCoursePlayChecks, only when
                // the planner's conservative support cap prevents the last <2 cm.
                bool capped = plan.RuntimeSupportLimited && index + 1 < route.Length &&
                    run.Motor.Height >= run.RuntimePullLimitFor(step.Hold) - .00001f &&
                    step.DepartureHeight - run.Motor.Height < .02f && plan.Pairs.All(p => p.B != step.Hold || p.Completed);
                if (reached || capped) { phase = 3; wait = 0; }
                if (wait > 10) throw new Exception($"XR route stalled step={index} height={run.Motor.Height} target={step.DepartureHeight} limit={run.RuntimePullLimitFor(step.Hold)}");
            }
        }
        else
        {
            // Generated holds can be shallower than the legacy fixture. A fixed z=.08
            // may still be inside grip slack; retreat until the real contact releases.
            hands[hand] += Vector3.back * dt;
            wait += dt;
            if (wait > 2) throw new Exception($"XR route could not release step={index} held={run.Motor.Grips.Held(hand)} distance={run.Distance(step.Hold,hands[hand])}");
            if (run.Motor.Grips.Held(hand) < 0 && run.Distance(step.Hold, hands[hand]) > .065f)
            {
                index++; phase = 0; wait = 0; retries = 0;
            }
        }
        Publish(now);
    }

    void Publish(double now)
    {
        ClimbHandFrame Frame(int h) => new ClimbHandFrame {
            tracked = true, gripKnown = true, squeezed = true, sourceTime = now,
            contact = hands[h], wrist = hands[h] - Vector3.up * .04f,
            measurementPalm = hands[h], measurementPalmKnown = true
        };
        submit(Frame(0), Frame(1));
    }
}
#endif
