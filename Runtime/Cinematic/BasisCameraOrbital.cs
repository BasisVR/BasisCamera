namespace Basis.Cinematics
{
    /// <summary>Angles around a subject.</summary>
    public static class BasisCameraOrbital
    {
        /// <summary>Shortest-path damping for the heading, so 350 to 10 degrees crosses zero.</summary>
        public static float DampHeading(float current, float target, float dampTime, float deltaTime)
        {
            float delta = BasisCameraDamping.NormalizeAngle(target - current);
            return current + BasisCameraDamping.Damp(delta, dampTime, deltaTime);
        }
    }
}
