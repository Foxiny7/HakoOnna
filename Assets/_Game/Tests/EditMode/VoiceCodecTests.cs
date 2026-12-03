using System;
using HakoOnna.Multiplayer;
using NUnit.Framework;

namespace HakoOnna.Tests
{
    // The voice on the wire (VoiceCodec): a frame comes back close to what went in, and every frame stands alone.
    public sealed class VoiceCodecTests
    {
        private static float[] Tone(double hz, double amplitude, double phase = 0)
        {
            var samples = new float[VoiceCodec.FrameSamples];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)(Math.Sin((i / (double)VoiceCodec.SampleRate * hz + phase) * Math.PI * 2) * amplitude);
            return samples;
        }

        private static double Error(float[] a, float[] b, int from)
        {
            double sum = 0, power = 0;
            for (int i = from; i < a.Length; i++)
            {
                sum += (a[i] - b[i]) * (double)(a[i] - b[i]);
                power += a[i] * (double)a[i];
            }
            return Math.Sqrt(sum / Math.Max(1e-12, power));
        }

        [Test]
        public void AFrameComesBackCloseToWhatWentIn()
        {
            foreach (double hz in new[] { 220.0, 440.0, 1000.0, 3000.0 })
            {
                var original = Tone(hz, .4, .1);
                var bytes = VoiceCodec.Encode(original);
                Assert.AreEqual(VoiceCodec.FrameBytes, bytes.Length);
                var back = new float[VoiceCodec.FrameSamples];
                Assert.IsTrue(VoiceCodec.Decode(bytes, back));
                // The first few samples are the step settling in.
                Assert.Less(Error(original, back, 32), .15, hz + " Hz");
            }
        }

        [Test]
        public void SilenceStaysQuietAndLevelsTellLoudFromQuiet()
        {
            var silence = new float[VoiceCodec.FrameSamples];
            var back = new float[VoiceCodec.FrameSamples];
            Assert.IsTrue(VoiceCodec.Decode(VoiceCodec.Encode(silence), back));
            Assert.Less(VoiceCodec.Level(back, 0, back.Length), .001f);
            Assert.Greater(VoiceCodec.Level(Tone(300, .3), 0, VoiceCodec.FrameSamples), .2f);
        }

        [Test]
        public void AnythingButAFrameIsRefused()
        {
            var samples = new float[VoiceCodec.FrameSamples];
            Assert.IsFalse(VoiceCodec.Decode(null, samples));
            Assert.IsFalse(VoiceCodec.Decode(new byte[VoiceCodec.FrameBytes - 1], samples));
            var bad = new byte[VoiceCodec.FrameBytes];
            bad[2] = 200;   // no such step
            Assert.IsFalse(VoiceCodec.Decode(bad, samples));
        }
    }
}
