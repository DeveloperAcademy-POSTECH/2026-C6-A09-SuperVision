using System;
using System.Linq;
using SuperVision.Climbing;
using SuperVision.ExperimentalClimb;
using UnityEngine;

public static class ChalkFeedbackChecks
{
    public static void Verify(ExperimentalClimbRun run)
    {
        var hold = run.Holds[0];
        var feedback = hold.GetComponent<HoldFeedbackController>();
        var frame = hold.transform.parent;
        var framePosition = frame.position;
        var rotation = hold.transform.localRotation;
        var visual = hold.transform.Find("Visual");
        var visualScale = visual.localScale;
        var shader = Resources.Load<Shader>("HoldChalkSurface");
        Check(shader != null, "Chalk shader is a Player resource");
        feedback.SetState(HoldFeedbackState.Holding);
        Renderer surface = null;
        foreach (var r in visual.GetComponentsInChildren<Renderer>())
            if (r.enabled && !(r is ParticleSystemRenderer)) { surface = r; break; }
        Check(surface != null && surface.sharedMaterial.shader == shader, "Grab uses chalk shader");
        var block = new MaterialPropertyBlock();
        surface.GetPropertyBlock(block);
        Check(block.GetFloat("_ChalkStrength") > 0 && block.GetTexture("_ChalkMask") != null, "Grab paints residue");
        var localPoint = surface.transform.InverseTransformPoint(block.GetVector("_ChalkCenterWS"));
        var dust = hold.GetComponentInChildren<ParticleSystem>();
        Check(dust.main.simulationSpace == ParticleSystemSimulationSpace.Custom && dust.main.customSimulationSpace == frame, "Dust shares scenery frame, not compressed visual");
        var particles = new ParticleSystem.Particle[160];
        int count = dust.GetParticles(particles);
        Check(count > 0, "Grab emits dust");
        var dustPoint = particles[0].position;
        var worldDust = frame.TransformPoint(dustPoint);
        frame.position += new Vector3(.15f, -.8f, .1f);
        hold.transform.localRotation *= Quaternion.Euler(12, 24, 7);
        visual.localScale *= .92f;
        feedback.SendMessage("LateUpdate");
        surface.GetPropertyBlock(block);
        Check(Vector3.Distance(surface.transform.TransformPoint(localPoint), block.GetVector("_ChalkCenterWS")) < .0001f, "Residue follows translated/rotated/compressed mesh");
        Check(Vector3.Distance(frame.TransformPoint(dustPoint) - worldDust, frame.position - framePosition) < .0001f, "Airborne dust follows course translation");
        float initialY = particles.Take(count).Average(p => p.position.y);
        dust.Simulate(.4f, false, false, true);
        count = dust.GetParticles(particles);
        Check(count > 0 && particles.Take(count).Average(p => p.position.y) < initialY, "Dust falls relative to wall");
        feedback.ResetFeedback();
        surface.GetPropertyBlock(block);
        Check(block.GetFloat("_ChalkStrength") == 0 && dust.particleCount == 0, "Restart clears residue and particles");
        feedback.SetState(HoldFeedbackState.Holding);
        feedback.enabled = false;
        surface.GetPropertyBlock(block);
        Check(block.GetFloat("_ChalkStrength") == 0 && dust.particleCount == 0, "Disable clears effects");
        feedback.enabled = true;
        feedback.SetState(HoldFeedbackState.Holding);
        surface.GetPropertyBlock(block);
        Check(block.GetFloat("_ChalkStrength") > 0 && surface.sharedMaterial.shader == shader, "Re-enable can paint again");
        feedback.ResetFeedback();
        frame.position = framePosition;
        hold.transform.localRotation = rotation;
        visual.localScale = visualScale;
        Debug.Log("CHALK_FEEDBACK_CHECKS_PASSED: resource, mesh movement, dust frame/fall, reset, disable/re-enable");
    }
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Chalk feedback: " + message);
    }
}
