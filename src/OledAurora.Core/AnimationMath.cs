using System;

namespace OledAurora.Core;

public static class AnimationMath
{
    // The reveal follows real playback time, independent of the random shader phase.
    public static double EntranceProgress(double seconds, double duration)
        => duration <= 0 ? 0 : Math.Clamp(seconds / Math.Min(duration / 3, 3), 0, 1);

    public static double ExitProgress(double seconds, double duration)
        => 1 - EntranceProgress(duration - seconds, duration);

    public static double Envelope(double seconds, double duration, bool shaderEntrance = false)
    {
        if (duration <= 0 || seconds <= 0 || seconds >= duration) return 0;
        // The effects leave the viewport themselves. Soften just the last few
        // frames to avoid a hard cut on a slow display.
        double attack = shaderEntrance ? .08 : duration * .20;
        double release = SmoothStep((duration - seconds) / .08);
        return SmoothStep(seconds / attack) * release * release;
    }

    public static double SmoothStep(double value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    public static int CoverageHeight(int screenHeight, double percent)
        => Math.Max(1, (int)Math.Round(screenHeight * percent / 100, MidpointRounding.AwayFromZero));
}
