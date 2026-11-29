using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ARPlacement.Editor
{
    public static class PlacementPreviewChecks
    {
        private static int checks;

        [MenuItem("Tools/AR/Check Placement Preview (No PlayMode)")]
        public static void Run()
        {
            checks = 0;
            var state = new PlacementPreviewState();
            var original = new Vector3(0, 0, .5f);
            var replacement = new Vector3(.5f, .2f, .5f);
            var rotation = Quaternion.Euler(0, 30, 0);
            Observe(state, original, rotation, 1);
            Check(!state.CanLock(1), "first hit needs confirmation");
            Observe(state, original, rotation, 1.09f);
            Check(!state.CanLock(1.09f), "less than 0.1 seconds does not confirm");
            Observe(state, original, rotation, 1.10f);
            Check(state.CanLock(1.10f), "0.1 seconds confirms a candidate");
            Check(Mathf.Abs(state.ValidUntil - 1.80f) < .0001f, "confirmation grants 0.7 seconds");
            state.Miss();
            Check(state.StableSeconds == 0 && !state.CandidateStable, "miss resets candidate stability");
            Check(state.CanLock(1.7f), "confirmed pose survives missing hits beyond maximum hit age");
            Check(state.TryGetPose(1.7f, .15f, out var point, out var facing) && point == original,
                "confirmed pose stays visible beyond preview hide delay");
            Check(Quaternion.Angle(facing, rotation) < .001f, "retained orientation stays unchanged");
            Observe(state, replacement, Quaternion.identity, 1.72f);
            Check(state.TryGetPose(1.73f, .15f, out point, out facing) && point == original,
                "an unstable different candidate cannot replace the confirmed preview");
            Check(Quaternion.Angle(facing, rotation) < .001f, "unstable candidate cannot rotate retained preview");
            Observe(state, replacement, Quaternion.identity, 1.82f);
            Check(state.CanLock(1.82f) && state.StablePosition == replacement, "new candidate replaces old pose only after stabilizing");
            Check(Mathf.Abs(state.ValidUntil - 2.52f) < .0001f, "new confirmation receives its own retention");
            Observe(state, replacement, Quaternion.identity, 1.92f);
            Check(Mathf.Abs(state.ValidUntil - 2.62f) < .0001f, "continued stability renews retention");
            state.Miss();
            Check(state.CanLock(2.619f) && !state.CanLock(2.621f), "lock availability expires at the deadline");
            Check(!state.TryGetPose(2.63f, .15f, out _, out _), "expired missed preview disappears");
            state.Clear();
            Check(!state.CanLock(2) && !state.HasCandidate, "lifecycle reset clears confirmation and candidate");
            Observe(state, original, rotation, 3);
            Observe(state, original, rotation, 3.2f);
            Check(!state.CanLock(3.2f), "long gaps cannot falsely accumulate initial stability");
            Observe(state, original, rotation, 3.3f, .1f);
            Check(state.CanLock(3.3f) && state.ValidUntil >= 4f - .0001f,
                "retention cannot be reduced below 0.7 seconds");
            Observe(state, original + Vector3.up * .09f, rotation, 3.4f);
            Check(!state.CandidateStable && state.CanLock(3.4f), "height jump resets candidate but retains confirmed pose");
            state.Clear();
            Observe(state, original, rotation, 4);
            state.Miss();
            Check(!state.CanLock(4.5f), "an unconfirmed candidate never receives retention");

            var samples = (Vector2[])typeof(HorizontalPlacementController).GetField("ScreenSamples", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Check(samples.Length == 25 && samples.Distinct().Count() == 25, "screen samples cover 25 distinct positions");
            Check(samples[0] == new Vector2(.5f, .5f), "centre remains a preferred sample");
            Check(samples.Any(p => p.x < .1f && p.y < .1f) && samples.Any(p => p.x > .9f && p.y > .9f),
                "samples include the screen edges");
            Debug.Log($"[PlacementPreviewChecks] PASS: {checks} checks (confirmation, retention, switching, expiry and reset).");
        }

        private static void Observe(PlacementPreviewState state, Vector3 point, Quaternion rotation, float now, float retention = .7f) =>
            state.ObserveHit(point, rotation, now, .1f, .15f, .08f, 18, retention);

        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Placement preview check failed: " + message);
        }

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }
    }
}
