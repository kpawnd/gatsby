using UnityEngine;

namespace Gatsby
{
    internal static class CupheadAxes
    {
        internal static void ForCamera(Quaternion rotation, int h, int v, bool duck, bool groundedJump, out int rawH, out int rawV)
        {
            rawH = rawV = 0;
            int best = int.MaxValue;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    Vector3 input = rotation * new Vector3(x, y, 0f);
                    float length = input.magnitude;
                    int cost;
                    if (length < 0.375f) cost = (h == 0 ? 0 : 4) + (v == 0 ? 0 : 1);
                    else
                    {
                        // PlayerInput normalizes the stick and uses a stricter threshold for ducking.
                        int horizontal = Direction(input.x / length, 0.38268f, -0.38268f);
                        int vertical = Direction(input.y / length, 0.5f, duck ? -0.705f : -0.5f);
                        cost = (horizontal == h ? 0 : 4) + (vertical == v ? 0 : 1);
                        if (groundedJump && vertical < 0) cost += 8;
                    }
                    if (cost >= best) continue;
                    best = cost;
                    rawH = x;
                    rawV = y;
                    if (cost == 0) return;
                }
        }

        private static int Direction(float axis, float positive, float negative) =>
            axis > positive ? 1 : axis < negative ? -1 : 0;
    }
}
