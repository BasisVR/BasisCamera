using UnityEngine;

namespace Basis.Cinematics
{
    /// <summary>
    /// The way from one filmed person to the next: what is left of it is added to where the new one is, so the camera sees one subject that
    /// goes over in one eased move, however far apart they are and wherever they walk meanwhile.
    /// </summary>
    public sealed class BasisCameraSubjectPan
    {
        // A calm operator takes longer for a longer way, but not as much longer.
        private const float LeastSeconds = 0.8f, SecondsPerDegree = 0.025f, SecondsPerMetre = 0.5f, Longest = 4f;

        private const float ThereMetres = 0.01f, ThereDegrees = 0.5f;

        private Vector3 anchor, anchorVelocity, look, lookVelocity, ground, groundVelocity;
        private float turn, turnVelocity, size, sizeVelocity, seconds;
        private int shown;
        private bool has;
        private BasisCameraSubject last;

        public void Reset() => has = false;

        /// <summary>Seconds one move takes, for the angle it turns the camera by and the metres it carries it.</summary>
        public static float SecondsFor(float degrees, float metres) => Mathf.Min(Longest, LeastSeconds + Mathf.Max(degrees * SecondsPerDegree, metres * SecondsPerMetre));

        /// <summary>One frame. True when somebody else is filmed from now on.</summary>
        /// <param name="who">Tells the filmed ones apart.</param>
        /// <param name="stack">Tells whether the camera goes along or only turns, and whether it goes round to face the next one.</param>
        public bool Step(ref BasisCameraSubject subject, int who, Vector3 eye, BasisCameraModifierStack stack, float deltaTime)
        {
            bool changed = has && who != shown;
            if (!has)
            {
                anchor = anchorVelocity = look = lookVelocity = ground = groundVelocity = Vector3.zero;
                turn = turnVelocity = size = sizeVelocity = 0f;
            }
            else if (changed)
            {
                anchor = last.AnchorPos - subject.AnchorPos;
                look = last.LookPoint - subject.LookPoint;
                ground = last.GroundPos - subject.GroundPos;
                turn = BasisCameraDamping.NormalizeAngle(BasisCameraModifierSolver.YawDegrees(last.Yaw) - BasisCameraModifierSolver.YawDegrees(subject.Yaw));
                size = last.Scale - subject.Scale;
                float scale = subject.Scale > 1e-4f ? subject.Scale : 1f;
                float metres = 0f;
                if (stack.positionModifier == BasisCameraPositionModifier.FollowSubject)
                {
                    metres = anchor.magnitude / scale;
                    if (stack.PositionTurnsWithSubject)
                    {
                        metres += Mathf.Abs(turn) * Mathf.Deg2Rad * stack.follow.positionOffset.magnitude;
                    }
                }
                seconds = SecondsFor(Vector3.Angle(last.LookPoint - eye, subject.LookPoint - eye), metres);
            }
            has = true;
            shown = who;

            Vector3 before = anchor;
            Vector3 time = new Vector3(seconds, seconds, seconds);
            anchor = BasisCameraGlide.Ease(anchor, ref anchorVelocity, Vector3.zero, time, 1f, deltaTime);
            look = BasisCameraGlide.Ease(look, ref lookVelocity, Vector3.zero, time, 1f, deltaTime);
            ground = BasisCameraGlide.Ease(ground, ref groundVelocity, Vector3.zero, time, 1f, deltaTime);
            turn = BasisCameraGlide.Ease(turn, ref turnVelocity, 0f, BasisCameraGlide.Rate(seconds), 1f, deltaTime);
            size = BasisCameraGlide.Ease(size, ref sizeVelocity, 0f, BasisCameraGlide.Rate(seconds), 1f, deltaTime);

            subject.AnchorPos += anchor;
            subject.LookPoint += look;
            subject.GroundPos += ground;
            subject.Yaw = BasisCameraDamping.Yaw(turn) * subject.Yaw;
            subject.Scale += size;
            subject.Panned = anchor - before;
            subject.Panning = (anchor.magnitude + look.magnitude) > ThereMetres * subject.Scale || Mathf.Abs(turn) > ThereDegrees;
            last = subject;
            return changed;
        }
    }
}
