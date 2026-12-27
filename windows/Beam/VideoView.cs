using System.Windows.Forms.Integration;
using VlcPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace Beam
{
    /// <summary>
    /// A native surface for VLC to draw into. Replaces LibVLCSharp.WPF's VideoView,
    /// which needs .NET Framework 4.6.1.
    /// </summary>
    internal sealed class VideoView : WindowsFormsHost
    {
        private readonly System.Windows.Forms.Panel surface =
            new System.Windows.Forms.Panel { BackColor = System.Drawing.Color.Black };
        private VlcPlayer player;

        public VideoView()
        {
            Child = surface;
            // The window handle can be recreated, so hand VLC the new one each time.
            surface.HandleCreated += delegate { Attach(); };
        }

        public VlcPlayer MediaPlayer
        {
            get { return player; }
            set { player = value; Attach(); }
        }

        private void Attach()
        {
            if (player != null) player.Hwnd = surface.Handle; // reading Handle creates it
        }
    }
}
