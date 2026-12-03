using System;

namespace HakoOnna.Multiplayer
{
    // The voice on the wire (VoiceChat): 16 kHz mono in frames of 40 ms, each packed with IMA ADPCM to four bits a
    // sample, about 8 KB a second per talker. Every frame stands on its own (it starts with the predictor and the step),
    // so a lost packet costs only its own 40 ms.
    internal static class VoiceCodec
    {
        internal const int SampleRate = 16000;
        internal const int FrameSamples = 640;                         // 40 ms
        internal const float FrameSeconds = FrameSamples / (float)SampleRate;
        internal const int HeaderBytes = 3;
        internal const int FrameBytes = HeaderBytes + FrameSamples / 2;

        private static readonly int[] IndexTable = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };
        private static readonly int[] StepTable =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97,
            107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
            876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428,
            4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350,
            22385, 24623, 27086, 29794, 32767,
        };

        // One frame of samples in -1…1 into FrameBytes bytes.
        internal static byte[] Encode(float[] samples, int offset = 0)
        {
            if (samples == null || samples.Length - offset < FrameSamples) throw new ArgumentException("A whole frame is needed.", nameof(samples));
            var output = new byte[FrameBytes];
            int predictor = ToShort(samples[offset]), index = 0;
            output[0] = (byte)(predictor & 255);
            output[1] = (byte)((predictor >> 8) & 255);
            output[2] = (byte)index;
            for (int i = 0; i < FrameSamples; i++)
            {
                int diff = ToShort(samples[offset + i]) - predictor;
                int nibble = 0;
                if (diff < 0) { nibble = 8; diff = -diff; }
                int step = StepTable[index], delta = step >> 3;
                if (diff >= step) { nibble |= 4; diff -= step; delta += step; }
                step >>= 1;
                if (diff >= step) { nibble |= 2; diff -= step; delta += step; }
                step >>= 1;
                if (diff >= step) { nibble |= 1; delta += step; }
                predictor = Clamp(predictor + ((nibble & 8) != 0 ? -delta : delta), short.MinValue, short.MaxValue);
                index = Clamp(index + IndexTable[nibble], 0, StepTable.Length - 1);
                int at = HeaderBytes + i / 2;
                output[at] |= (byte)((i & 1) == 0 ? nibble : nibble << 4);
            }
            return output;
        }

        // A frame back into FrameSamples samples. False for anything that is not a frame.
        internal static bool Decode(byte[] frame, float[] samples, int offset = 0)
        {
            if (frame == null || frame.Length != FrameBytes || samples == null || samples.Length - offset < FrameSamples) return false;
            int predictor = (short)(frame[0] | frame[1] << 8);
            int index = frame[2];
            if (index >= StepTable.Length) return false;
            for (int i = 0; i < FrameSamples; i++)
            {
                int nibble = (frame[HeaderBytes + i / 2] >> ((i & 1) == 0 ? 0 : 4)) & 15;
                int step = StepTable[index], delta = step >> 3;
                if ((nibble & 4) != 0) delta += step;
                if ((nibble & 2) != 0) delta += step >> 1;
                if ((nibble & 1) != 0) delta += step >> 2;
                predictor = Clamp(predictor + ((nibble & 8) != 0 ? -delta : delta), short.MinValue, short.MaxValue);
                index = Clamp(index + IndexTable[nibble], 0, StepTable.Length - 1);
                samples[offset + i] = predictor / 32768f;
            }
            return true;
        }

        // How loud a stretch is (root mean square, 0…1): the open microphone's gate.
        internal static float Level(float[] samples, int offset, int count)
        {
            if (count <= 0) return 0f;
            double sum = 0;
            for (int i = 0; i < count; i++) sum += samples[offset + i] * (double)samples[offset + i];
            return (float)Math.Sqrt(sum / count);
        }

        private static int ToShort(float sample) => Clamp((int)Math.Round(sample * 32767f), short.MinValue, short.MaxValue);

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
