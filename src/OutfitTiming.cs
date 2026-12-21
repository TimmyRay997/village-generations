#if VG_WARDROBE
using System;

namespace VillageGenerations
{
    // Cosmetic boundaries are measured in in-game minutes, independent of both
    // real-time frame rate and the number of minutes configured for a day.
    internal static class OutfitTiming
    {
        public static long Minute(long day, int minute, int perDay)
        {
            return day * Math.Max(1, perDay) + Math.Max(0, Math.Min(perDay - 1, minute));
        }

        public static int Stage(long beginning, long due, long now, int perDay, out long next)
        {
            next = long.MaxValue;
            if (perDay <= 0 || due <= beginning) return 0;
            long duration = (due - beginning) * perDay;
            long middle = beginning * perDay + (duration + 2) / 3;
            long late = beginning * perDay + (2 * duration + 2) / 3;
            if (now < middle) { next = middle; return 0; }
            if (now < late) { next = late; return 1; }
            // Only the simulation ends a pregnancy (including deferred births).
            return 2;
        }
    }
}
#endif
