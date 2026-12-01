using System.Collections.Generic;
using UnityEngine;

namespace HakoOnna.Multiplayer
{
    // A walk in the gate intro (GateIntro): along a line of points from a given time at a given pace (m/s), easing into
    // the pace and out of it, the corners rounded. Worked out from the time alone, so the intro can start late or jump.
    internal sealed class IntroWalk
    {
        // Seconds to reach the pace and to stop; how much of a corner is cut.
        private const float Ease = .35f, Round = .45f;

        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<float> along = new List<float>();

        internal readonly float From, Pace;

        internal IntroWalk(float from, float pace, params Vector3[] corners)
        {
            From = from;
            Pace = Mathf.Max(.05f, pace);
            points.Add(corners[0]);
            for (int i = 1; i < corners.Length - 1; i++)
            {
                Vector3 a = corners[i - 1], c = corners[i], b = corners[i + 1];
                float cut = Mathf.Min(Round, Vector3.Distance(a, c) * .45f, Vector3.Distance(c, b) * .45f);
                if (cut < .01f)
                {
                    points.Add(c);
                    continue;
                }
                Vector3 enter = c + (a - c).normalized * cut, leave = c + (b - c).normalized * cut;
                for (int k = 0; k <= 4; k++)
                {
                    float u = k / 4f;
                    points.Add(Vector3.Lerp(Vector3.Lerp(enter, c, u), Vector3.Lerp(c, leave, u), u));
                }
            }
            points.Add(corners[corners.Length - 1]);
            along.Add(0f);
            for (int i = 1; i < points.Count; i++)
                along.Add(along[i - 1] + Vector3.Distance(points[i - 1], points[i]));
        }

        internal float Length => along[along.Count - 1];
        internal float Until => From + Length / Pace + Ease;
        internal Vector3 Start => points[0];
        internal Vector3 End => points[points.Count - 1];

        // Which way the walk sets off.
        internal Vector3 Leaving => Heading(0);

        // Where the walker is at time t, which way they are going, and whether they are still on their way.
        internal Vector3 At(float t, out Vector3 heading, out bool moving)
        {
            float total = Until - From, time = Mathf.Clamp(t - From, 0f, total), length = Length, gone;
            if (length < Pace * Ease * 2f) gone = length * Mathf.SmoothStep(0f, 1f, total > 0f ? time / total : 1f);
            else if (time < Ease) gone = .5f * Pace * time * time / Ease;
            else if (time <= total - Ease) gone = .5f * Pace * Ease + Pace * (time - Ease);
            else
            {
                float left = total - time;
                gone = length - .5f * Pace * left * left / Ease;
            }
            moving = t > From && t < Until && length > .001f;
            int segment = 0;
            while (segment < along.Count - 2 && along[segment + 1] < gone) segment++;
            heading = Heading(segment);
            float span = along[segment + 1] - along[segment];
            return span > 1e-5f
                ? Vector3.Lerp(points[segment], points[segment + 1], (gone - along[segment]) / span)
                : points[segment + 1];
        }

        private Vector3 Heading(int segment)
        {
            if (points.Count < 2) return Vector3.zero;
            segment = Mathf.Clamp(segment, 0, points.Count - 2);
            var step = points[segment + 1] - points[segment];
            step.y = 0f;
            return step.sqrMagnitude > 1e-8f ? step.normalized : Vector3.zero;
        }
    }
}
