using System;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace TypeIdTests;

public class HardwareProfileTests
{
    [Test]
    public void TestHostUsesRequestedHardwareProfile()
    {
        var expected = Environment.GetEnvironmentVariable("TYPEID_TEST_PROFILE");
        if (expected is null)
            return;

        var actual = AdvSimd.Arm64.IsSupported ? "arm64"
            : Avx512F.IsSupported ? "avx512"
            : Avx2.IsSupported ? "avx2"
            : Avx.IsSupported ? "avx"
            : Sse41.IsSupported ? "sse41"
            : Ssse3.IsSupported ? "ssse3"
            : Sse2.IsSupported ? "sse2"
            : Vector128.IsHardwareAccelerated ? "vector128"
            : "scalar";

        TestContext.Progress.WriteLine(
            $"Hardware profile: {actual}, Vector256: {Vector256.IsHardwareAccelerated}, " +
            $"AVX-512 BW: {Avx512BW.IsSupported}, VBMI VL: {Avx512Vbmi.VL.IsSupported}");

        // Native depends on the runner. Capped profiles must reach their intended paths.
        if (expected == "native")
        {
            if (AdvSimd.Arm64.IsSupported)
                return;

            if (!Avx512BW.IsSupported)
                TestContext.Progress.WriteLine("::warning::AVX-512 BW prefix validation was not exercised on this runner.");
            if (!Avx512Vbmi.VL.IsSupported)
                TestContext.Progress.WriteLine("::warning::AVX-512 VBMI Base32 lookups were not exercised on this runner.");
            return;
        }

        Assert.AreEqual(expected, actual);
        Assert.AreEqual(expected == "avx2", Vector256.IsHardwareAccelerated);
    }
}
