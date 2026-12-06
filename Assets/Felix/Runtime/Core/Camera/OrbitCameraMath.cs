using System;
using Felix.Core.Movement;

namespace Felix.Core.Camera
{
    public static class OrbitCameraMath
    {
        public static float WrapYaw(float degrees)
        {
            float wrapped = MovementMath.Sanitize(degrees) % 360f;
            return wrapped < 0f ? wrapped + 360f : wrapped;
        }

        public static float ClampPitch(float degrees, float minimum, float maximum)
        {
            return Math.Clamp(MovementMath.Sanitize(degrees), minimum, maximum);
        }

        public static float Zoom(float distance, float wheelSteps, float step, float minimum, float maximum)
        {
            return Math.Clamp(distance - MovementMath.Sanitize(wheelSteps) * step, minimum, maximum);
        }

        public static MovementCameraFrame HorizontalFrame(float yaw)
        {
            double radians = WrapYaw(yaw) * (Math.PI / 180d);
            float sine = (float)Math.Sin(radians);
            float cosine = (float)Math.Cos(radians);
            return new MovementCameraFrame(new MovementVector3(sine, 0f, cosine),
                new MovementVector3(cosine, 0f, -sine));
        }

        public static float BlendFactor(float elapsed, float timeConstant)
        {
            return elapsed <= 0f ? 0f : 1f - (float)Math.Exp(-elapsed / timeConstant);
        }

        public static float ClearDistance(float contactDistance, float padding)
        {
            return Math.Max(0f, contactDistance - padding);
        }

        public static float ResolveDistance(float previous, float limit, float elapsed, float recoveryTime)
        {
            if (limit <= previous || limit - previous < 0.001f)
            {
                return limit;
            }

            return previous + (limit - previous) * BlendFactor(elapsed, recoveryTime);
        }
    }
}
