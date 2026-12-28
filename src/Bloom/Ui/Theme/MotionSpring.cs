using System;
using System.Numerics;

namespace Bloom.Ui;

/// Displacement from the destination and velocity per second, for a point or a whole layout rectangle.
/// Changing the destination changes only the displacement. Critical damping brings a resting part in without overshoot.
internal readonly record struct MotionSpring
{
    private readonly float pull;
    public Vector4 Offset { get; }
    public Vector4 Velocity { get; }
    public double Seconds => 9.9 / pull;

    public bool Moving => Offset != default || Velocity != default;

    public MotionSpring(Vector4 offset, Vector4 velocity, float pull = Motion.Place)
    {
        this.pull = pull;
        Offset = offset;
        // A much nearer destination can be passed even with critical damping. Keep the incoming speed up to
        // the fastest that still stops on this side, separately for each edge.
        var limit = pull * Vector4.Abs(offset);
        Velocity = Vector4.Clamp(velocity, -limit, limit);
    }

    /// The exact position and speed after `seconds`, independent of the number of frames in between.
    public MotionSpring After(double seconds)
    {
        if (!Moving || seconds >= Seconds) return default;
        float left = (float)Math.Exp(-pull * seconds), time = (float)seconds;
        var push = Velocity + pull * Offset;
        return new((Offset + time * push) * left, (Velocity - pull * time * push) * left, pull);
    }
}
