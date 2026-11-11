using System;
using UnityEngine;
using SuperVision.ExperimentalClimb;

static class SummitApproachRiseChecks
{
    sealed class Contacts : IClimbContacts
    {
        public int Count => 2;
        public float Height(int hold) => hold;
        public float Distance(int hold, Vector3 contact) => Math.Abs(hold - contact.x);
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        var settings = new ClimbPrototypeSettings();
        var motor = new VerticalClimbMotor(settings, new PrototypeGripProvider(settings), new Contacts(), 1, .2f)
        {
            KeepContactsAtGoal = true
        };
        motor.SetSummitApproachRise(.33f);
        double time = 0;
        float wrist = 0;
        PullSamples(motor, 0, 35, ref time, ref wrist);
        Check(Math.Abs(motor.Height - .2f) < .0001f && !motor.Completed, "Ordinary hold stops at the original goal");
        time += .02;
        motor.Step(default, default, time);
        PullSamples(motor, 1, 45, ref time, ref wrist);
        Check(motor.Completed && Math.Abs(motor.Height - .53f) < .0001f, "Final hold can rise to the extra ceiling without snapping back");
        motor.ResumeFromSummit(.46f);
        PullSamples(motor, 1, 25, ref time, ref wrist);
        Check(Math.Abs(motor.Height - .53f) < .0001f, "Release from summit can resume within the extra ceiling");
        motor.ResetToCheckpoint();
        Check(motor.Height == 0 && !motor.Completed, "Checkpoint clears progress");
        motor.SetSummitApproachRise(0);
        PullSamples(motor, 1, 45, ref time, ref wrist);
        Check(motor.Completed && Math.Abs(motor.Height - .2f) < .0001f, "Default course finishes at the original goal");
        Console.WriteLine("SUMMIT_APPROACH_RISE_PASS 5 checks");
    }

    static void PullSamples(VerticalClimbMotor motor, int hold, int samples, ref double time, ref float wrist)
    {
        for (int i = 0; i < samples; i++)
        {
            time += .02;
            wrist -= .01f;
            motor.Step(new ClimbHandFrame
            {
                tracked = true, sourceTime = time, wrist = Vector3.up * wrist,
                contact = Vector3.right * hold
            }, default, time);
        }
    }
}
