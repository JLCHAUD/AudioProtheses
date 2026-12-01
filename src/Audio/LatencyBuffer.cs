using System;

namespace AudioProtheses.Audio
{
    /// <summary>
    /// Tampon de latence entre le fil de capture (Write) et le fil de rendu (Read).
    /// Anneau pré-alloué (aucune allocation après le constructeur), un verrou court protège l'état.
    /// Si le contenu dépasse capMs, on jette les plus anciennes trames jusqu'à dropToMs.
    /// </summary>
    public sealed class LatencyBuffer
    {
        private readonly float[] data;
        private readonly int channels;
        private readonly int ringFrames;
        private readonly int capFrames;
        private readonly int dropToFrames;
        private readonly object sync = new object();
        private int readPos;   // en trames
        private int count;     // en trames
        private long drops;

        public LatencyBuffer(int sampleRate, int channels, int targetMs, int capMs, int dropToMs)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException("sampleRate");
            if (channels <= 0) throw new ArgumentOutOfRangeException("channels");
            if (dropToMs <= 0 || dropToMs > targetMs || targetMs > capMs)
                throw new ArgumentOutOfRangeException("dropToMs", "il faut 0 < dropToMs <= targetMs <= capMs");

            this.channels = channels;
            TargetFrames = MsToFrames(targetMs, sampleRate);
            capFrames = MsToFrames(capMs, sampleRate);
            dropToFrames = MsToFrames(dropToMs, sampleRate);
            // Marge confortable : le double de la limite, plus une trame.
            ringFrames = capFrames * 2 + 1;
            data = new float[ringFrames * channels];
        }

        private static int MsToFrames(int ms, int sampleRate)
        {
            return (int)((long)ms * sampleRate / 1000);
        }

        public int AvailableFrames
        {
            get { lock (sync) { return count; } }
        }

        public int TargetFrames { get; private set; }

        public long Drops
        {
            get { lock (sync) { return drops; } }
        }

        // sampleCount : nombre total d'échantillons entrelacés (trames x canaux) ; trame partielle ignorée.
        public void Write(float[] buf, int sampleCount)
        {
            if (buf == null || sampleCount <= 0) return;
            if (sampleCount > buf.Length) sampleCount = buf.Length;
            int frames = sampleCount / channels;
            if (frames <= 0) return;

            lock (sync)
            {
                int srcFrame = 0;
                if (frames > ringFrames)
                {
                    srcFrame = frames - ringFrames;   // on garde les trames les plus récentes
                    frames = ringFrames;
                }

                int writeFrame = (readPos + count) % ringFrames;
                int idx = srcFrame * channels;
                for (int f = 0; f < frames; f++)
                {
                    int dst = writeFrame * channels;
                    for (int c = 0; c < channels; c++) data[dst + c] = buf[idx++];
                    writeFrame++;
                    if (writeFrame == ringFrames) writeFrame = 0;
                }

                count += frames;
                if (count > ringFrames)
                {
                    int overflow = count - ringFrames;   // écrasement des plus anciennes
                    readPos = (readPos + overflow) % ringFrames;
                    count = ringFrames;
                }

                if (count > capFrames)
                {
                    int toDrop = count - dropToFrames;
                    readPos = (readPos + toDrop) % ringFrames;
                    count = dropToFrames;
                    drops++;
                }
            }
        }

        /// <summary>Vide le tampon sans compter de saut (reprise des prothèses : on repart d'un fondu).</summary>
        public void Clear()
        {
            lock (sync)
            {
                readPos = 0;
                count = 0;
            }
        }

        // Renvoie le nombre de trames lues ; le reste de dest n'est pas touché (l'appelant complète par du silence).
        public int Read(float[] dest, int maxFrames)
        {
            if (dest == null || maxFrames <= 0) return 0;
            int fit = dest.Length / channels;
            if (maxFrames > fit) maxFrames = fit;

            lock (sync)
            {
                int n = maxFrames < count ? maxFrames : count;
                int idx = 0;
                int pos = readPos;
                for (int f = 0; f < n; f++)
                {
                    int src = pos * channels;
                    for (int c = 0; c < channels; c++) dest[idx++] = data[src + c];
                    pos++;
                    if (pos == ringFrames) pos = 0;
                }
                readPos = pos;
                count -= n;
                return n;
            }
        }
    }
}
