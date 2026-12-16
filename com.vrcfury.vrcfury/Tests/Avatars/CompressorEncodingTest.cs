using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VF.Inspector;
using VF.Service.Compressor;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using DriverParameter = VRC.SDKBase.VRC_AvatarParameterDriver.Parameter;

namespace VF.Tests {
    internal class CompressorEncodingTest : ParameterPlatformBuildTestBase {
        [TestCase(8, false)]
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
        [TestCase(8, true)]
        [TestCase(7, true)]
        [TestCase(3, false)]
        [TestCase(2, true)]
#endif
        public void FloatLatchPreservesNearestEvenRoundingAtEveryBoundary(byte bits, bool flipped) {
            using var build = new Build("Compressor");
            var encoding = new CompressorEncoding(build.fx);
            var state = build.fx.NewLayer("Compressor").NewState("Send");
            var slider = ExpressionParam.Create("Slider").Float();
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
            slider.bitWidth = bits;
            slider.flippedRepresentation = flipped;
#endif
            encoding.EncodeForSend(slider, slider, state, "Latch");
            CompressorEncoding.SendLatched(slider, state, "Latch", "Slot");

            var operations = state.behaviours.GetBehaviours<VRCAvatarParameterDriver>()
                .SelectMany(driver => driver.parameters).ToArray();
            Assert.That(operations, Has.Length.EqualTo(2));
            var (min, intervals) = slider.GetFloatNetworkFormat();
            var center = min < 0 ? intervals / 2 : 0;
            for (var i = 0; i < intervals; i++) {
                var boundary = min + (1 - min) * (i + 0.5f) / intervals;
                Check(VRCFuryEditorUtils.NextFloatDown(boundary));
                Check(boundary);
                Check(VRCFuryEditorUtils.NextFloatUp(boundary));
            }

            void Check(float input) {
                // Mathf.Lerp can fuse the multiply and add. Only a separate multiply
                // rounds the product to float first, which can create an exact tie.
                var scaled = (double)Mathf.InverseLerp(min, 1, input) * intervals;
                var separate = Math.Round((double)(float)scaled - center) + center;
                var fused = Math.Round(scaled - center) + center;
                var latched = Copy(operations[0], input);
                Assert.That(
                    Copy(operations[1], latched),
                    Is.EqualTo(separate).Or.EqualTo(fused),
                    $"Input {input:R}"
                );
            }

            int Copy(DriverParameter op, float input) {
                var t = Mathf.InverseLerp(op.sourceMin, op.sourceMax, input);
                return (int)Mathf.Lerp(op.destMin, op.destMax, t);
            }
        }
    }
}
