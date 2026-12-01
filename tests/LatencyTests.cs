using System;
using AudioProtheses.Audio;

namespace AudioProtheses.Tests
{
    public static class LatencyTests
    {
        public static void ReadsWhatWasWritten()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            float[] src = new float[960];
            for (int i = 0; i < src.Length; i++) src[i] = i + 1;
            b.Write(src, src.Length);
            Check.Equal(b.AvailableFrames, 480, "disponible");
            float[] dest = new float[960];
            int n = b.Read(dest, 480);
            Check.Equal(n, 480, "lu");
            for (int i = 0; i < dest.Length; i++)
                Check.True(dest[i] == src[i], "échantillon " + i);
            Check.Equal(b.AvailableFrames, 0, "vide après lecture");
            Check.Equal(b.TargetFrames, 1200, "cible 25 ms");
            Check.Equal(b.Drops, 0L, "aucun rejet");
        }

        public static void FasterCaptureIsBounded()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            float[] w = new float[490 * 2];
            float[] r = new float[480 * 2];
            int max = 0;
            for (int tick = 0; tick < 6000; tick++)
            {
                b.Write(w, w.Length);
                if (b.AvailableFrames > max) max = b.AvailableFrames;
                b.Read(r, 480);
            }
            Check.True(max <= 2400, "jamais plus de 50 ms (max " + max + ")");
            Check.True(b.Drops > 0, "des rejets ont eu lieu");
        }

        public static void SlowerCaptureDrains()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            float[] w = new float[470 * 2];
            float[] r = new float[480 * 2];
            bool shortRead = false;
            for (int tick = 0; tick < 1000; tick++)
            {
                b.Write(w, w.Length);
                int n = b.Read(r, 480);
                if (n < 480) shortRead = true;
            }
            Check.True(shortRead, "Read renvoie moins que demandé quand vide");
            Check.Equal(b.Drops, 0L, "aucun rejet");
        }

        // Réouverture des prothèses : on repart d'un tampon vide sans fausser le compteur de dérive.
        public static void ClearDoesNotCountDrops()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            float[] w = new float[2000 * 2];
            b.Write(w, w.Length);
            Check.Equal(b.AvailableFrames, 2000, "rempli");
            b.Clear();
            Check.Equal(b.AvailableFrames, 0, "vidé");
            Check.Equal(b.Drops, 0L, "aucun saut compté");
            b.Write(w, 960);
            Check.Equal(b.AvailableFrames, 480, "écriture normale après vidage");
        }

        public static void ReadOnEmptyReturnsZero()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            float[] dest = new float[20];
            for (int i = 0; i < dest.Length; i++) dest[i] = 7f;
            Check.Equal(b.Read(dest, 10), 0, "vide : 0");
            Check.True(dest[0] == 7f && dest[19] == 7f, "dest intact");
        }

        public static void PartialFrameIsIgnored()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            b.Write(new float[] { 1, 2, 3, 4, 5 }, 5);
            Check.Equal(b.AvailableFrames, 2, "2 trames entières");
            float[] dest = new float[10];
            Check.Equal(b.Read(dest, 5), 2, "2 lues");
            Check.True(dest[0] == 1 && dest[3] == 4, "valeurs");
            b.Write(new float[] { 1, 2, 3 }, 99);
            Check.Equal(b.AvailableFrames, 1, "sampleCount borné à buf.Length");
            b.Write(new float[] { 1, 2 }, 0);
            b.Write(new float[] { 1, 2 }, -4);
            Check.Equal(b.AvailableFrames, 1, "sampleCount <= 0 ignoré");
        }

        public static void OversizedWriteKeepsLatest()
        {
            LatencyBuffer b = new LatencyBuffer(1000, 1, 25, 50, 12);
            float[] big = new float[100000];
            for (int i = 0; i < big.Length; i++) big[i] = i;
            b.Write(big, big.Length);
            Check.Equal(b.AvailableFrames, 12, "ramené à dropToMs");
            Check.Equal(b.Drops, 1L, "un rejet");
            float[] dest = new float[20];
            int n = b.Read(dest, 20);
            Check.Equal(n, 12, "12 lues");
            Check.True(dest[0] == 99988 && dest[11] == 99999, "dernières trames gardées");
        }

        public static void ReadIsBoundedByDest()
        {
            LatencyBuffer b = new LatencyBuffer(48000, 2, 25, 50, 12);
            b.Write(new float[20], 20);
            Check.Equal(b.Read(new float[6], 10), 3, "borné par dest");
            Check.Equal(b.AvailableFrames, 7, "reste");
        }

        public static void ConstructorValidates()
        {
            Check.True(Throws(0, 2, 25, 50, 12), "sampleRate 0");
            Check.True(Throws(48000, 0, 25, 50, 12), "channels 0");
            Check.True(Throws(48000, 2, 25, 50, 0), "dropTo 0");
            Check.True(Throws(48000, 2, 25, 50, 30), "dropTo > target");
            Check.True(Throws(48000, 2, 60, 50, 12), "target > cap");
        }

        private static bool Throws(int rate, int ch, int target, int cap, int drop)
        {
            try { new LatencyBuffer(rate, ch, target, cap, drop); }
            catch (ArgumentOutOfRangeException) { return true; }
            return false;
        }
    }
}
