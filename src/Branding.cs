using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace HeadsetAutoSwitch
{
    internal static class Branding
    {
        public static Icon LoadIcon(bool enabled, int size = 32)
        {
            using (Stream stream = Resource(enabled ? "Icon" : "DisabledIcon"))
            using (var icon = new Icon(stream, new Size(size, size)))
                return (Icon)icon.Clone();
        }

        public static Image LoadMark()
        {
            using (Stream stream = Resource("Mark"))
            using (Image image = Image.FromStream(stream))
                return new Bitmap(image);
        }

        private static Stream Resource(string name)
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("HeadsetAutoSwitch." + name);
            if (stream == null) throw new InvalidOperationException("Missing branding resource: " + name);
            return stream;
        }
    }
}
