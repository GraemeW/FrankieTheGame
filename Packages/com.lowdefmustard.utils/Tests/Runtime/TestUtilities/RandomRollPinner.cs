using System;
using NUnit.Framework;
using Random = UnityEngine.Random;

namespace LowDefMustard.Utils.Tests
{
    public static class RandomRollPinner
    {
        // Seeds UnityEngine.Random so the next Random.value (only the NEXT value) lands below roll (below) or at / above it (!below)
        //  - e.g. for `if (Random.value < chance)`:  below a low roll always passes, at / above a high roll always fails
        // N.B. This necessarily reseeds the global Random: ensure to save Random.state in SetUp + restore it in TearDown

        // Const
        private const int _maxSeeds = 100000;

        public static void Pin(float roll, bool below)
        {
            if (float.IsNaN(roll)) { throw new ArgumentOutOfRangeException(nameof(roll), roll, "Roll is NaN"); }
            if (below && roll is <= 0f or > 1f) { throw new ArgumentOutOfRangeException(nameof(roll), roll, "Must be above 0 (no value is below 0) and at most 1"); }
            if (!below && roll is < 0f or >= 1f) { throw new ArgumentOutOfRangeException(nameof(roll), roll, "Must be at least 0 and below 1 (only exactly 1 reaches 1)"); }

            for (int seed = 0; seed < _maxSeeds; seed++)
            {
                Random.InitState(seed);
                float value = Random.value;
                if (below ? value >= roll : value < roll) { continue; }
                Random.InitState(seed);
                return;
            }
            Assert.Fail($"No seed under {_maxSeeds} gives a value {(below ? "below" : "at or above")} {roll}");
        }
    }
}
