using System;

namespace AudioProtheses.Audio
{
    /// <summary>
    /// Anneau de mélange mono (moyenne des canaux). WriteInterleaved : fil audio (sans allocation) ;
    /// ReadLatest : fil d'interface. Un verrou court protège les deux.
    /// </summary>
    public sealed class SampleRing
    {
        private readonly float[] data;
        private readonly object sync = new object();
        private int writePos;
        private int count;

        public SampleRing(int capacity)
        {
            if (capacity < 1) throw new ArgumentException("capacity doit être >= 1");
            data = new float[capacity];
        }

        // sampleCount : nombre total d'échantillons entrelacés (trames x canaux) ; trame partielle ignorée.
        public void WriteInterleaved(float[] buf, int sampleCount, int channels)
        {
            if (buf == null || channels < 1) return;
            if (sampleCount > buf.Length) sampleCount = buf.Length;
            int frames = sampleCount / channels;
            lock (sync)
            {
                int idx = 0;
                for (int f = 0; f < frames; f++)
                {
                    float sum = 0;
                    for (int c = 0; c < channels; c++) sum += buf[idx++];
                    data[writePos] = sum / channels;
                    writePos++;
                    if (writePos == data.Length) writePos = 0;
                }
                count += frames;
                if (count > data.Length) count = data.Length;
            }
        }

        public int ReadLatest(float[] dest)
        {
            lock (sync)
            {
                int n = dest.Length < count ? dest.Length : count;
                int start = writePos - n;
                if (start < 0) start += data.Length;
                for (int i = 0; i < n; i++)
                {
                    dest[i] = data[start];
                    start++;
                    if (start == data.Length) start = 0;
                }
                return n;
            }
        }
    }
}
