namespace Felix.Core.Movement
{
    public static class MovementMath
    {
        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static float Sanitize(float value, float fallback = 0f)
        {
            return IsFinite(value) ? value : fallback;
        }

        public static MovementVector2 Normalize(MovementVector2 value)
        {
            float x = Sanitize(value.X);
            float y = Sanitize(value.Y);
            float lengthSquared = x * x + y * y;
            if (lengthSquared <= 0.000001f)
            {
                return default;
            }

            if (lengthSquared <= 1f)
            {
                return new MovementVector2(x, y);
            }

            float inverseLength = 1f / (float)System.Math.Sqrt(lengthSquared);
            return new MovementVector2(x * inverseLength, y * inverseLength);
        }

        public static MovementVector3 NormalizeHorizontal(MovementVector3 value, MovementVector3 fallback)
        {
            float x = Sanitize(value.X);
            float z = Sanitize(value.Z);
            float lengthSquared = x * x + z * z;
            if (lengthSquared <= 0.000001f)
            {
                return NormalizeHorizontal(fallback, MovementVector3.Forward);
            }

            float inverseLength = 1f / (float)System.Math.Sqrt(lengthSquared);
            return new MovementVector3(x * inverseLength, 0f, z * inverseLength);
        }

        public static MovementVector3 HorizontalDirection(MovementVector2 input, MovementVector3 cameraForward,
            MovementVector3 cameraRight)
        {
            MovementVector2 move = Normalize(input);
            MovementVector3 forward = NormalizeHorizontal(cameraForward, MovementVector3.Forward);
            MovementVector3 right = NormalizeHorizontal(cameraRight, new MovementVector3(1f, 0f, 0f));
            return NormalizeHorizontal(forward * move.Y + right * move.X, MovementVector3.Forward);
        }
    }

    public readonly struct MovementVector2
    {
        public MovementVector2(float x, float y)
        {
            X = MovementMath.Sanitize(x);
            Y = MovementMath.Sanitize(y);
        }

        public float X { get; }
        public float Y { get; }
        public float Magnitude => (float)System.Math.Sqrt(X * X + Y * Y);
        public static MovementVector2 Zero => default;
    }

    public readonly struct MovementVector3
    {
        public MovementVector3(float x, float y, float z)
        {
            X = MovementMath.Sanitize(x);
            Y = MovementMath.Sanitize(y);
            Z = MovementMath.Sanitize(z);
        }

        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float HorizontalMagnitude => (float)System.Math.Sqrt(X * X + Z * Z);
        public static MovementVector3 Zero => default;
        public static MovementVector3 Forward => new(0f, 0f, 1f);
        public static MovementVector3 Right => new(1f, 0f, 0f);

        public static MovementVector3 operator +(MovementVector3 left, MovementVector3 right)
        {
            return new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);
        }

        public static MovementVector3 operator -(MovementVector3 left, MovementVector3 right)
        {
            return new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
        }

        public static MovementVector3 operator *(MovementVector3 value, float scale)
        {
            return new(value.X * scale, value.Y * scale, value.Z * scale);
        }
    }
}
