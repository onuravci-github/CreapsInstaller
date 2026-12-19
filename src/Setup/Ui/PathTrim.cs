using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Creaps.Setup.Ui
{
    /// <summary>How a path is shown. Identity, except in local screenshot runs (neutral user name in published images).</summary>
    public static class DisplayPaths
    {
        public static Func<string, string> Map = p => p;
    }

    /// <summary>Shortens a path from the middle ("C:\Users\…\Creaps\Bridge") so the start and the app folder stay readable.</summary>
    static class PathTrim
    {
        static readonly Typeface Face = new Typeface("Segoe UI");

        public static string Fit(string path, double maxWidth, double fontSize)
        {
            if (!string.IsNullOrEmpty(path)) path = DisplayPaths.Map(path);
            if (string.IsNullOrEmpty(path) || Width(path, fontSize) <= maxWidth) return path;
            var parts = path.Split('\\');
            // Keep the drive + first folder and as many trailing folders as fit.
            for (int keepEnd = parts.Length - 2; keepEnd >= 1; keepEnd--)
            {
                for (int keepStart = Math.Min(2, parts.Length - keepEnd - 1); keepStart >= 1; keepStart--)
                {
                    string s = string.Join("\\", parts, 0, keepStart) + "\\…\\" + string.Join("\\", parts, parts.Length - keepEnd, keepEnd);
                    if (Width(s, fontSize) <= maxWidth) return s;
                }
            }
            return "…\\" + Path.GetFileName(path);
        }

        static double Width(string s, double size) =>
            new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, Brushes.White, 1.0).WidthIncludingTrailingWhitespace;
    }
}
