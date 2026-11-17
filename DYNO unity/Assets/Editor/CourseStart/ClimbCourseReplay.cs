using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;

// Test input only: drives the public input adapter, never writes height or success.
public sealed class ClimbCourseReplay
{
    readonly ExperimentalClimbRun run;
    readonly Vector3[] hands = { new Vector3(-.35f, -.5f, .2f), new Vector3(.35f, -.5f, .2f) };
    int state;
    float wait;
    int reacquireAttempts;
    bool counted;
    public int Target { get; private set; } = 1;
    public int Acquired { get; private set; }
    public Vector3 HandPosition(int hand) => hands[hand];
    readonly Func<int, Vector3> summitContact;
    readonly Action<ClimbHandFrame, ClimbHandFrame> submit;
    public ClimbCourseReplay(ExperimentalClimbRun run, Func<int, Vector3> summitContact = null, int firstHold = 1,
        Action<ClimbHandFrame, ClimbHandFrame> submit = null)
    {
        this.run = run;
        this.summitContact = summitContact;
        this.submit = submit ?? run.SetSimulatedHands;
        Target = firstHold;
    }

    public void Tick(float deltaTime, double now)
    {
        while(Target<run.Count && !run.IsHoldAvailable(Target)) Target++;
        float dt = Mathf.Min(deltaTime, .04f);
        bool main=run.Layout is FloatingDemoCourse route && route.MainCourse;
        float approachSpeed=main ? 1.35f : .65f;
        var summit=run.AvailableSummit;
        if(summit!=null && (run.Summit!=null || run.Motor.Completed)) {
            if(!run.IsPaused) for(int h=0;h<2;h++) {
                if(summit.Phase==SummitTopOut.Stage.Automatic || summit.Completed)continue;
                if(summit.Grips.Held(0)>=0 && summit.Grips.Held(1)>=0)
                    hands[h]+=Vector3.down*.22f*dt;
                else hands[h]=Vector3.MoveTowards(hands[h],summitContact != null ? summitContact(h) : summit.Point(h==0?.2f:.8f),.6f*dt);
            }
            submit(Frame(0,now),Frame(1,now));return;
        }
        // Reuse the same hand three times, then switch; alternation must not be enforced.
        int hand = (Target / 3) % 2;
        if(run.Layout is FloatingDemoCourse demo && demo.HandFor(Target)>=0) hand=demo.HandFor(Target);
        int other = 1 - hand;
        hands[other] = new Vector3(other == 0 ? -.35f : .35f, -.5f, .2f);
        if (!run.IsPaused && Target < run.Count)
        {
            if (state == 0)
            {
                var to = ContactPoint(Target);
                to.z = .12f; // Move clear of the old surface before approaching the next depth.
                hands[hand] = Vector3.MoveTowards(hands[hand], to, approachSpeed * dt);
                if (Vector3.Distance(hands[hand], to) < .001f) state = 4;
            }
            else if (state == 4)
            {
                var to = ContactPoint(Target);
                hands[hand] = Vector3.MoveTowards(hands[hand], to, approachSpeed * dt);
                if (Vector3.Distance(hands[hand], to) < .001f) { state = 1; wait = 0; }
            }
            else if (state == 1)
            {
                wait += dt;
                if (run.Motor.Grips.Held(hand) == Target && wait >= .15f) { if (!counted) { Acquired++; counted = true; } state = 2; }
                if (wait > 1 && reacquireAttempts++ < 3) { state = 0; wait = 0; }
                if (wait > 3) throw new Exception($"Replay did not acquire hold {Target}: held={run.Motor.Grips.Held(hand)}, release={run.Motor.Grips.LastRelease(hand)}, distance={run.Distance(Target,hands[hand]):F4}, height={run.Motor.Height:F4}");
            }
            else if (state == 2)
            {
                if (run.Motor.Grips.Held(hand) != Target && !run.Motor.Completed) { state = 0; return; }
                float goal = Target == run.Count - 1 ? run.Motor.GoalHeight :
                    Mathf.Min(run.Motor.GoalHeight - .10f, run.Layout[Target].position.y - run.Layout[0].position.y + .12f);
                if (Target != run.Count - 1 && run.Motor.Height >= goal) { state = 3; wait = 0; }
                else hands[hand] += Vector3.down * (main ? .7f : .35f) * dt;
            }
            else
            {
                var retreat = new Vector3(hands[hand].x, hands[hand].y, .12f);
                hands[hand] = Vector3.MoveTowards(hands[hand], retreat, approachSpeed * dt);
                if (Vector3.Distance(hands[hand], retreat) < .001f && run.Motor.Grips.Held(hand) < 0) { Target++; state = 0; counted = false; reacquireAttempts = 0; }
            }
        }
        submit(Frame(0, now), Frame(1, now));
    }

    ClimbHandFrame Frame(int hand, double now) => new ClimbHandFrame
    {
        wrist = hands[hand] - Vector3.up * .08f, contact = hands[hand],
        measurementPalm = hands[hand], measurementPalmKnown = true,
        tracked = true, gripKnown = true, squeezed = true, sourceTime = now
    };

    Vector3 ContactPoint(int id)
    {
        bool found = false; Bounds bounds = default;
        var visual = run.Holds[id].transform.Find("Visual") ?? run.Holds[id].transform;
        foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || renderer is ParticleSystemRenderer) continue;
            if (!found) { bounds = renderer.bounds; found = true; } else bounds.Encapsulate(renderer.bounds);
        }
        return run.transform.InverseTransformPoint(found ? bounds.center : run.Holds[id].transform.position);
    }
}
