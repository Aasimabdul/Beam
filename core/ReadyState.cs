using System;

namespace Beam
{
    public enum ReadyLevel { Starting, Ready, NoNetwork, Error }

    /// <summary>What the "Ready to cast" home screen shows. Built only from facts the caller measured; nothing here is assumed.</summary>
    public sealed class ReadyStatus
    {
        public ReadyLevel Level;
        public string Headline = "";
        public string Detail = "";
        public string Discovery = "";
        public string Session = "";
    }

    public static class ReadyState
    {
        /// <param name="listening">HTTP server and SSDP are really running.</param>
        /// <param name="error">Startup failure text, or null/empty.</param>
        /// <param name="lanAddresses">Usable Wi-Fi/Ethernet addresses found right now.</param>
        /// <param name="transport">UPnP transport state of the renderer (NO_MEDIA_PRESENT, STOPPED, PLAYING, PAUSED_PLAYBACK...), or null.</param>
        /// <param name="subscribers">Sender apps currently subscribed to this renderer's events.</param>
        /// <param name="searchesAnswered">SSDP searches from senders this receiver has answered since it started.</param>
        /// <param name="lastSearchAgoSeconds">Seconds since the last answered search, or -1 if none.</param>
        public static ReadyStatus Compute(bool listening, string error, int lanAddresses, string transport,
            int subscribers, long searchesAnswered, long lastSearchAgoSeconds)
        {
            var s = new ReadyStatus();
            if (!string.IsNullOrEmpty(error))
            {
                s.Level = ReadyLevel.Error;
                s.Headline = "Can't start";
                s.Detail = error;
                s.Discovery = "Not discoverable: the receiver is not running.";
                s.Session = "No cast session.";
                return s;
            }
            if (!listening)
            {
                s.Level = ReadyLevel.Starting;
                s.Headline = "Starting…";
                s.Discovery = "Not discoverable yet.";
                s.Session = "No cast session.";
                return s;
            }
            if (lanAddresses <= 0)
            {
                s.Level = ReadyLevel.NoNetwork;
                s.Headline = "No network";
                s.Detail = "No Wi-Fi or Ethernet connection was found, so other devices cannot see this receiver. Connect to your network.";
                s.Discovery = "Not discoverable: no usable network.";
            }
            else
            {
                s.Level = ReadyLevel.Ready;
                s.Headline = "Ready to cast";
                if (searchesAnswered <= 0)
                    s.Discovery = "Listening for senders. No sender has searched for this receiver yet.";
                else
                    s.Discovery = "Answered " + searchesAnswered + (searchesAnswered == 1 ? " search" : " searches")
                        + " from sender apps" + (lastSearchAgoSeconds >= 0 ? " (last one " + Ago(lastSearchAgoSeconds) + ")." : ".");
            }

            switch (transport)
            {
                case "PLAYING": s.Session = "Casting now: playing."; break;
                case "PAUSED_PLAYBACK": s.Session = "Casting now: paused."; break;
                case "TRANSITIONING": s.Session = "Casting now: loading…"; break;
                case "STOPPED": s.Session = "A sender loaded media; playback is stopped."; break;
                default:
                    s.Session = subscribers > 0
                        ? subscribers + (subscribers == 1 ? " sender app is connected" : " sender apps are connected") + ", waiting for media."
                        : "No cast session yet.";
                    break;
            }
            return s;
        }

        private static string Ago(long seconds)
        {
            if (seconds < 5) return "just now";
            if (seconds < 90) return seconds + " s ago";
            if (seconds < 5400) return (seconds / 60) + " min ago";
            return (seconds / 3600) + " h ago";
        }
    }
}
