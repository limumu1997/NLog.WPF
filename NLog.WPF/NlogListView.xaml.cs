using System;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using NLog;
using NLog.Common;

namespace NLog.WPF
{
    /// <summary>
    /// Interaction logic for NlogViewer.xaml
    /// </summary>
    public partial class NlogListView : UserControl
    {
        public ListView LogView { get { return logView; } }

        public event EventHandler ItemAdded = delegate { };

        public ObservableCollection<NlogListViewModel> LogEntries { get; private set; }

        public bool IsTargetConfigured { get; private set; }

        private double _TimeWidth = 120;
        [Description("Width of time column in pixels"), Category("Data")]
        [TypeConverter(typeof(LengthConverter))]
        public double TimeWidth
        {
            get { return _TimeWidth; }
            set { _TimeWidth = value; }
        }

        private double _LoggerNameWidth = 50;
        [Description("Width of Logger column in pixels, or auto if not specified"), Category("Data")]
        [TypeConverter(typeof(LengthConverter))]
        public double LoggerNameWidth
        {
            get { return _LoggerNameWidth; }
            set { _LoggerNameWidth = value; }
        }

        private double _LevelWidth = 50;
        [Description("Width of Level column in pixels"), Category("Data")]
        [TypeConverter(typeof(LengthConverter))]
        public double LevelWidth
        {
            get { return _LevelWidth; }
            set { _LevelWidth = value; }
        }

        private double _MessageWidth = 200;
        [Description("Width of Message column in pixels"), Category("Data")]
        [TypeConverter(typeof(LengthConverter))]
        public double MessageWidth
        {
            get { return _MessageWidth; }
            set { _MessageWidth = value; }
        }

        private double _ExceptionWidth = 75;
        [Description("Width of Exception column in pixels"), Category("Data")]
        [TypeConverter(typeof(LengthConverter))]
        public double ExceptionWidth
        {
            get { return _ExceptionWidth; }
            set { _ExceptionWidth = value; }
        }

        private int _MaxRowCount = 50;

        [Description("The maximum number of row count. The oldest log gets deleted. Set to 0 for unlimited count."), Category("Data")]
        [TypeConverter(typeof(Int32Converter))]
        public int MaxRowCount
        {
            get { return _MaxRowCount; }
            set { _MaxRowCount = value; }
        }

        private bool _autoScrollToLast = true;
        [Description("Automatically scrolls to the last log item in the viewer. Default is true."), Category("Data")]
        [TypeConverter(typeof(BooleanConverter))]
        public bool AutoScrollToLast
        {
            get { return _autoScrollToLast; }
            set { _autoScrollToLast = value; }
        }

        private double _FlushIntervalMs = 150;
        [Description("How often, in milliseconds, queued log events are flushed to the UI. Coalesces bursts of logs into a single UI update."), Category("Data")]
        [TypeConverter(typeof(DoubleConverter))]
        public double FlushIntervalMs
        {
            get { return _FlushIntervalMs; }
            set
            {
                _FlushIntervalMs = value;
                if (_flushTimer != null)
                    _flushTimer.Interval = TimeSpan.FromMilliseconds(value);
            }
        }

        private readonly ConcurrentQueue<LogEventInfo> _pending = new();
        private DispatcherTimer _flushTimer;

        public NlogListView()
        {
            IsTargetConfigured = false;
            LogEntries = new ObservableCollection<NlogListViewModel>();

            InitializeComponent();

            if (!DesignerProperties.GetIsInDesignMode(this))
            {
                foreach (var target in LogManager.Configuration.AllTargets.Where(t => t is NlogViewerTarget).Cast<NlogViewerTarget>())
                {
                    IsTargetConfigured = true;
                    target.LogReceived += LogReceived;
                }

                _flushTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(_FlushIntervalMs)
                };
                _flushTimer.Tick += (_, _) => Flush();
                _flushTimer.Start();
            }
        }

        // Called on NLog worker threads. Keep it cheap and UI-free; the timer drains the queue.
        protected void LogReceived(AsyncLogEventInfo log)
        {
            _pending.Enqueue(log.LogEvent);
        }

        private void Flush()
        {
            if (_pending.IsEmpty) return;

            bool added = false;
            while (_pending.TryDequeue(out var logEvent))
            {
                LogEntries.Add(new NlogListViewModel(logEvent));
                ItemAdded(this, (NLogEvent)logEvent);
                added = true;
            }

            if (MaxRowCount > 0 && LogEntries.Count > MaxRowCount)
            {
                int removeCount = LogEntries.Count - MaxRowCount;
                for (int i = 0; i < removeCount; i++)
                    LogEntries.RemoveAt(0);
            }

            if (added && AutoScrollToLast)
                ScrollToLast();
        }

        public void Clear()
        {
            LogEntries.Clear();
        }

        public void ScrollToFirst()
        {
            if (LogView.Items.Count <= 0) return;
            LogView.SelectedIndex = 0;
            ScrollToItem(LogView.SelectedItem);
        }

        public void ScrollToLast()
        {
            if (LogView.Items.Count <= 0) return;
            LogView.SelectedIndex = LogView.Items.Count - 1;
            ScrollToItem(LogView.SelectedItem);
        }

        private void ScrollToItem(object item)
        {
            LogView.ScrollIntoView(item);
        }


    }

}
