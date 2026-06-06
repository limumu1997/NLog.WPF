using NLog.Common;
using NLog.Targets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NLog.WPF
{
    [Target("NLog.WPF")]
    public sealed class NlogViewerTarget : Target
    {
        /// <summary>
        /// Maximum number of events buffered while no viewer is subscribed.
        /// When exceeded, the oldest cached events are dropped. Set to 0 to disable caching.
        /// </summary>
        public static int MaxCachedLogs = 1000;

        private static readonly object cacheLock = new();
        private static readonly List<AsyncLogEventInfo> cachedLogs = new();

        public event Action<AsyncLogEventInfo> LogReceived;

        protected override void Write(NLog.Common.AsyncLogEventInfo logEvent)
        {
            base.Write(logEvent);

            // NLog may call Write from multiple worker threads concurrently.
            var handler = LogReceived;
            if (handler != null)
            {
                handler(logEvent);
                return;
            }

            if (MaxCachedLogs <= 0) return;
            lock (cacheLock)
            {
                cachedLogs.Add(logEvent);
                if (cachedLogs.Count > MaxCachedLogs)
                    cachedLogs.RemoveRange(0, cachedLogs.Count - MaxCachedLogs);
            }
        }

        /// <summary>
        /// Returns a snapshot of the events buffered before any viewer subscribed
        /// and clears the buffer. Thread-safe.
        /// </summary>
        public static AsyncLogEventInfo[] DrainCachedLogs()
        {
            lock (cacheLock)
            {
                if (cachedLogs.Count == 0) return Array.Empty<AsyncLogEventInfo>();
                var snapshot = cachedLogs.ToArray();
                cachedLogs.Clear();
                return snapshot;
            }
        }
    }
}
