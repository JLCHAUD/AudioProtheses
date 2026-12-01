using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using AudioProtheses.Audio;

namespace AudioProtheses.Ui
{
    /// <summary>Couleurs et polices du thème sombre (créées une seule fois).</summary>
    public static class Theme
    {
        public static readonly Color Background = Color.FromArgb(0x1E, 0x1F, 0x24);
        public static readonly Color Panel = Color.FromArgb(0x26, 0x28, 0x2E);
        public static readonly Color Text = Color.FromArgb(0xE8, 0xEA, 0xED);
        public static readonly Color Muted = Color.FromArgb(0x9A, 0xA0, 0xA6);
        public static readonly Color Accent = Color.FromArgb(0x4F, 0xC3, 0xF7);
        public static readonly Color Ok = Color.FromArgb(0x4C, 0xAF, 0x50);
        public static readonly Color Warn = Color.FromArgb(0xFF, 0xB3, 0x00);
        public static readonly Color Bad = Color.FromArgb(0xEF, 0x53, 0x50);
        public static readonly Color Grid = Color.FromArgb(0x3A, 0x3D, 0x45);

        public static readonly Font Font = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Point);
        public static readonly Font Small = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);

        public static Color ForState(EngineState s)
        {
            switch (s)
            {
                case EngineState.Running: return Ok;
                case EngineState.WaitingForDevice: return Warn;
                case EngineState.LoopPrevented: return Warn;
                case EngineState.Error: return Bad;
                case EngineState.Idle: return Accent;    // veille : normal, rien à faire
                case EngineState.Paused: return Muted;   // pause voulue par Jean-Luc
                default: return Muted;
            }
        }
    }

    /// <summary>Utilitaires internes communs aux contrôles.</summary>
    internal static class UiUtil
    {
        public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Borne v dans [lo, hi] ; NaN donne lo.</summary>
        public static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        public static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags align)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0 || r.Height <= 0) return;
            TextRenderer.DrawText(g, text, font, r, color,
                align | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix
                | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}
